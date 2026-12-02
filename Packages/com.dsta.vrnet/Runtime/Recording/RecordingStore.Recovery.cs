using System;
using System.IO;

namespace DSTA.VRNet.Recording
{
    public sealed partial class RecordingStore
    {
        void RecoverInterrupted()
        {
            Directory.CreateDirectory(_directory);
            foreach (string partial in Directory.EnumerateFiles(_directory, "*" + RecordingFiles.PartialSuffix))
            {
                string name = Path.GetFileName(partial);
                string idText = name.Substring(0, name.Length - RecordingFiles.PartialSuffix.Length);
                if (!Guid.TryParse(idText, out var guid) || guid == Guid.Empty) continue;
                string id = guid.ToString("N"), path = PathFor(id);
                if (!RecordingFiles.Acquire(path, true)) continue;
                try
                {
                    if (File.Exists(path)) continue;
                    RecordingFiles.RejectLink(partial);
                    RecordingHeader header;
                    RecordingSummary summary;
                    using (var stream = new FileStream(partial, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 65536))
                    {
                        var lines = new RecordingLines(stream);
                        header = RecordingFormat.ParseHeader(lines.Read(maximumBytes: RecordingFormat.MaximumHeaderBytes));
                        if (RecordingFormat.Id(header.SessionId) != id) throw new InvalidDataException("Interrupted recording ID does not match its filename.");
                        long end = lines.Position, sequence = 0, frames = 0, operations = 0;
                        double time = 0;
                        bool terminated = lines.Terminated;
                        summary = null;
                        while (true)
                        {
                            try
                            {
                                string line = lines.Read();
                                if (line == null) break;
                                if (line.StartsWith(RecordingFormat.SummaryPrefix, StringComparison.Ordinal))
                                {
                                    var footer = RecordingFormat.ParseSummary(line);
                                    if (footer.RecordCount == sequence && footer.FrameCount == frames && footer.OperationCount == operations && footer.Duration >= time) summary = footer;
                                    break;
                                }
                                var tag = RecordingFormat.ParseRecord(line, sequence, time, out _);
                                sequence = tag.Sequence; time = tag.Time;
                                if (tag.Kind == "frame") frames++; else operations++;
                                end = lines.Position; terminated = lines.Terminated;
                            }
                            catch (Exception e) when (e is InvalidDataException || e is ArgumentException) { break; }
                        }
                        if (frames == 0) throw new InvalidDataException("Interrupted recording contains no complete snapshots.");
                        summary = summary ?? new RecordingSummary { Duration = time, RecordCount = sequence, FrameCount = frames,
                            OperationCount = operations, Reason = "Recovered after interruption", Interrupted = true };
                        stream.SetLength(end); stream.Position = end;
                        using var writer = new StreamWriter(stream, RecordingFormat.Utf8, 65536, true) { NewLine = "\n" };
                        if (!terminated) writer.WriteLine();
                        writer.WriteLine(RecordingFormat.Footer(summary)); writer.Flush(); stream.Flush(true);
                    }
                    File.Move(partial, path);
                    RecordingFiles.WriteMetadata(path, header, summary);
                }
                catch (Exception e) when (RecordingFiles.Expected(e))
                { lock (_gate) _error = "Could not recover a recording: " + e.Message; }
                finally { RecordingFiles.Release(path); }
            }
        }
    }
}
