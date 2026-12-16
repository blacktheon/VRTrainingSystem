using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using DSTA.VRNet.Archive;

namespace VRNet.Backend;

public sealed class ArchiveStore
{
    sealed class Checkpoint
    { public ArchiveManifest Manifest=new();public long Offset;public string Phase="receiving",Error=""; }
    readonly string root,serverId;
    readonly long reserve;
    readonly ConcurrentDictionary<string,SemaphoreSlim> gates=new();
    readonly ConcurrentDictionary<string,byte> verifying=new();
    readonly ConcurrentDictionary<string,(ArchiveReceipt receipt,string path)> completed=new();
    readonly ConcurrentDictionary<string,ArchiveReceipt> accepted=new();
    readonly SemaphoreSlim verificationSlots=new(2);
    readonly SemaphoreSlim admission=new(1);
    public ArchiveStore(string root,string serverId,long reserveBytes=2L*1024*1024*1024)
    {
        this.root=Path.GetFullPath(root);this.serverId=serverId;reserve=reserveBytes;
        Directory.CreateDirectory(Path.Combine(this.root,"Incoming"));Directory.CreateDirectory(Path.Combine(this.root,"Recordings"));
        Directory.CreateDirectory(Path.Combine(this.root,"Config","AcceptedRecordings"));
        foreach(string path in Directory.EnumerateFiles(Path.Combine(this.root,"Config","AcceptedRecordings"),"*.json"))
        {
            var r=ArchiveJson.Read<ArchiveReceipt>(path);
            if(!ArchiveProtocol.IsId(r.RecordingId)||Path.GetFileNameWithoutExtension(path)!=r.RecordingId||r.ServerId!=serverId||
                !ArchiveProtocol.IsHash(r.OriginalSha256)||r.OriginalBytes<=0)throw new InvalidDataException("Invalid accepted-recording receipt.");
            accepted[r.RecordingId]=r;
        }
        foreach(string path in Directory.EnumerateFiles(Path.Combine(this.root,"Recordings"),"receipt.json",SearchOption.AllDirectories))
        {
            var r=ArchiveJson.Read<ArchiveReceipt>(path);
            if(ArchiveProtocol.IsId(r.RecordingId) && File.Exists(Path.Combine(Path.GetDirectoryName(path)!,"recording.json.gz")))
            {completed[r.RecordingId]=(r,Path.GetDirectoryName(path)!);Remember(r);}
        }
    }
    static void Id(string id) {if(!ArchiveProtocol.IsId(id))throw new ArchiveException(400,"Invalid recording ID.");}
    string Folder(string id) {Id(id);return Path.Combine(root,"Incoming",id);}
    public string IncomingFile(string id)=>Path.Combine(Folder(id),"recording.json.gz");
    public string ArchiveFile(string id) {Id(id);return completed.TryGetValue(id,out var r)&&File.Exists(Path.Combine(r.path,"recording.json.gz"))?Path.Combine(r.path,"recording.json.gz"):throw new ArchiveException(404,"Recording not found.");}
    public ArchiveReceipt[] List()=>completed.Values.Where(v=>File.Exists(Path.Combine(v.path,"recording.json.gz"))).Select(v=>v.receipt).OrderByDescending(r=>r.ReceivedUtc).ToArray();
    ArchiveReceipt Remember(ArchiveReceipt receipt)
    {
        if(accepted.TryGetValue(receipt.RecordingId,out var prior))
        {
            if(prior.OriginalBytes!=receipt.OriginalBytes||prior.OriginalSha256!=receipt.OriginalSha256)throw new InvalidDataException("Accepted recording content conflicts with stored archive.");
            return prior;
        }
        // No replay payload, crew metadata or tablet name is retained in this durable acceptance ledger.
        var minimal=new ArchiveReceipt {ServerId=serverId,RecordingId=receipt.RecordingId,ReceivedUtc=receipt.ReceivedUtc,
            OriginalBytes=receipt.OriginalBytes,OriginalSha256=receipt.OriginalSha256,CompressedBytes=receipt.CompressedBytes,CompressedSha256=receipt.CompressedSha256};
        ArchiveJson.Save(Path.Combine(root,"Config","AcceptedRecordings",receipt.RecordingId+".json"),minimal);
        accepted[receipt.RecordingId]=minimal;return minimal;
    }
    public async Task<Stream> OpenArchive(string id)
    {
        var gate=Gate(id);await gate.WaitAsync();
        try{return new FileStream(ArchiveFile(id),FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete,65536,true);}
        finally{gate.Release();}
    }
    public async Task<DSTA.VRNet.Archive.DebriefReport?> Review(string id,DSTA.VRNet.Archive.DebriefReport? save=null)
    {
        Id(id);
        var gate=Gate(id);await gate.WaitAsync();
        try
        {
            if(!completed.TryGetValue(id,out var record))return null;
            string path=Path.Combine(record.path,"analysis.json");
            if(save!=null)
            {
                if(save.RecordingId!=id||save.OriginalSha256!=record.receipt.OriginalSha256)throw new InvalidDataException("Wrong review identity.");
                ArchiveJson.Save(path,save);
                return save;
            }
            if(!File.Exists(path))return null;
            var report=ArchiveJson.Read<DSTA.VRNet.Archive.DebriefReport>(path);
            return report.Version==1&&report.RecordingId==id&&report.OriginalSha256==record.receipt.OriginalSha256?report:null;
        }
        finally{gate.Release();}
    }
    public async Task Delete(string id)
    {
        var gate=Gate(id);await gate.WaitAsync();
        try
        {
            if(!completed.TryGetValue(id,out var record))
            {if(accepted.ContainsKey(id))return;throw new ArchiveException(404,"Recording not found.");}
            Remember(record.receipt); // Must survive deletion and a missed tablet acknowledgement.
            string path=Path.GetFullPath(record.path), archiveRoot=Path.GetFullPath(Path.Combine(root,"Recordings"))+Path.DirectorySeparatorChar;
            if(!path.StartsWith(archiveRoot,StringComparison.OrdinalIgnoreCase)||Path.GetFileName(path)!=id)
                throw new InvalidDataException("Recording directory is outside its expected archive path.");
            if(Directory.Exists(path))Directory.Delete(path,true);
            completed.TryRemove(id,out _);
        }
        finally{gate.Release();}
    }
    SemaphoreSlim Gate(string id) {Id(id);return gates.GetOrAdd(id,_=>new SemaphoreSlim(1));}
    void Save(string id,Checkpoint state)=>ArchiveJson.Save(Path.Combine(Folder(id),"state.json"),state);
    Checkpoint Load(string id)
    {
        string path=Path.Combine(Folder(id),"state.json");if(!File.Exists(path))throw new ArchiveException(404,"Transfer not found.");
        var state=ArchiveJson.Read<Checkpoint>(path);
        if(state.Phase=="verifying" && !verifying.ContainsKey(id)){state.Phase="receiving";Save(id,state);}
        if(state.Phase!="verifying")
        {
            using var stream=new FileStream(IncomingFile(id),FileMode.OpenOrCreate,FileAccess.Write,FileShare.Read);
            if(stream.Length<state.Offset){state.Offset=0;state.Phase="receiving";state.Error="";Save(id,state);}
            if(stream.Length!=state.Offset){stream.SetLength(state.Offset);stream.Flush(true);}
        }
        return state;
    }
    ArchiveStatus Result(Checkpoint s)=>new(){ServerId=serverId,RecordingId=s.Manifest.RecordingId,Phase=s.Phase,Error=s.Error,ReceivedBytes=s.Offset,CompressedBytes=s.Manifest.CompressedBytes};
    ArchiveStatus Result(ArchiveReceipt r)=>new(){ServerId=serverId,RecordingId=r.RecordingId,Phase="uploaded",ReceivedBytes=r.CompressedBytes,CompressedBytes=r.CompressedBytes,Receipt=Remember(r)};
    public async Task<ArchiveStatus> Begin(ArchiveManifest manifest)
    {
        if(!ArchiveProtocol.ValidManifest(manifest))throw new ArchiveException(400,"Invalid transfer manifest or size limit exceeded.");
        string id=manifest.RecordingId;var gate=Gate(id);await gate.WaitAsync();
        try
        {
            if(accepted.TryGetValue(id,out var receipt))
            {if(!ArchiveProtocol.Matches(receipt,manifest,serverId))throw new ArchiveException(409,"A different recording already uses this ID.");return Result(receipt);}
            if(completed.TryGetValue(id,out var done))
            {if(!ArchiveProtocol.Matches(done.receipt,manifest,serverId))throw new ArchiveException(409,"A different recording already uses this ID.");return Result(done.receipt);}
            if(File.Exists(Path.Combine(Folder(id),"state.json")))
            {
                var previous=Load(id);var m=previous.Manifest;
                if(m.OriginalBytes!=manifest.OriginalBytes || m.OriginalSha256!=manifest.OriginalSha256 || m.CompressedBytes!=manifest.CompressedBytes || m.CompressedSha256!=manifest.CompressedSha256)
                    throw new ArchiveException(409,"A different transfer already uses this ID.");
                return Result(previous);
            }
            await admission.WaitAsync();
            try
            {
                ReclaimAbandoned();
                if(Directory.EnumerateDirectories(Path.Combine(root,"Incoming")).Take(65).Count()>=64)throw new ArchiveException(503,"Too many active uploads; try again later.");
                if(new DriveInfo(Path.GetPathRoot(root)!).AvailableFreeSpace<manifest.CompressedBytes+reserve)throw new ArchiveException(507,"PC archive storage is full.");
                Directory.CreateDirectory(Folder(id));var state=new Checkpoint{Manifest=manifest};Save(id,state);return Result(state);
            }
            finally{admission.Release();}
        }
        finally{gate.Release();}
    }
    void ReclaimAbandoned()
    {
        var folders=Directory.GetDirectories(Path.Combine(root,"Incoming"));int count=folders.Length;
        if(count<64)return;
        var cutoff=DateTime.UtcNow.AddHours(-24);
        foreach(string folder in folders.OrderBy(p=>File.GetLastWriteTimeUtc(Path.Combine(p,"state.json"))))
        {
            if(count<64)break;
            string id=Path.GetFileName(folder);if(!ArchiveProtocol.IsId(id)||verifying.ContainsKey(id))continue;
            var gate=Gate(id);if(!gate.Wait(0))continue;
            try
            {
                string checkpoint=Path.Combine(Folder(id),"state.json");
                if(verifying.ContainsKey(id)||!File.Exists(checkpoint)||File.GetLastWriteTimeUtc(checkpoint)>cutoff)continue;
                // Only our canonical incoming folder is reclaimed. Verified Recordings are never touched.
                Directory.Delete(Folder(id),true);count--;
            }
            finally{gate.Release();}
        }
    }
    public async Task<ArchiveStatus> Status(string id)
    {
        var gate=Gate(id);await gate.WaitAsync();try{return accepted.TryGetValue(id,out var receipt)?Result(receipt):completed.TryGetValue(id,out var done)?Result(done.receipt):Result(Load(id));}finally{gate.Release();}
    }
    public async Task<ArchiveStatus> Chunk(string id,long offset,long length,string sha,Stream input,CancellationToken cancel)
    {
        if(length<=0 || length>ArchiveProtocol.ChunkBytes || !ArchiveProtocol.IsHash(sha))throw new ArchiveException(400,"Invalid chunk.");
        var gate=Gate(id);await gate.WaitAsync(cancel);
        string temporary=Path.Combine(Folder(id),"chunk.tmp");
        try
        {
            if(accepted.ContainsKey(id)||completed.ContainsKey(id))throw new ArchiveException(409,"Recording is already complete.");
            var state=Load(id);
            if(state.Phase!="receiving" || offset!=state.Offset || length>state.Manifest.CompressedBytes-offset)throw new ArchiveException(409,"Refresh transfer status before sending this chunk.");
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);var buffer=new byte[65536];long count=0;
            await using(var chunk=new FileStream(temporary,FileMode.Create,FileAccess.Write,FileShare.None,65536,true))
            {
                int n;while((n=await input.ReadAsync(buffer,cancel))>0)
                {count+=n;if(count>length)throw new ArchiveException(400,"Chunk exceeds declared size.");hash.AppendData(buffer,0,n);await chunk.WriteAsync(buffer.AsMemory(0,n),cancel);}
                if(count!=length || ArchiveProtocol.Hex(hash.GetHashAndReset())!=sha)throw new ArchiveException(400,"Chunk length or checksum differs.");
                chunk.Flush(true);
            }
            await using(var target=new FileStream(IncomingFile(id),FileMode.OpenOrCreate,FileAccess.Write,FileShare.Read,65536,true))
            {target.Position=offset;await using var chunk=File.OpenRead(temporary);await chunk.CopyToAsync(target,cancel);target.Flush(true);}
            state.Offset=checked(offset+length);Save(id,state);return Result(state);
        }
        finally{if(File.Exists(temporary))File.Delete(temporary);gate.Release();}
    }
    public async Task<ArchiveStatus> Restart(string id)
    {
        var gate=Gate(id);await gate.WaitAsync();try
        {
            if(accepted.TryGetValue(id,out var receipt))return Result(receipt);
            if(completed.TryGetValue(id,out var done))return Result(done.receipt);
            var state=Load(id);if(state.Phase=="verifying")throw new ArchiveException(409,"Verification is still running.");
            state.Offset=0;state.Phase="receiving";state.Error="";Save(id,state);using(var stream=File.Create(IncomingFile(id)))stream.Flush(true);return Result(state);
        }finally{gate.Release();}
    }
    public async Task<ArchiveStatus> Complete(string id)
    {
        var gate=Gate(id);await gate.WaitAsync();try
        {
            if(accepted.TryGetValue(id,out var receipt))return Result(receipt);
            if(completed.TryGetValue(id,out var done))return Result(done.receipt);
            var state=Load(id);if(state.Phase=="failed")return Result(state);
            if(state.Offset!=state.Manifest.CompressedBytes)throw new ArchiveException(409,"Transfer is incomplete.");
            state.Phase="verifying";Save(id,state);
            if(verifying.TryAdd(id,0)) _=Task.Run(()=>Verify(id,state));
            return Result(state);
        }finally{gate.Release();}
    }
    async Task Verify(string id,Checkpoint state)
    {
        await verificationSlots.WaitAsync();try
        {
            var receipt=RecordingValidator.Verify(IncomingFile(id),state.Manifest,serverId,CancellationToken.None);
            using var h=ArchiveJson.Parse(receipt.HeaderJson);string day=DateTimeOffset.Parse(h.RootElement.GetProperty("StartedUtc").GetString()!).UtcDateTime.ToString("yyyy-MM-dd");
            string destination=Path.Combine(root,"Recordings",day,receipt.TabletId,id);
            var gate=Gate(id);await gate.WaitAsync();try
            {
                ArchiveJson.Save(Path.Combine(Folder(id),"receipt.json"),receipt);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);Directory.Move(Folder(id),destination);
                completed[id]=(receipt,destination);
                Remember(receipt);
            }finally{gate.Release();}
        }
        catch(Exception error)
        {
            var gate=Gate(id);await gate.WaitAsync();try
            {state.Phase="failed";state.Error=error is InvalidDataException or JsonException or KeyNotFoundException?"Verification failed: "+error.Message:"Archive could not be saved. Check PC storage and logs.";
                // If promotion succeeded but receipt persistence failed, Status/Begin retry Remember before acknowledging.
                if(!completed.ContainsKey(id))Save(id,state);Console.Error.WriteLine($"Verification {id}: {error}");}
            finally{gate.Release();}
        }
        finally{verifying.TryRemove(id,out _);verificationSlots.Release();}
    }
}
