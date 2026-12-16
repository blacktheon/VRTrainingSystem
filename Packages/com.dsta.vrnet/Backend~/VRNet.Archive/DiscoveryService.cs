using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using DSTA.VRNet.Archive;

namespace VRNet.Backend;

internal sealed class DiscoveryService(BackendOptions options,BackendIdentity identity,ILogger<DiscoveryService> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if(options.DiscoveryPort==0)return;
        using var socket=new UdpClient(new IPEndPoint(options.LoopbackOnly?IPAddress.Loopback:IPAddress.Any,options.DiscoveryPort));
        while(!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var datagram=await socket.ReceiveAsync(stoppingToken);if(datagram.Buffer.Length>4096)continue;
                var message=JsonSerializer.Deserialize<ArchiveDiscovery>(datagram.Buffer,ArchiveJson.Options);
                if(message==null || message.Protocol!=ArchiveProtocol.Name || !ArchiveProtocol.IsId(message.Nonce) ||
                    !ArchiveProtocol.Equal(message.Proof,ArchiveProtocol.Proof(identity.Config.Token,"discover|"+message.Nonce)))continue;
                var reply=new ArchiveDiscovery{Nonce=message.Nonce,ServerId=identity.Config.ServerId,Port=options.HttpsPort};
                reply.Proof=ArchiveProtocol.Proof(identity.Config.Token,"reply|"+reply.Nonce+"|"+reply.ServerId+"|"+reply.Port);
                await socket.SendAsync(ArchiveJson.Bytes(reply),datagram.RemoteEndPoint,stoppingToken);
            }
            catch(OperationCanceledException)when(stoppingToken.IsCancellationRequested){break;}
            catch(JsonException){ }
            catch(SocketException error){logger.LogWarning("Discovery socket: {Error}",error.Message);await Task.Delay(1000,stoppingToken);}
        }
    }
}
