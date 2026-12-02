using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace DSTA.VRNet.Recording
{
    /// <summary>Offline streaming replay. Frame and operation offsets live on disk; only neighboring frames stay in memory.</summary>
    public sealed partial class RecordingReader : IDisposable
    {
        const int EntryBytes = 24;
        readonly object _gate = new object();
        readonly string _path;
        readonly List<string> _temporaryFiles = new List<string>();
        FileStream _source, _frameIndex, _operationIndex;
        RecordingLines _lines;
        RecordingSummary _summary;
        string _footer;
        long _sourceLength, _sourceWriteTicks, _sourceCreateTicks, _headerEnd, _scanOffset, _sequence, _frameCount;
        long _frameIndexStart, _operationIndexStart;
        int _operationCount;
        double _lastTime, _lastFrameTime, _availableDuration;
        bool _complete, _scanFinished, _disposed, _leased;
        long _cachedBefore = -1, _cachedAfter = -1;
        RecordingFrame _beforeFrame, _afterFrame;
        readonly OperationList _operations;

        RecordingReader(string path) { _path = path; _operations = new OperationList(this); }
        public RecordingHeader Header { get; private set; }
        public double Duration { get; private set; }
        public double AvailableDuration { get { lock (_gate) return _availableDuration; } }
        public bool Complete { get { lock (_gate) return _complete; } }
        public IReadOnlyList<RecordedOperation> Operations => _operations;

        public static RecordingReader OpenProgressive(string path, double budgetSeconds = 10,
            CancellationToken token = default, Action<double> progress = null)
        {
            ValidateBudget(budgetSeconds); token.ThrowIfCancellationRequested();
            var reader = new RecordingReader(Path.GetFullPath(path));
            var timer = Stopwatch.StartNew();
            try
            {
                if (reader._path.EndsWith(RecordingFiles.PartialSuffix, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Recover unfinished recordings before replay.");
                if (!RecordingFiles.Acquire(reader._path, false)) throw new IOException("Finish saving this recording before replay.");
                reader._leased = true;
                RecordingFiles.RejectLink(reader._path);
                reader._source = new FileStream(reader._path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.RandomAccess);
                reader._sourceLength = reader._source.Length;
                reader._sourceWriteTicks = File.GetLastWriteTimeUtc(reader._path).Ticks;
                reader._sourceCreateTicks = File.GetCreationTimeUtc(reader._path).Ticks;
                reader._lines = new RecordingLines(reader._source);
                reader.Header = RecordingFormat.ParseHeader(reader._lines.Read(token, RecordingFormat.MaximumHeaderBytes));
                reader._headerEnd = reader._scanOffset = reader._lines.Position;
                reader._footer = RecordingFormat.ReadFooter(reader._source);
                reader._summary = RecordingFormat.ParseSummary(reader._footer);
                reader.Duration = reader._summary.Duration;
                if (reader._summary.FrameCount == 0 || reader._summary.RecordCount > reader._sourceLength / 16 || reader._summary.OperationCount > int.MaxValue)
                    throw new InvalidDataException("The recording has no snapshots or invalid record counts.");
                double budget = Math.Min(10, budgetSeconds);
                if (!reader.TryLoadCache(token, Math.Max(.05, budget - timer.Elapsed.TotalSeconds)))
                {
                    reader._frameIndex = reader.CreateTemporaryIndex();
                    reader._operationIndex = reader.CreateTemporaryIndex();
                    reader.IndexMore(Math.Max(0, budget - timer.Elapsed.TotalSeconds), token);
                }
                progress?.Invoke(reader._complete ? 1 : (double)reader._scanOffset / reader._sourceLength);
                return reader;
            }
            catch { reader.Dispose(); throw; }
        }

        /// <summary>Index a bounded time slice. Cancellation retains the last committed offset so indexing may resume.</summary>
        public void IndexMore(double budgetSeconds, CancellationToken token = default)
        {
            ValidateBudget(budgetSeconds);
            lock (_gate)
            {
                ThrowDisposed(); token.ThrowIfCancellationRequested();
                if (_complete) return;
                var timer = Stopwatch.StartNew();
                do
                {
                    token.ThrowIfCancellationRequested();
                    if (_scanFinished) { ContinueCache(timer, budgetSeconds, token); return; }
                    _lines.Seek(_scanOffset);
                    long offset = _scanOffset;
                    string line = _lines.Read(token);
                    if (line == null) throw new InvalidDataException("The recording ended before its summary.");
                    if (line.StartsWith(RecordingFormat.SummaryPrefix, StringComparison.Ordinal))
                    {
                        if (line != _footer || _sequence != _summary.RecordCount || _frameCount != _summary.FrameCount ||
                            _operationCount != _summary.OperationCount || _summary.Duration < _lastTime)
                            throw new InvalidDataException("The recording summary does not match its timeline.");
                        for (string tail = _lines.Read(token); tail != null; tail = _lines.Read(token))
                            if (!string.IsNullOrWhiteSpace(tail)) throw new InvalidDataException("Unexpected content after the recording summary.");
                        _scanFinished = true; _availableDuration = Duration;
                        _frameIndex.Flush(); _operationIndex.Flush();
                        ContinueCache(timer, budgetSeconds, token);
                        return;
                    }
                    var tag = RecordingFormat.ParseRecord(line, _sequence, _lastTime, out _);
                    if (tag.Time > Duration) throw new InvalidDataException("A recording entry exceeds the declared duration.");
                    if (tag.Kind == "frame")
                    {
                        WriteEntry(_frameIndex, new Entry(tag.Time, offset, tag.Sequence));
                        if (_frameCount > 0 && tag.Time > _lastFrameTime) _availableDuration = _lastFrameTime;
                        _frameCount++; _lastFrameTime = tag.Time;
                    }
                    else
                    {
                        if (_operationCount == int.MaxValue) throw new InvalidDataException("Too many recorded operations.");
                        WriteEntry(_operationIndex, new Entry(tag.Time, offset, tag.Sequence)); _operationCount++;
                    }
                    _sequence = tag.Sequence; _lastTime = tag.Time; _scanOffset = _lines.Position;
                } while (timer.Elapsed.TotalSeconds < budgetSeconds);
            }
        }

        public RecordingSample Read(double time)
        {
            if (!RecordingFormat.Finite(time)) throw new ArgumentOutOfRangeException(nameof(time));
            lock (_gate)
            {
                ThrowDisposed();
                if (_frameCount == 0) throw new InvalidOperationException("No replay frames are indexed yet.");
                time = Math.Max(0, Math.Min(time, _availableDuration));
                long low = 0, high = _frameCount;
                while (low < high)
                {
                    long middle = low + (high - low) / 2;
                    if (FrameEntry(middle).Time <= time) low = middle + 1; else high = middle;
                }
                long before = Math.Max(0, low - 1), after = Math.Min(_frameCount - 1, low);
                var beforeEntry = FrameEntry(before); var afterEntry = FrameEntry(after);
                var beforeFrame = FrameAt(before, beforeEntry);
                var afterFrame = after == before ? beforeFrame : FrameAt(after, afterEntry);
                _cachedBefore = before; _beforeFrame = beforeFrame; _cachedAfter = after; _afterFrame = afterFrame;
                return new RecordingSample { Before = beforeFrame, After = afterFrame, BeforeTime = beforeEntry.Time, AfterTime = afterEntry.Time };
            }
        }

        RecordingFrame FrameAt(long index, Entry entry)
        {
            if (index == _cachedBefore) return _beforeFrame;
            if (index == _cachedAfter) return _afterFrame;
            string json = ReadEntryJson(entry, "frame");
            var frame = RecordingFormat.Parse<FrameRow>(json).Frame;
            RecordingFormat.Validate(frame);
            return frame;
        }

        RecordedOperation OperationAt(int index)
        {
            lock (_gate)
            {
                ThrowDisposed();
                if (index < 0 || index >= _operationCount) throw new ArgumentOutOfRangeException(nameof(index));
                var entry = ReadEntry(_operationIndex, _operationIndexStart + index * (long)EntryBytes);
                var operation = RecordingFormat.Parse<OperationRow>(ReadEntryJson(entry, "operation")).Operation;
                RecordingFormat.Validate(operation); operation.Time = entry.Time;
                return operation;
            }
        }

        string ReadEntryJson(Entry entry, string kind)
        {
            _lines.Seek(entry.Offset);
            string line = _lines.Read();
            string json = RecordingFormat.RecordJson(line, entry.Sequence - 1);
            var tag = RecordingFormat.Parse<RecordingTag>(json);
            if (tag.Kind != kind || tag.Sequence != entry.Sequence || tag.Time != entry.Time)
                throw new InvalidDataException("The recording no longer matches its index.");
            return json;
        }

        readonly struct Entry
        {
            internal readonly double Time;
            internal readonly long Offset, Sequence;
            internal Entry(double time, long offset, long sequence) { Time = time; Offset = offset; Sequence = sequence; }
        }
        Entry FrameEntry(long index) => ReadEntry(_frameIndex, _frameIndexStart + index * EntryBytes);
        static Entry ReadEntry(FileStream stream, long offset)
        {
            stream.Position = offset;
            using var reader = new BinaryReader(stream, RecordingFormat.Utf8, true);
            return new Entry(reader.ReadDouble(), reader.ReadInt64(), reader.ReadInt64());
        }
        static void WriteEntry(FileStream stream, Entry entry)
        {
            stream.Position = stream.Length;
            using var writer = new BinaryWriter(stream, RecordingFormat.Utf8, true);
            writer.Write(entry.Time); writer.Write(entry.Offset); writer.Write(entry.Sequence);
        }
        FileStream CreateTemporaryIndex()
        {
            string path = Path.Combine(Path.GetTempPath(), "vrnet-replay-" + Guid.NewGuid().ToString("N") + ".tmp");
            var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 65536);
            _temporaryFiles.Add(path);
            return stream;
        }
        static void ValidateBudget(double budget) { if (!RecordingFormat.Finite(budget) || budget < 0) throw new ArgumentOutOfRangeException(nameof(budget)); }
        void ThrowDisposed() { if (_disposed) throw new ObjectDisposedException(nameof(RecordingReader)); }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                try
                {
                    DisposeCacheWriter();
                    _frameIndex?.Dispose();
                    if (!ReferenceEquals(_frameIndex, _operationIndex)) _operationIndex?.Dispose();
                    _source?.Dispose();
                }
                finally
                {
                    foreach (string path in _temporaryFiles) RecordingFiles.DeleteOptional(path);
                    if (_leased) { RecordingFiles.Release(_path); _leased = false; }
                }
            }
        }

        sealed class OperationList : IReadOnlyList<RecordedOperation>
        {
            readonly RecordingReader _owner;
            internal OperationList(RecordingReader owner) { _owner = owner; }
            public int Count { get { lock (_owner._gate) { _owner.ThrowDisposed(); return _owner._operationCount; } } }
            public RecordedOperation this[int index] => _owner.OperationAt(index);
            public IEnumerator<RecordedOperation> GetEnumerator() { int count = Count; for (int i = 0; i < count; i++) yield return this[i]; }
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }
}
