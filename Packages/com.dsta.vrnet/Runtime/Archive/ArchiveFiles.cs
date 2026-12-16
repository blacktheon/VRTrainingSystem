#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;

namespace DSTA.VRNet.Archive
{
    /// <summary>Bounded file preparation shared by the tablet and receiver tests. Never changes the source.</summary>
    public static class ArchiveFiles
    {
        static readonly string[] CacheSuffixes = { ".json.gz", ".json.gz.tmp", ".state.json", ".state.json.tmp" };
        public static string[] CleanupOrphans(string directory, Func<string, bool> sourceExists, string busyId)
        {
            var ids = new HashSet<string>(); var removed = new List<string>();
            if (!Directory.Exists(directory)) return removed.ToArray();
            foreach (string path in Directory.EnumerateFiles(directory))
            {
                string name = Path.GetFileName(path);
                if (name.Length <= 32) continue;
                string id = name.Substring(0, 32), suffix = name.Substring(32);
                if (ArchiveProtocol.IsId(id) && Array.IndexOf(CacheSuffixes, suffix) >= 0) ids.Add(id);
            }
            foreach (string id in ids)
            {
                if (id == busyId || sourceExists(id)) continue;
                foreach (string suffix in CacheSuffixes) File.Delete(Path.Combine(directory, id + suffix));
                removed.Add(id);
            }
            return removed.ToArray();
        }
        public static ArchiveManifest Prepare(string source, string destination, string id, string tabletId,
            string tabletName, CancellationToken cancellation, Action checkpoint)
        {
            if (!ArchiveProtocol.IsId(id) || !ArchiveProtocol.IsId(tabletId) ||
                Path.GetFileName(source) != id + ".json") throw new InvalidDataException("Not a finalized recording.");
            string temporary = destination + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destination)));
            try
            {
                cancellation.ThrowIfCancellationRequested();
                var manifest = new ArchiveManifest { RecordingId = id, TabletId = tabletId,
                    TabletName = (tabletName ?? "Tablet").Substring(0, Math.Min(128, (tabletName ?? "Tablet").Length)) };
                using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
                using (var output = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
                using (var sha = SHA256.Create())
                {
                    manifest.OriginalBytes = input.Length;
                    if (input.Length <= 0 || input.Length > ArchiveProtocol.MaximumOriginalBytes)
                        throw new InvalidDataException("Recording exceeds archive size limit.");
                    using (var gzip = new GZipStream(output, CompressionLevel.Optimal, true))
                    {
                        byte[] buffer = new byte[65536]; int count;
                        while (true)
                        {
                            cancellation.ThrowIfCancellationRequested(); checkpoint?.Invoke();
                            count = input.Read(buffer, 0, buffer.Length); if (count == 0) break;
                            sha.TransformBlock(buffer, 0, count, null, 0); gzip.Write(buffer, 0, count);
                            if (output.Position > ArchiveProtocol.MaximumCompressedBytes) throw new InvalidDataException("Compressed recording is too large.");
                        }
                    }
                    sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0); manifest.OriginalSha256 = ArchiveProtocol.Hex(sha.Hash);
                    output.Flush(true); manifest.CompressedBytes = output.Length;
                }
                manifest.CompressedSha256 = HashFile(temporary, cancellation, checkpoint);
                if (!ArchiveProtocol.ValidManifest(manifest)) throw new InvalidDataException("Invalid recording archive.");
                if (File.Exists(destination)) File.Delete(destination);
                File.Move(temporary, destination);
                return manifest;
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        public static string HashFile(string path, CancellationToken cancellation, Action checkpoint = null)
        {
            using (var sha = SHA256.Create())
            using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
            {
                byte[] buffer = new byte[65536]; int count;
                while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                { cancellation.ThrowIfCancellationRequested(); checkpoint?.Invoke(); sha.TransformBlock(buffer, 0, count, null, 0); }
                sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0); return ArchiveProtocol.Hex(sha.Hash);
            }
        }
        public static void WriteAtomic(string path, string json)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temporary = path + ".tmp";
            using (var output = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(output)) { writer.Write(json); writer.Flush(); output.Flush(true); }
            if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path);
        }
    }
}
