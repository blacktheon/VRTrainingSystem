using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using DSTA.VRNet.Archive;

namespace VRNet.Backend;

public sealed class BackendOptions
{
    public string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VRNetArchive");
    public int HttpsPort=5543,BrowserPort=5188,DiscoveryPort=5544;
    public bool LoopbackOnly;
    public string Model = "qwen2.5:7b-instruct";
}
public sealed class BackendIdentity
{
    sealed class Secrets {public string ServerId="",Token="",Password="";}
    public ArchiveBackendConfig Config {get;}
    public X509Certificate2 Certificate {get;}
    public BackendIdentity(BackendOptions options)
    {
        string directory=Path.Combine(options.Root,"Config");Directory.CreateDirectory(directory);
        string path=Path.Combine(directory,"identity.json"),cert=Path.Combine(directory,"server.pfx");
        Secrets secrets;
        if(File.Exists(path))
        {secrets=ArchiveJson.Read<Secrets>(path);if(!File.Exists(cert))throw new InvalidDataException("Backend certificate is missing. Restore Config from backup.");}
        else
        {
            if(File.Exists(cert))throw new InvalidDataException("Backend identity is missing. Restore Config from backup.");
            secrets=new(){ServerId=Guid.NewGuid().ToString("N"),Token=ArchiveProtocol.Hex(RandomNumberGenerator.GetBytes(32)),Password=Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))};
            using var rsa=RSA.Create(2048);var request=new CertificateRequest("CN=VRNet Recording Backend",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false,false,0,true));
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature|X509KeyUsageFlags.KeyEncipherment,true));
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection{new Oid("1.3.6.1.5.5.7.3.1")},true));
            var names=new SubjectAlternativeNameBuilder();names.AddDnsName("localhost");names.AddDnsName(Environment.MachineName);names.AddIpAddress(IPAddress.Loopback);
            foreach(var address in Addresses())names.AddIpAddress(address);
            request.CertificateExtensions.Add(names.Build());using var certificate=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),DateTimeOffset.UtcNow.AddYears(10));
            File.WriteAllBytes(cert,certificate.Export(X509ContentType.Pfx,secrets.Password));ArchiveJson.Save(path,secrets);
        }
        if(!ArchiveProtocol.IsId(secrets.ServerId)||!ArchiveProtocol.IsHash(secrets.Token))throw new InvalidDataException("Invalid backend identity.");
        // Windows Schannel needs a persisted key handle; EphemeralKeySet fails the server handshake.
        Certificate=X509CertificateLoader.LoadPkcs12FromFile(cert,secrets.Password,X509KeyStorageFlags.DefaultKeySet);
        Config=new(){ServerId=secrets.ServerId,Token=secrets.Token,CertificateSha256=ArchiveProtocol.Hash(Certificate.RawData),
            Address="https://"+(options.LoopbackOnly?"127.0.0.1":Addresses().FirstOrDefault()?.ToString()??"127.0.0.1")+":"+options.HttpsPort,DiscoveryPort=options.DiscoveryPort>0?options.DiscoveryPort:5544};
        ArchiveJson.Save(Path.Combine(directory,"tablet.json"),Config);
    }
    public static IPAddress[] Addresses()=>NetworkInterface.GetAllNetworkInterfaces()
        .Where(n=>n.OperationalStatus==OperationalStatus.Up && n.NetworkInterfaceType!=NetworkInterfaceType.Loopback && n.GetIPProperties().GatewayAddresses.Count>0)
        .SelectMany(n=>n.GetIPProperties().UnicastAddresses).Select(a=>a.Address)
        .Where(a=>a.AddressFamily==AddressFamily.InterNetwork && !IPAddress.IsLoopback(a) && a.GetAddressBytes()[0]!=169).Distinct().ToArray();
}
