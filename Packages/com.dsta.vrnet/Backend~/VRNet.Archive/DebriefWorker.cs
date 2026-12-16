using System.Collections.Concurrent;
using System.Threading.Channels;
using DSTA.VRNet.Archive;

namespace VRNet.Backend;

// Only a paired tablet with the original acceptance receipt requests analysis.
// A missing report is requested again after a restart. Upload never waits for inference.
public sealed class DebriefWorker(BackendOptions options,ArchiveStore store, ILogger<DebriefWorker> log) : BackgroundService
{
    readonly Channel<string> queue=Channel.CreateBounded<string>(32);
    readonly ConcurrentDictionary<string,byte> pending=new();
    readonly ConcurrentDictionary<string,DateTime> retry=new();

    public async Task<DebriefReport> Request(string id,string sha)
    {
        if(!ArchiveProtocol.IsId(id)||!ArchiveProtocol.IsHash(sha))throw new ArchiveException(400,"Invalid review request.");
        var receipt=store.List().FirstOrDefault(x=>x.RecordingId==id);
        if(receipt==null||receipt.OriginalSha256!=sha)return new DebriefReport{Status="absent",RecordingId=id,OriginalSha256=sha};
        var report=await store.Review(id);
        if(report==null||report.Revision<DebriefReport.CurrentRevision)
            report=new DebriefReport{RecordingId=id,OriginalSha256=sha};
        if(report.Status!="ready"&&(!retry.TryGetValue(id,out var due)||due<=DateTime.UtcNow)&&pending.TryAdd(id,0))
            if(!queue.Writer.TryWrite(id))pending.TryRemove(id,out _);
        return report;
    }

    protected override async Task ExecuteAsync(CancellationToken token)
    {
        using var client=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(90)};
        await foreach(string id in queue.Reader.ReadAllAsync(token))
        {
            try
            {
                var receipt=store.List().FirstOrDefault(x=>x.RecordingId==id);
                if(receipt==null)continue;
                var report=await store.Review(id);
                if(report==null||report.Revision<DebriefReport.CurrentRevision)
                {
                    await using var input=await store.OpenArchive(id);
                    report=await DebriefAnalysis.Analyze(input,token);
                    report.RecordingId=id;
                    report.OriginalSha256=receipt.OriginalSha256;
                    await store.Review(id,report);
                }
                if(report.Status!="ready")
                {
                    if(options.Model.Length>0) await DebriefAnalysis.Suggest(client,options.Model,report.Flags,token);
                    report.Model=options.Model;report.Status="ready";
                    await store.Review(id,report);
                }
                retry.TryRemove(id,out _);
            }
            catch(Exception e) when(!token.IsCancellationRequested)
            {
                retry[id]=DateTime.UtcNow.AddMinutes(2);
                log.LogWarning("Local review {Id} deferred ({Reason}). Original recording unaffected.",id,e.GetType().Name);
            }
            finally{pending.TryRemove(id,out _);}
        }
    }
}
