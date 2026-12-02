using System;
using System.Collections.Generic;
using System.IO;
using System.Security;

namespace DSTA.VRNet.Recording
{
    internal static class RecordingFiles
    {
        internal const string PartialSuffix = ".partial.json", MetadataSuffix = ".meta.json";
        internal static readonly object Gate = new object();
        static readonly Dictionary<string, int> Leases = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        internal static bool Acquire(string path, bool exclusive)
        {
            lock (Gate)
            {
                Leases.TryGetValue(path, out int count);
                if (count < 0 || exclusive && count != 0) return false;
                Leases[path] = exclusive ? -1 : count + 1;
                return true;
            }
        }
        internal static void Release(string path)
        {
            lock (Gate)
            {
                if (!Leases.TryGetValue(path, out int count)) return;
                if (count <= 1) Leases.Remove(path); else Leases[path] = count - 1;
            }
        }
        internal static bool Protected(string path) { lock (Gate) return Leases.ContainsKey(path); }
        internal static bool Expected(Exception e) => e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is SecurityException || e is ArgumentException || e is NotSupportedException;
        internal static void DeleteOptional(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch (Exception e) when (Expected(e)) { }
        }
        internal static void RejectLink(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("Recording file links are not supported.");
        }

        internal static RecordingInfo Inspect(string path, string id, bool partial)
        {
            var info = new RecordingInfo { Id = id, Status = RecordingStatus.Invalid, Error = "", IsProtected = Protected(Path.Combine(Path.GetDirectoryName(path), id + ".json")) };
            try
            {
                RejectLink(path);
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                info.Size = file.Length;
                var lines = new RecordingLines(file);
                info.Header = RecordingFormat.ParseHeader(lines.Read(maximumBytes: RecordingFormat.MaximumHeaderBytes));
                if (RecordingFormat.Id(info.Header.SessionId) != id) throw new InvalidDataException("The recording ID does not match its filename.");
                if (partial)
                {
                    if (!info.IsProtected) throw new InvalidDataException("This unfinished recording could not be recovered. Its source file has been preserved.");
                    info.Status = RecordingStatus.Recording;
                    return info;
                }
                var summary = RecordingFormat.ParseSummary(RecordingFormat.ReadFooter(file));
                if (summary.FrameCount == 0) throw new InvalidDataException("The recording contains no snapshots to replay.");
                info.Duration = summary.Duration;
                info.Status = summary.Interrupted ? RecordingStatus.Interrupted : RecordingStatus.Complete;
            }
            catch (Exception e) when (Expected(e)) { info.Error = e.Message; }
            return info;
        }

        [Serializable]
        sealed class Metadata
        {
            public int Version = 1;
            public RecordingHeader Header;
            public RecordingSummary Summary;
            public long Size, ModifiedUtcTicks;
        }
        internal static void WriteMetadata(string path, RecordingHeader header, RecordingSummary summary)
        {
            string temporary = path + ".metadata-" + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var file = new FileInfo(path);
                string destination = Path.Combine(file.DirectoryName, Path.GetFileNameWithoutExtension(path) + MetadataSuffix);
                var metadata = new Metadata { Header = header, Summary = summary, Size = file.Length, ModifiedUtcTicks = file.LastWriteTimeUtc.Ticks };
                File.WriteAllText(temporary, RecordingFormat.Json(metadata, RecordingFormat.MaximumHeaderBytes), RecordingFormat.Utf8);
                if (File.Exists(destination)) File.Delete(destination);
                File.Move(temporary, destination);
            }
            catch (Exception e) when (Expected(e)) { /* The recording itself is authoritative. */ }
            finally { DeleteOptional(temporary); }
        }
    }
}
