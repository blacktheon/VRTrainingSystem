using System;
using System.IO;

namespace DSTA.VRNet.Recording
{
    public sealed partial class RecordingStore
    {
        sealed class Output : IDisposable
        {
            internal Session Session;
            internal FileStream Stream;
            internal StreamWriter Writer;
            internal long Rows;
            public void Dispose() { try { Writer?.Dispose(); } finally { Stream?.Dispose(); } }
        }

        void Work()
        {
            Output output = null;
            try
            {
                while (true)
                {
                    Command command;
                    lock (_gate)
                    {
                        command = _queue.Count == 0 ? null : _queue.Dequeue();
                        if (command != null) _queuedBytes = Math.Max(0, _queuedBytes - command.Cost);
                    }
                    if (command == null)
                    {
                        try { output?.Writer.Flush(); } catch (Exception e) when (RecordingFiles.Expected(e)) { FailWorker(e, ref output); }
                        lock (_gate)
                        {
                            if (_queue.Count == 0) { _idle.Set(); if (_stop) break; }
                        }
                        _wake.WaitOne(1000);
                        continue;
                    }
                    try
                    {
                        switch (command.Kind)
                        {
                            case CommandKind.Recover:
                                RecoverInterrupted(); lock (_gate) _recovering = false;
                                break;
                            case CommandKind.Begin:
                                Directory.CreateDirectory(_directory);
                                output = new Output { Session = command.Session };
                                output.Stream = new FileStream(PartialPath(command.Session.Id), FileMode.CreateNew, FileAccess.Write, FileShare.Read, 65536);
                                output.Writer = new StreamWriter(output.Stream, RecordingFormat.Utf8, 65536, true) { NewLine = "\n" };
                                output.Writer.WriteLine(RecordingFormat.HeaderPrefix + command.Json + RecordingFormat.HeaderSuffix);
                                output.Writer.Flush();
                                break;
                            case CommandKind.Append:
                                if (output == null || output.Session != command.Session) throw new IOException("The recording writer is unavailable.");
                                if (output.Rows++ > 0) output.Writer.Write(',');
                                output.Writer.WriteLine(command.Json);
                                break;
                            case CommandKind.Finish:
                                if (output == null || output.Session != command.Session) throw new IOException("The recording writer is unavailable.");
                                output.Writer.WriteLine(RecordingFormat.Footer(command.Summary));
                                output.Writer.Flush(); output.Stream.Flush(true); output.Dispose(); output = null;
                                File.Move(PartialPath(command.Session.Id), command.Session.Path);
                                RecordingFiles.WriteMetadata(command.Session.Path, command.Session.Header, command.Summary);
                                lock (_gate) { _session = null; _saving = false; RecordingFiles.Release(command.Session.Path); }
                                break;
                        }
                    }
                    catch (Exception e) when (RecordingFiles.Expected(e)) { FailWorker(e, ref output); }
                }
            }
            finally
            {
                try { output?.Dispose(); } catch (Exception e) when (RecordingFiles.Expected(e)) { }
                lock (_gate)
                {
                    if (_session != null) RecordingFiles.Release(_session.Path);
                    _session = null; _recording = _saving = _recovering = false; _idle.Set();
                }
            }
        }

        void FailWorker(Exception error, ref Output output)
        {
            try { output?.Dispose(); } catch (Exception e) when (RecordingFiles.Expected(e)) { }
            output = null;
            lock (_gate)
            {
                _error = "Recording file error: " + error.Message;
                if (_session != null) RecordingFiles.Release(_session.Path);
                _session = null; _recording = _saving = _recovering = false; _queue.Clear(); _queuedBytes = 0;
            }
        }
    }
}
