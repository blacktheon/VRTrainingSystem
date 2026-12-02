using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace DSTA.VRNet.Recording
{
    /// <summary>Captures immutable JSON into a bounded queue. One background thread owns all file writes.</summary>
    public sealed partial class RecordingStore : IDisposable
    {
        const long MaximumQueuedBytes = 8 * 1024 * 1024;
        readonly object _gate = new object();
        readonly string _directory;
        readonly Queue<Command> _queue = new Queue<Command>();
        readonly AutoResetEvent _wake = new AutoResetEvent(false);
        readonly ManualResetEventSlim _idle = new ManualResetEventSlim(false);
        readonly Thread _worker;
        Session _session;
        long _queuedBytes;
        bool _recording, _saving, _recovering = true, _disposed, _stop;
        string _error = "";

        enum CommandKind { Recover, Begin, Append, Finish }
        sealed class Command
        {
            internal CommandKind Kind;
            internal Session Session;
            internal string Json;
            internal RecordingSummary Summary;
            internal long Cost => 128L + (Json?.Length ?? 0) * 2L;
        }
        sealed class Session
        {
            internal string Id, Path;
            internal RecordingHeader Header;
            internal long Sequence, Frames, Operations;
            internal double Time;
        }

        public RecordingStore(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("A recording directory is required.", nameof(directory));
            _directory = Path.GetFullPath(directory);
            _queue.Enqueue(new Command { Kind = CommandKind.Recover });
            _worker = new Thread(Work) { IsBackground = true, Name = "VRNet recording writer" };
            _worker.Start();
        }
        public bool IsRecording { get { lock (_gate) return _recording; } }
        public bool IsSaving { get { lock (_gate) return _saving || _recovering; } }
        public string Error { get { lock (_gate) return _error; } }

        public bool Begin(RecordingHeader header)
        {
            lock (_gate)
            {
                if (_disposed || _session != null) return false;
                try
                {
                    RecordingFormat.Validate(header);
                    string json = RecordingFormat.Json(header, RecordingFormat.MaximumHeaderBytes - 32);
                    var copy = RecordingFormat.Parse<RecordingHeader>(json);
                    if (string.IsNullOrEmpty(copy.StartedUtc)) copy.StartedUtc = DateTime.UtcNow.ToString("O");
                    string id = RecordingFormat.Id(copy.SessionId), path = PathFor(id);
                    lock (RecordingFiles.Gate)
                    {
                        if (File.Exists(path) || File.Exists(PartialPath(id)) || !RecordingFiles.Acquire(path, true))
                        { _error = "A recording already exists or is being used for this session UUID."; return false; }
                    }
                    _error = "";
                    _session = new Session { Id = id, Path = path, Header = copy };
                    _recording = true;
                    Enqueue(new Command { Kind = CommandKind.Begin, Session = _session, Json = RecordingFormat.Json(copy) });
                    return true;
                }
                catch (Exception e) when (RecordingFiles.Expected(e)) { _error = e.Message; return false; }
            }
        }

        public bool AppendFrame(double time, RecordingFrame frame)
        {
            lock (_gate)
            {
                if (!CanAppend(time)) return false;
                try
                {
                    RecordingFormat.Validate(frame);
                    string json = RecordingFormat.Json(new FrameRow { Sequence = _session.Sequence + 1, Time = time, Frame = frame });
                    if (!Append(time, json)) return false;
                    _session.Frames++;
                    return true;
                }
                catch (Exception e) when (RecordingFiles.Expected(e)) { StopWithError(e.Message); return false; }
            }
        }
        public bool AppendOperation(double time, RecordedOperation operation)
        {
            lock (_gate)
            {
                if (!CanAppend(time)) return false;
                try
                {
                    RecordingFormat.Validate(operation);
                    var snapshot = new RecordedOperation { ActorId = operation.ActorId, ActorName = operation.ActorName, TargetId = operation.TargetId,
                        Label = operation.Label, Phase = operation.Phase, Detail = operation.Detail, Important = operation.Important, Time = time };
                    string json = RecordingFormat.Json(new OperationRow { Sequence = _session.Sequence + 1, Time = time, Operation = snapshot });
                    if (!Append(time, json)) return false;
                    _session.Operations++;
                    return true;
                }
                catch (Exception e) when (RecordingFiles.Expected(e)) { StopWithError(e.Message); return false; }
            }
        }
        bool CanAppend(double time)
        {
            if (_disposed || !_recording || _session == null) return false;
            if (RecordingFormat.Finite(time) && time >= _session.Time && time >= 0) return true;
            _error = "Recording timestamps must be finite, non-negative and ordered.";
            return false;
        }
        bool Append(double time, string json)
        {
            var command = new Command { Kind = CommandKind.Append, Session = _session, Json = json };
            if (_queuedBytes + command.Cost > MaximumQueuedBytes)
            { StopWithError("Recording stopped because its disk buffer is full. The accepted prefix is being saved."); return false; }
            Enqueue(command); _session.Time = time; _session.Sequence++;
            return true;
        }
        public bool Finish(double time, string reason) => Finish(time, reason, false);

        /// <summary>Save the accepted prefix after a capture failure without marking it as a complete session.</summary>
        public bool FinishInterrupted(double time, string reason) => Finish(time, reason, true);

        bool Finish(double time, string reason, bool interrupted)
        {
            lock (_gate)
            {
                if (!CanAppend(time)) return false;
                if (interrupted) _error = string.IsNullOrEmpty(reason) ? "Recording interrupted." : reason;
                FinishLocked(time, reason, interrupted);
                return true;
            }
        }
        void FinishLocked(double time, string reason, bool interrupted)
        {
            reason = reason ?? "";
            if (reason.Length > 1024) reason = reason.Substring(0, 1024);
            var summary = new RecordingSummary { Duration = time, RecordCount = _session.Sequence, FrameCount = _session.Frames,
                OperationCount = _session.Operations, Reason = reason, Interrupted = interrupted };
            _recording = false; _saving = true;
            // One small control command is reserved beyond the data budget.
            Enqueue(new Command { Kind = CommandKind.Finish, Session = _session, Summary = summary });
        }
        void StopWithError(string message)
        {
            _error = message;
            if (_recording && _session != null) FinishLocked(_session.Time, message, true);
        }
        void Enqueue(Command command)
        {
            _queue.Enqueue(command); _queuedBytes += command.Cost; _idle.Reset(); _wake.Set();
        }
        public string PathFor(string id) => Path.Combine(_directory, RecordingFormat.Id(id) + ".json");
        string PartialPath(string id) => Path.Combine(_directory, id + RecordingFiles.PartialSuffix);
        public bool WaitForIdle(int milliseconds)
        {
            if (milliseconds < 0) throw new ArgumentOutOfRangeException(nameof(milliseconds));
            return _idle.Wait(milliseconds);
        }
        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed) return;
                if (_recording) FinishLocked(_session.Time, "Recorder disposed", false);
                _disposed = true; _stop = true; _wake.Set();
            }
            _worker.Join(5000);
        }
    }
}
