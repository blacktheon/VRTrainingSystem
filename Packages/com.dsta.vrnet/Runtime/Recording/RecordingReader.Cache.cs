using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Threading;

namespace DSTA.VRNet.Recording
{
    public sealed partial class RecordingReader
    {
        const int CacheMagic = 0x56524E49, CacheVersion = 1, DigestBytes = 32;
        const int CacheHeaderBytes = sizeof(int) * 3 + sizeof(long) * 4 + sizeof(double) + DigestBytes;
        readonly byte[] _copyBuffer = new byte[65536];
        FileStream _cacheWriter;
        HashAlgorithm _cacheHash;
        string _cacheTemporary;
        long _copiedFrames, _copiedOperations;

        bool TryLoadCache(CancellationToken token, double budget)
        {
            FileStream cache = null;
            var timer = Stopwatch.StartNew();
            budget = Math.Max(.25, budget);
            try
            {
                string path = _path + ".index";
                if (!File.Exists(path)) return false;
                cache = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 65536);
                if (cache.Length < CacheHeaderBytes + DigestBytes) return false;
                using var reader = new BinaryReader(cache, RecordingFormat.Utf8, true);
                if (reader.ReadInt32() != CacheMagic || reader.ReadInt32() != CacheVersion || reader.ReadInt64() != _sourceLength ||
                    reader.ReadInt64() != _sourceWriteTicks || reader.ReadInt64() != _sourceCreateTicks) return false;
                if (!Equal(reader.ReadBytes(DigestBytes), SourceFingerprint(token))) return false;
                long frames = reader.ReadInt64(); int operations = reader.ReadInt32(); double lastTime = reader.ReadDouble();
                if (frames != _summary.FrameCount || operations != _summary.OperationCount || frames > (long.MaxValue - CacheHeaderBytes - DigestBytes) / EntryBytes - operations ||
                    !RecordingFormat.Finite(lastTime) || lastTime < 0 || lastTime > Duration) return false;
                long end = CacheHeaderBytes + (frames + operations) * EntryBytes;
                if (cache.Length != end + DigestBytes) return false;
                cache.Position = 0;
                using (var hash = SHA256.Create())
                {
                    long remaining = end;
                    while (remaining > 0)
                    {
                        token.ThrowIfCancellationRequested();
                        if (timer.Elapsed.TotalSeconds > budget) return false;
                        int count = cache.Read(_copyBuffer, 0, (int)Math.Min(_copyBuffer.Length, remaining));
                        if (count == 0) return false;
                        hash.TransformBlock(_copyBuffer, 0, count, _copyBuffer, 0); remaining -= count;
                    }
                    hash.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                    if (!Equal(hash.Hash, reader.ReadBytes(DigestBytes))) return false;
                }
                if (!ValidateCachedEntries(cache, CacheHeaderBytes, frames, timer, budget, token) ||
                    !ValidateCachedEntries(cache, CacheHeaderBytes + frames * EntryBytes, operations, timer, budget, token)) return false;
                _frameIndex = _operationIndex = cache; cache = null;
                _frameIndexStart = CacheHeaderBytes; _operationIndexStart = CacheHeaderBytes + frames * EntryBytes;
                _frameCount = frames; _operationCount = operations; _sequence = _summary.RecordCount; _lastTime = lastTime;
                _lastFrameTime = FrameEntry(frames - 1).Time;
                _scanFinished = _complete = true; _availableDuration = Duration;
                return true;
            }
            catch (Exception e) when (RecordingFiles.Expected(e)) { return false; }
            finally { cache?.Dispose(); }
        }

        bool ValidateCachedEntries(FileStream stream, long start, long count, Stopwatch timer, double budget, CancellationToken token)
        {
            stream.Position = start;
            using var reader = new BinaryReader(stream, RecordingFormat.Utf8, true);
            long previousOffset = _headerEnd - 1, previousSequence = 0;
            double previousTime = -1;
            for (long i = 0; i < count; i++)
            {
                if ((i & 255) == 0) { token.ThrowIfCancellationRequested(); if (timer.Elapsed.TotalSeconds > budget) return false; }
                double time = reader.ReadDouble(); long offset = reader.ReadInt64(), sequence = reader.ReadInt64();
                if (!RecordingFormat.Finite(time) || time < previousTime || time < 0 || time > Duration || offset <= previousOffset ||
                    offset >= _sourceLength || sequence <= previousSequence || sequence > _summary.RecordCount) return false;
                previousTime = time; previousOffset = offset; previousSequence = sequence;
            }
            return true;
        }

        // Finalized source files are immutable while open. Length, both timestamps and
        // head/middle/tail fingerprints reject replacement files; each read also checks its indexed row identity.
        byte[] SourceFingerprint(CancellationToken token)
        {
            using var hash = SHA256.Create();
            FingerprintBlock(hash, 0, (int)Math.Min(32768, _sourceLength), token);
            if (_sourceLength > 65536) FingerprintBlock(hash, _sourceLength / 2 - 16384, 32768, token);
            if (_sourceLength > 32768) FingerprintBlock(hash, Math.Max(32768, _sourceLength - 32768), (int)Math.Min(32768, _sourceLength - 32768), token);
            hash.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return hash.Hash;
        }
        void FingerprintBlock(HashAlgorithm hash, long offset, int count, CancellationToken token)
        {
            _source.Position = offset;
            while (count > 0)
            {
                token.ThrowIfCancellationRequested();
                int read = _source.Read(_copyBuffer, 0, Math.Min(count, _copyBuffer.Length));
                if (read == 0) throw new EndOfStreamException();
                hash.TransformBlock(_copyBuffer, 0, read, _copyBuffer, 0); count -= read;
            }
        }

        void ContinueCache(Stopwatch timer, double budget, CancellationToken token)
        {
            try
            {
                if (_cacheWriter == null)
                {
                    using var headerStream = new MemoryStream();
                    using (var writer = new BinaryWriter(headerStream, RecordingFormat.Utf8, true))
                    {
                        writer.Write(CacheMagic); writer.Write(CacheVersion); writer.Write(_sourceLength);
                        writer.Write(_sourceWriteTicks); writer.Write(_sourceCreateTicks); writer.Write(SourceFingerprint(token));
                        writer.Write(_frameCount); writer.Write(_operationCount); writer.Write(_lastTime);
                    }
                    byte[] header = headerStream.ToArray();
                    _cacheTemporary = _path + ".index-" + Guid.NewGuid().ToString("N") + ".tmp";
                    _temporaryFiles.Add(_cacheTemporary);
                    _cacheWriter = new FileStream(_cacheTemporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536);
                    _cacheHash = SHA256.Create();
                    _cacheWriter.Write(header, 0, header.Length); _cacheHash.TransformBlock(header, 0, header.Length, header, 0);
                }
                do
                {
                    token.ThrowIfCancellationRequested();
                    long frameBytes = _frameCount * EntryBytes, operationBytes = (long)_operationCount * EntryBytes;
                    FileStream input;
                    long offset, remaining;
                    bool frames = _copiedFrames < frameBytes;
                    if (frames) { input = _frameIndex; offset = _copiedFrames; remaining = frameBytes - offset; }
                    else { input = _operationIndex; offset = _copiedOperations; remaining = operationBytes - offset; }
                    if (remaining == 0)
                    {
                        _cacheHash.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                        _cacheWriter.Write(_cacheHash.Hash, 0, DigestBytes);
                        _cacheWriter.Flush(); DisposeCacheWriter();
                        lock (RecordingFiles.Gate)
                        {
                            string destination = _path + ".index";
                            if (File.Exists(destination)) File.Delete(destination);
                            File.Move(_cacheTemporary, destination);
                        }
                        _complete = true; _availableDuration = Duration;
                        return;
                    }
                    input.Position = offset;
                    int read = input.Read(_copyBuffer, 0, (int)Math.Min(_copyBuffer.Length, remaining));
                    if (read == 0) throw new EndOfStreamException();
                    _cacheWriter.Write(_copyBuffer, 0, read); _cacheHash.TransformBlock(_copyBuffer, 0, read, _copyBuffer, 0);
                    if (frames) _copiedFrames += read; else _copiedOperations += read;
                } while (timer.Elapsed.TotalSeconds < budget);
            }
            catch (Exception e) when (RecordingFiles.Expected(e))
            {
                // A read-only directory can still replay. The cache is disposable acceleration.
                DisposeCacheWriter(); if (_cacheTemporary != null) RecordingFiles.DeleteOptional(_cacheTemporary);
                _complete = true; _availableDuration = Duration;
            }
        }

        void DisposeCacheWriter()
        {
            try { _cacheWriter?.Dispose(); }
            finally { _cacheWriter = null; _cacheHash?.Dispose(); _cacheHash = null; }
        }
        static bool Equal(byte[] first, byte[] second)
        {
            if (first == null || second == null || first.Length != second.Length) return false;
            for (int i = 0; i < first.Length; i++) if (first[i] != second[i]) return false;
            return true;
        }
    }
}
