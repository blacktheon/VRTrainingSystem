using DSTA.VRNet.Archive;
using VRNet.Backend;

static void Check(bool ok, string message)
{
    if (!ok) throw new InvalidOperationException(message);
    Console.WriteLine("PASS " + message);
}

var root = Path.Combine(Path.GetTempPath(), "VRNetTest-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    string server = Guid.NewGuid().ToString("N"), tablet = Guid.NewGuid().ToString("N");
    var store = new ArchiveStore(root,server,0);
    async Task<(ArchiveManifest manifest, ArchiveStatus status)> Send(bool interrupted)
    {
        var id = Guid.NewGuid().ToString("N");
        string path = Path.Combine(root,id+".json"), zip = path + ".gz";
        File.WriteAllText(path, $$$"""
            {"Header":{"SchemaVersion":1,"SessionId":"{{{id}}}","StartedUtc":"2026-08-01T12:00:00Z","SampleRate":10},"Records":[
            {"Kind":"frame","Sequence":1,"Time":0,"Frame":{"Actors":[],"States":[]}}
            ,{"Kind":"operation","Sequence":2,"Time":1,"Operation":{"ActorId":"alpha","TargetId":"switch","Phase":"Changed","Detail":"untrusted free text"}}
            ,{"Kind":"operation","Sequence":3,"Time":2,"Operation":{"ActorId":"beta","TargetId":"switch","Phase":"Changed"}}
            ,{"Kind":"operation","Sequence":4,"Time":3,"Operation":{"ActorId":"beta","TargetId":"switch","Phase":"Released"}}
            ,{"Kind":"operation","Sequence":5,"Time":4,"Operation":{"ActorId":"alpha","TargetId":"roster","Phase":"Disconnected"}}
            ],"Summary":{"Duration":8,"FrameCount":1,"OperationCount":4,"RecordCount":5,"Interrupted":{{{(interrupted?"true":"false")}}} } }
            """);
        var manifest = ArchiveFiles.Prepare(path,zip,id,tablet,"Demo",default,null!);
        byte[] payload = File.ReadAllBytes(zip);
        await store.Begin(manifest);
        async Task Part(int offset, byte[] chunk, string? hash = null) =>
            await store.Chunk(id,offset,chunk.Length,hash??ArchiveProtocol.Hash(chunk),new MemoryStream(chunk),default);

        bool rejected = false;
        try { await Part(0,payload,new string('a',64)); } catch (ArchiveException) { rejected=true; }
        Check(rejected && (await store.Status(id)).ReceivedBytes == 0, "Invalid chunk leaves the resume position unchanged");
        await Part(0,payload[..35]);
        store=new ArchiveStore(root,server,0);
        Check((await store.Begin(manifest)).ReceivedBytes == 35,"Resume after a PC restart");
        await Part(35,payload[35..]);
        var result=await store.Complete(id);
        for(int tries=0;tries<200 && result.Phase=="verifying";tries++)
        {
            await Task.Delay(25);
            result=await store.Status(id);
        }
        return (manifest,result);
    }
    var (manifest,status)=await Send(false);
    Check(status.Phase=="uploaded" && ArchiveProtocol.Matches(status.Receipt,manifest,server),"Receipt for verified recording");
    string id=manifest.RecordingId;
    await using(var input=await store.OpenArchive(id))
    {
        var evidence=await DebriefAnalysis.Analyze(input,default);
        Check(evidence.Flags.Length==2 && evidence.Flags[0].Time==2 && evidence.Flags[0].ActorId=="beta" &&
            evidence.Flags[1].Time==4 && evidence.Flags.All(f=>!f.Fact.Contains("untrusted")), "Shared actions and disconnects have timestamped evidence");
    }
    await store.Delete(id);
    store=new ArchiveStore(root,server,0);
    Check((await store.Begin(manifest)).Phase=="uploaded" && store.List().Length==0 &&
        File.Exists(Path.Combine(root,id+".json")), "Deleting the PC copy preserves the receipt and independent source");
    var (_,invalid)=await Send(true);
    Check(invalid.Phase=="failed" && store.List().Length==0, "Interrupted recordings are ineligible");
}
finally { Directory.Delete(root,true); }
