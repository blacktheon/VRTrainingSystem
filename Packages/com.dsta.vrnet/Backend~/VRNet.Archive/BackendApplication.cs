using System.IO.Compression;
using System.Net;
using System.Text.Json;
using DSTA.VRNet.Archive;

namespace VRNet.Backend;

public static class BackendApplication
{
    public static WebApplication Build(BackendOptions options)
    {
        options.Root=Path.GetFullPath(options.Root);
        var identity=new BackendIdentity(options);
        var builder=WebApplication.CreateBuilder(new WebApplicationOptions{Args=Array.Empty<string>(),ContentRootPath=AppContext.BaseDirectory});

        builder.Logging.AddProvider(new ArchiveFileLog(Path.Combine(options.Root,"Logs")));
        builder.Logging.AddFilter("Microsoft.AspNetCore",LogLevel.Warning);
        builder.WebHost.ConfigureKestrel(server=>
        {
            server.Limits.MaxRequestBodySize=ArchiveProtocol.ChunkBytes;
            server.Limits.MaxConcurrentConnections=64;
            server.Listen(options.LoopbackOnly?IPAddress.Loopback:IPAddress.Any,options.HttpsPort,o=>o.UseHttps(identity.Certificate));
            server.Listen(IPAddress.Loopback,options.BrowserPort);
        });
        builder.Services.AddSingleton(options);builder.Services.AddSingleton(identity);
        builder.Services.AddSingleton(new ArchiveStore(options.Root,identity.Config.ServerId));
        builder.Services.AddHostedService<DiscoveryService>();
        builder.Services.AddSingleton<DebriefWorker>();
        builder.Services.AddHostedService(sp=>sp.GetRequiredService<DebriefWorker>());
        var app=builder.Build();
        app.Lifetime.ApplicationStopped.Register(identity.Certificate.Dispose);
        app.Use(async(context,next)=>
        {
            context.Response.Headers.CacheControl="no-store";
            context.Response.Headers.XContentTypeOptions="nosniff";
            try
            {
                bool api=context.Request.Path.StartsWithSegments("/v1");
                if(api)
                {
                    if(!context.Request.IsHttps){context.Response.StatusCode=404;return;}
                    if(!ArchiveProtocol.Equal(context.Request.Headers["X-VRNet-Archive-Key"].ToString(),identity.Config.Token))
                    {context.Response.StatusCode=401;return;}
                }
                else if(context.Request.IsHttps || !IPAddress.IsLoopback(context.Connection.RemoteIpAddress??IPAddress.None) ||
                    !(context.Request.Host.Host.Equals("localhost",StringComparison.OrdinalIgnoreCase) || context.Request.Host.Host=="127.0.0.1" || context.Request.Host.Host=="[::1]"))
                {context.Response.StatusCode=404;return;}
                await next(context);
            }
            catch(ArchiveException e){if(!context.Response.HasStarted){context.Response.StatusCode=e.Code;await context.Response.WriteAsJsonAsync(new ArchiveStatus{Error=e.Message},ArchiveJson.Options);}}
            catch(Exception e)when(e is JsonException or InvalidDataException or BadHttpRequestException)
            {if(!context.Response.HasStarted){context.Response.StatusCode=400;await context.Response.WriteAsJsonAsync(new ArchiveStatus{Error="Malformed request."},ArchiveJson.Options);}}
            catch(OperationCanceledException)when(context.RequestAborted.IsCancellationRequested){ }
            catch(Exception e)
            {app.Logger.LogError(e,"Archive request failed");if(!context.Response.HasStarted){context.Response.StatusCode=500;await context.Response.WriteAsJsonAsync(new ArchiveStatus{Error="PC archive unavailable. Check storage and logs."},ArchiveJson.Options);}}
        });
        app.MapPost("/v1/archives",async(HttpContext c,ArchiveStore store)=>
        {
            var bytes=new byte[65537];int count=0,n;
            while(count<bytes.Length && (n=await c.Request.Body.ReadAsync(bytes.AsMemory(count),c.RequestAborted))>0)count+=n;
            if(count>65536)throw new ArchiveException(413,"Manifest is too large.");
            var m=JsonSerializer.Deserialize<ArchiveManifest>(bytes.AsSpan(0,count),ArchiveJson.Options)??throw new ArchiveException(400,"Missing manifest.");
            return Results.Json(await store.Begin(m),ArchiveJson.Options);
        });
        app.MapGet("/v1/archives/{id}",async(string id,ArchiveStore store)=>Results.Json(await store.Status(id),ArchiveJson.Options));
        app.MapPut("/v1/archives/{id}/chunk",async(string id,long offset,HttpContext c,ArchiveStore store)=>
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(c.RequestAborted);timeout.CancelAfter(TimeSpan.FromSeconds(90));
            var status=await store.Chunk(id,offset,c.Request.ContentLength??-1,c.Request.Headers["X-VRNet-Chunk-SHA256"].ToString(),c.Request.Body,timeout.Token);
            return Results.Json(status,ArchiveJson.Options);
        });
        app.MapPost("/v1/archives/{id}/complete",async(string id,ArchiveStore store)=>Results.Json(await store.Complete(id),ArchiveJson.Options));
        app.MapPost("/v1/archives/{id}/restart",async(string id,ArchiveStore store)=>Results.Json(await store.Restart(id),ArchiveJson.Options));
        app.MapPost("/v1/archives/{id}/review",async(string id,string sha,DebriefWorker worker)=>
            Results.Json(await worker.Request(id,sha),ArchiveJson.Options));
        app.MapGet("/",()=>Results.Content(ArchiveBrowser.Html,"text/html"));
        app.MapGet("/health",()=>Results.Json(new{Status="ready",ServerId=identity.Config.ServerId}));
        app.MapGet("/admin/recordings",(ArchiveStore store)=>Results.Json(new{Address=identity.Config.Address,Root=Path.Combine(options.Root,"Recordings"),Recordings=store.List()},ArchiveJson.Options));
        app.MapDelete("/admin/recordings/{id}",async(string id,HttpContext c,ArchiveStore store)=>
        {
            if(!IsLocalAction(c.Request,"delete-recording"))return Results.StatusCode(403);
            await store.Delete(id);return Results.NoContent();
        });
        app.MapGet("/admin/tablet-config",()=>Results.File(ArchiveJson.Bytes(identity.Config),"application/json","vrnet-tablet.json"));
        app.MapGet("/admin/download/{id}",async(string id,string? format,HttpContext c,ArchiveStore store)=>
        {
            await using var file=await store.OpenArchive(id);bool raw=format=="json";
            c.Response.ContentType=raw?"application/json":"application/gzip";
            c.Response.Headers.ContentDisposition="attachment; filename=\""+id+(raw?".json":".json.gz")+"\"";
            if(raw){await using var gzip=new GZipStream(file,CompressionMode.Decompress);await gzip.CopyToAsync(c.Response.Body,c.RequestAborted);}
            else{c.Response.ContentLength=file.Length;await file.CopyToAsync(c.Response.Body,c.RequestAborted);}
        });
        return app;
    }

    internal static bool IsLocalAction(HttpRequest request,string action)
    {
        string origin=request.Headers.Origin.ToString(),expected=request.Scheme+"://"+request.Host;
        return request.Headers["X-VRNet-Local-Action"]==action &&
            (string.IsNullOrEmpty(origin)||string.Equals(origin,expected,StringComparison.OrdinalIgnoreCase));
    }
}
