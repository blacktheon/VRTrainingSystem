using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DSTA.VRNet.Archive;

namespace VRNet.Backend;

internal static class RecordingValidator
{
    const int MaximumLineBytes=2*1024*1024;
    public static ArchiveReceipt Verify(string path,ArchiveManifest manifest,string serverId,CancellationToken cancel)
    {
        using(var input=File.OpenRead(path))
        {
            if(input.Length!=manifest.CompressedBytes || ArchiveProtocol.Hex(SHA256.HashData(input))!=manifest.CompressedSha256)
                throw new InvalidDataException("Compressed length or checksum differs.");
        }
        using var file=File.OpenRead(path); using var gzip=new GZipStream(file,CompressionMode.Decompress);
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer=new byte[65536]; using var line=new MemoryStream();
        long bytes=0,sequence=0,records=0,frames=0;double elapsed=0;
        string? header=null,summary=null;bool closed=false;
        void Line()
        {
            // Throw on malformed UTF-8 instead of silently changing the archived content.
            string text=new UTF8Encoding(false,true).GetString(line.GetBuffer(),0,checked((int)line.Length)).TrimEnd('\r');line.SetLength(0);
            if(closed) { if(text.Length!=0)throw new InvalidDataException("Trailing data after recording."); return; }
            if(header==null)
            {
                const string end=",\"Records\":[";
                if(!text.EndsWith(end,StringComparison.Ordinal))throw new InvalidDataException("Invalid recording header.");
                using var doc=ArchiveJson.Parse(text[..^end.Length]+"}");var root=doc.RootElement;
                var h=root.GetProperty("Header");
                if(h.GetProperty("SchemaVersion").GetInt32()!=1 || !Guid.TryParse(h.GetProperty("SessionId").GetString(),out var id) || id.ToString("N")!=manifest.RecordingId)
                    throw new InvalidDataException("Recording identity differs from transfer.");
                if(!DateTimeOffset.TryParse(h.GetProperty("StartedUtc").GetString(),CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out _))
                    throw new InvalidDataException("Invalid recording start time.");
                header=h.GetRawText();return;
            }
            if(text.StartsWith("],\"Summary\":",StringComparison.Ordinal))
            {
                using var doc=ArchiveJson.Parse("{"+text[2..]);var s=doc.RootElement.GetProperty("Summary");
                double duration=s.GetProperty("Duration").GetDouble();
                if(s.GetProperty("Interrupted").GetBoolean() || frames == 0 || !double.IsFinite(duration) || duration<elapsed ||
                    s.GetProperty("RecordCount").GetInt64()!=records || s.GetProperty("FrameCount").GetInt64()!=frames || s.GetProperty("OperationCount").GetInt64()!=records-frames)
                    throw new InvalidDataException("Recording summary does not match timeline.");
                summary=s.GetRawText();closed=true;return;
            }
            if(records>0) {if(!text.StartsWith(','))throw new InvalidDataException("Missing record delimiter.");text=text[1..];}
            using(var doc=ArchiveJson.Parse(text))
            {
                var r=doc.RootElement;long next=r.GetProperty("Sequence").GetInt64();double time=r.GetProperty("Time").GetDouble();
                string? kind=r.GetProperty("Kind").GetString();var payload=r.GetProperty(kind=="frame" ? "Frame" : "Operation");
                if(next!=sequence+1 || !double.IsFinite(time) || time<elapsed || time<0 || kind is not ("frame" or "operation") ||
                    payload.ValueKind != JsonValueKind.Object)throw new InvalidDataException("Invalid or out-of-order timeline record.");
                sequence=next;elapsed=time;records++;if(kind=="frame")frames++;
            }
        }
        int read;
        while((read=gzip.Read(buffer,0,buffer.Length))>0)
        {
            cancel.ThrowIfCancellationRequested();bytes+=read;
            if(bytes>manifest.OriginalBytes)throw new InvalidDataException("Decompressed data exceeds declared size.");
            hash.AppendData(buffer,0,read);
            int start=0;
            for(int i=0;i<read;i++)if(buffer[i]==10)
            {Append(i-start);Line();start=i+1;}
            Append(read-start);
            void Append(int count)
            {if(line.Length+count>MaximumLineBytes)throw new InvalidDataException("Recording line exceeds limit.");line.Write(buffer,start,count);}
        }
        if(line.Length>0)Line();
        if(!closed || header==null || summary==null || bytes!=manifest.OriginalBytes || ArchiveProtocol.Hex(hash.GetHashAndReset())!=manifest.OriginalSha256)
            throw new InvalidDataException("Recording is incomplete or original checksum differs.");
        var receipt=new ArchiveReceipt{ServerId=serverId,RecordingId=manifest.RecordingId,TabletId=manifest.TabletId,TabletName=manifest.TabletName,
            OriginalBytes=bytes,CompressedBytes=manifest.CompressedBytes,OriginalSha256=manifest.OriginalSha256,CompressedSha256=manifest.CompressedSha256,
            ReceivedUtc=DateTime.UtcNow.ToString("O"),HeaderJson=header,SummaryJson=summary};
        // Bound the actual wire representation, including escaped metadata strings, below the tablet's 1 MiB response cap.
        if(ArchiveJson.Bytes(receipt).Length>512*1024)throw new InvalidDataException("Recording metadata exceeds the acknowledgement size limit.");
        return receipt;
    }
}
