#nullable disable
using System;
using System.Security.Cryptography;
using System.Text;

namespace DSTA.VRNet.Archive
{
    [Serializable] public sealed class ArchiveBackendConfig
    {
        public bool Enabled, Review;
        public string ServerId = "", Address = "", Token = "", CertificateSha256 = "";
        public int DiscoveryPort = 5544;
    }
    [Serializable] public sealed class ArchiveManifest
    {
        public int Version = 1;
        public string RecordingId = "", TabletId = "", TabletName = "";
        public long OriginalBytes, CompressedBytes;
        public string OriginalSha256 = "", CompressedSha256 = "";
    }
    [Serializable] public sealed class ArchiveReceipt
    {
        public string ServerId = "", RecordingId = "", TabletId = "", TabletName = "", ReceivedUtc = "";
        public long OriginalBytes, CompressedBytes;
        public string OriginalSha256 = "", CompressedSha256 = "", HeaderJson = "", SummaryJson = "";
    }
    [Serializable] public sealed class ArchiveStatus
    {
        public string ServerId = "", RecordingId = "", Phase = "", Error = "";
        public long ReceivedBytes, CompressedBytes;
        public ArchiveReceipt Receipt;
    }
    [Serializable] public sealed class ArchiveDiscovery
    {
        public string Protocol = ArchiveProtocol.Name, Nonce = "", ServerId = "", Proof = "";
        public int Port;
    }
    public static class ArchiveProtocol
    {
        public const string Name = "vrnet-recording-1";
        public const int ChunkBytes = 4 * 1024 * 1024;
        public const long MaximumOriginalBytes = 10L * 1024 * 1024 * 1024;
        public const long MaximumCompressedBytes = 4L * 1024 * 1024 * 1024;
        public static bool IsId(string id) => id != null && id.Length == 32 && Guid.TryParseExact(id,"N",out _) && id == id.ToLowerInvariant();
        public static bool IsHash(string hash)
        {
            if (hash == null || hash.Length != 64) return false;
            foreach(char c in hash) if (!(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f')) return false;
            return true;
        }
        public static bool Equal(string a, string b)
        {
            if(a == null || b == null || a.Length != b.Length) return false;
            int difference=0; for(int i=0;i<a.Length;i++) difference |= a[i]^b[i]; return difference==0;
        }
        public static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
        public static string Hash(byte[] bytes) { using(var sha=SHA256.Create()) return Hex(sha.ComputeHash(bytes)); }
        public static string Proof(string token,string value)
        { using(var mac=new HMACSHA256(Encoding.UTF8.GetBytes(token))) return Hex(mac.ComputeHash(Encoding.UTF8.GetBytes(value))); }
        public static bool ValidManifest(ArchiveManifest m) => m != null && m.Version==1 && IsId(m.RecordingId) && IsId(m.TabletId) &&
            m.TabletName != null && m.TabletName.Length<=128 && m.OriginalBytes>0 && m.OriginalBytes<=MaximumOriginalBytes &&
            m.CompressedBytes>0 && m.CompressedBytes<=MaximumCompressedBytes && IsHash(m.OriginalSha256) && IsHash(m.CompressedSha256);
        public static bool ValidConfig(ArchiveBackendConfig c) => c != null && IsId(c.ServerId) && IsHash(c.Token) && IsHash(c.CertificateSha256) &&
            c.DiscoveryPort>0 && c.DiscoveryPort<=65535 && ValidAddress(c.Address);
        public static bool ValidAddress(string address) => Uri.TryCreate(address,UriKind.Absolute,out var uri) &&
            uri.Scheme=="https" && string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment) && uri.AbsolutePath=="/";
        public static bool Matches(ArchiveReceipt r,ArchiveManifest m,string serverId) => r != null && r.ServerId==serverId &&
            r.RecordingId==m.RecordingId && r.OriginalBytes==m.OriginalBytes && Equal(r.OriginalSha256,m.OriginalSha256);
    }
}
