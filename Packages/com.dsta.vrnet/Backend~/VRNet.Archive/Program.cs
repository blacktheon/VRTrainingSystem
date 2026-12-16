namespace VRNet.Backend;

internal static class Program
{
    static async Task Main(string[] args)
    {
        var options=new BackendOptions();bool provision=false;
        for(int i=0;i<args.Length;i++)
        {
            switch(args[i])
            {
                case "--root":options.Root=args[++i];break;
                case "--https-port":options.HttpsPort=int.Parse(args[++i]);break;
                case "--browser-port":options.BrowserPort=int.Parse(args[++i]);break;
                case "--discovery-port":options.DiscoveryPort=int.Parse(args[++i]);break;
                case "--model":options.Model=args[++i];break;
                case "--evidence-only":options.Model="";break;
                case "--loopback":options.LoopbackOnly=true;break;
                case "--provision-only":provision=true;break;
                default:throw new ArgumentException("Unknown backend option: "+args[i]);
            }
        }
        if(options.HttpsPort is <1 or >65535 || options.BrowserPort is <1 or >65535 || options.DiscoveryPort is <0 or >65535)
            throw new ArgumentException("Invalid listening port.");
        if(options.Model.Length>128) throw new ArgumentException("Model name is too long.");
        Console.WriteLine($"VRNet archive at http://127.0.0.1:{options.BrowserPort}  •  {Path.GetFullPath(options.Root)}");
        if(provision){var identity=new BackendIdentity(options);identity.Certificate.Dispose();Console.WriteLine("Provisioned backend configuration in "+Path.Combine(options.Root,"Config"));return;}
        await using var app=BackendApplication.Build(options);await app.RunAsync();
    }
}
