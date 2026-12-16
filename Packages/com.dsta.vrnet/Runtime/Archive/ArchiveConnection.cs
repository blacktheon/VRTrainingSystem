using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace DSTA.VRNet.Archive
{
    /// <summary>Paired HTTPS and authenticated local discovery for tablet requests.</summary>
    internal static class ArchiveConnection
    {
        internal readonly struct Reply
        {
            public readonly byte[] Bytes;
            public readonly string ETag;
            public Reply(byte[] bytes, string etag) { Bytes = bytes; ETag = etag; }
        }

        sealed class Pin : CertificateHandler
        {
            readonly string _hash;
            public Pin(string hash) => _hash = hash;
            protected override bool ValidateCertificate(byte[] data) => ArchiveProtocol.Equal(ArchiveProtocol.Hash(data), _hash);
        }

        sealed class LimitedResponse : DownloadHandlerScript
        {
            readonly MemoryStream _bytes = new();
            readonly int _limit;
            public LimitedResponse(int limit) : base(new byte[16384]) => _limit = limit;
            protected override bool ReceiveData(byte[] data, int length)
            {
                if (length == 0) return true;
                if (data == null || length < 0 || _bytes.Length + length > _limit) return false;
                _bytes.Write(data, 0, length);
                return true;
            }
            protected override byte[] GetData() => _bytes.ToArray();
        }

        internal static async Task<Reply> Request(ArchiveBackendConfig config, string method, string path,
            byte[] bytes, string hash, int responseLimit, int timeout, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            using var request = new UnityWebRequest(config.Address.TrimEnd('/') + path, method);
            request.downloadHandler = new LimitedResponse(responseLimit);
            request.certificateHandler = new Pin(config.CertificateSha256);
            request.redirectLimit = 0;
            request.timeout = timeout;
            request.SetRequestHeader("X-VRNet-Archive-Key", config.Token);
            if (bytes != null)
            {
                request.uploadHandler = new UploadHandlerRaw(bytes);
                request.SetRequestHeader("Content-Type", hash == null ? "application/json" : "application/octet-stream");
            }
            if (hash != null) request.SetRequestHeader("X-VRNet-Chunk-SHA256", hash);
            var operation = request.SendWebRequest();
            try
            {
                while (!operation.isDone) await Task.Delay(50, token);
                token.ThrowIfCancellationRequested();
            }
            catch { request.Abort(); throw; }
            if (request.result != UnityWebRequest.Result.Success)
                throw new IOException(request.responseCode == 401 ? "PC setup key was rejected. Import its current setup JSON." :
                    request.responseCode > 0 ? "Paired PC request returned " + request.responseCode + "." :
                    "Cannot reach the paired PC. Check its address and network.");
            return new Reply(request.downloadHandler.data, request.GetResponseHeader("ETag"));
        }

        internal static string Discover(ArchiveBackendConfig config, CancellationToken token)
        {
            string nonce = Guid.NewGuid().ToString("N");
            var query = new ArchiveDiscovery { Nonce = nonce, Proof = ArchiveProtocol.Proof(config.Token, "discover|" + nonce) };
            using var socket = new UdpClient(); socket.EnableBroadcast = true; socket.Client.ReceiveTimeout = 250;
            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(query));
            try { socket.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Broadcast, config.DiscoveryPort)); } catch (SocketException) { return null; }
            var until = DateTime.UtcNow.AddSeconds(2);
            while (DateTime.UtcNow < until)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var sender = new IPEndPoint(IPAddress.Any, 0); var packet = socket.Receive(ref sender);
                    if (packet.Length > 4096) continue;
                    var reply = JsonUtility.FromJson<ArchiveDiscovery>(Encoding.UTF8.GetString(packet));
                    if (reply == null || reply.Protocol != ArchiveProtocol.Name || reply.Nonce != nonce || reply.ServerId != config.ServerId ||
                        reply.Port < 1 || reply.Port > 65535) continue;
                    string proof = "reply|" + nonce + "|" + reply.ServerId + "|" + reply.Port;
                    if (ArchiveProtocol.Equal(reply.Proof, ArchiveProtocol.Proof(config.Token, proof)))
                        return "https://" + sender.Address + ":" + reply.Port;
                }
                catch (SocketException) { }
                catch (ArgumentException) { }
            }
            return null;
        }
    }
}
