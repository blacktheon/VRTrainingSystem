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
                        return true;
                    }
                    finally { RecordingFiles.Release(path); }
                }
            }
            catch (Exception e) when (RecordingFiles.Expected(e)) { error = e.Message; return false; }
        }
    }
}
