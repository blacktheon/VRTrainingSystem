using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DSTA.VRNet.Recording
{
    public sealed partial class RecordingStore
    {
        public IReadOnlyList<RecordingInfo> List()
        {
            var result = new List<RecordingInfo>();
            try
            {
                if (Directory.Exists(_directory))
                    foreach (string path in Directory.EnumerateFiles(_directory, "*.json"))
                    {
                        string name = Path.GetFileName(path);
                        bool partial = name.EndsWith(RecordingFiles.PartialSuffix, StringComparison.OrdinalIgnoreCase);
                        string idText = partial ? name.Substring(0, name.Length - RecordingFiles.PartialSuffix.Length) : Path.GetFileNameWithoutExtension(name);
                        if (!Guid.TryParse(idText, out var id) || id == Guid.Empty) continue;
                        if (!string.Equals(idText, id.ToString("N"), StringComparison.Ordinal)) continue;
                        result.Add(RecordingFiles.Inspect(path, id.ToString("N"), partial));
                    }
            }
            catch (Exception e) when (RecordingFiles.Expected(e)) { lock (_gate) _error = e.Message; }
            lock (_gate)
            {
                if (_session != null)
                {
                    result.RemoveAll(info => info.Id == _session.Id);
                    result.Add(new RecordingInfo { Id = _session.Id, Header = _session.Header, Duration = _session.Time,
                        Status = _recording ? RecordingStatus.Recording : RecordingStatus.Saving, IsProtected = true, Error = _error });
                }
            }
            return result.OrderByDescending(info => info.Header?.StartedUtc, StringComparer.Ordinal).ToArray();
        }

        /// <summary>Best-effort cap on finished recordings. Protect the latest, active readers and any excluded by the caller.</summary>
        public int TrimToBudget(long maxBytes, Func<RecordingInfo, bool> eligible = null)
        {
            if (maxBytes <= 0 || IsRecording || IsSaving) return 0;
            var finished = List().Where(r => r.Status == RecordingStatus.Complete).ToArray();
            long used = finished.Sum(r => r.Size);
            int removed = 0;
            for (int i = finished.Length - 1; i > 0 && used > maxBytes; i--)
            {
                var info = finished[i];
                if (info.IsProtected || (eligible != null && !eligible(info))) continue;
                // Delete re-checks ownership under the same lock used by new readers.
                if (!Delete(info.Id, out _)) continue;
                used -= info.Size;
                removed++;
            }
            return removed;
        }

        public bool Delete(string id, out string error)
        {
            error = "";
            try
            {
                string canonical = RecordingFormat.Id(id), path = PathFor(canonical);
                lock (RecordingFiles.Gate)
                {
                    if (!RecordingFiles.Acquire(path, true)) { error = "This recording is being recorded, saved, recovered or replayed."; return false; }
                    try
                    {
                        string partial = PartialPath(canonical);
                        if (!File.Exists(path) && !File.Exists(partial)) { error = "The recording no longer exists."; return false; }
                        if (File.Exists(path)) File.Delete(path);
                        if (File.Exists(partial)) File.Delete(partial);
                        RecordingFiles.DeleteOptional(Path.Combine(_directory, canonical + RecordingFiles.MetadataSuffix));
                        RecordingFiles.DeleteOptional(path + ".index");
                        foreach (var suffix in new[] { ".notes.json", ".analysis.json" })
                        {
                            var sidecar = Path.Combine(_directory, canonical + suffix);
                            RecordingFiles.DeleteOptional(sidecar);
                            RecordingFiles.DeleteOptional(sidecar + ".tmp");
                        }
                        return true;
                    }
                    finally { RecordingFiles.Release(path); }
                }
            }
            catch (Exception e) when (RecordingFiles.Expected(e)) { error = e.Message; return false; }
        }
    }
}
