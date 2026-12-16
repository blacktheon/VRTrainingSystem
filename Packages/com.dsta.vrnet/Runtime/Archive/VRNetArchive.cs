using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DSTA.VRNet.Recording;
using UnityEngine;

namespace DSTA.VRNet.Archive
{
    /// <summary>Tablet-only, durable outbox for finalized recordings. All HTTP runs on Unity's main context.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(VRNetRecorder))]
    public sealed partial class VRNetArchive : MonoBehaviour
    {
        public VRNetRecorder Recorder;
        public string BusyRecordingId { get; private set; }
        public string Status { get; private set; } = "Archive not configured";
        public string Address => _config?.Address ?? "";
        public bool Configured => ArchiveProtocol.ValidConfig(_config);
        public bool UploadEnabled => Configured && _config.Enabled;
        public int StatusRevision { get; private set; }
        [Serializable] sealed class Cache
        { public long SourceTicks; public ArchiveManifest Manifest; public ArchiveReceipt Receipt; }
        readonly Dictionary<string, string> _states = new();
        readonly Dictionary<string, DateTime> _retryAt = new();
        readonly Dictionary<string, int> _failures = new();
        readonly Dictionary<string, Cache> _cache = new();
        readonly HashSet<string> _restartRequested = new();
        readonly ManualResetEventSlim _idle = new(true);
        ArchiveBackendConfig _config;
        CancellationTokenSource _lifetime, _cycle;
        Task _running;
        string _root, _tabletId, _tabletName;
        bool _background;
        DateTime _nextSweep;

        async void OnEnable()
        {
            var lifetime = new CancellationTokenSource();
            _lifetime = lifetime;
            if (_running != null) await _running;
            if (lifetime.IsCancellationRequested) return;
            _cache.Clear(); _states.Clear(); _reviewStatus.Clear(); Retry();
            if (!Recorder) Recorder = GetComponent<VRNetRecorder>();
            _root = Path.Combine(Recorder.Store.DirectoryPath, "Archive");
            _tabletName = SystemInfo.deviceName;
            try
            {
                Directory.CreateDirectory(_root);
                string identity = Path.Combine(_root, "tablet-id.txt");
                _tabletId = File.Exists(identity) ? File.ReadAllText(identity).Trim() : "";
                if (!ArchiveProtocol.IsId(_tabletId)) { _tabletId = Guid.NewGuid().ToString("N"); ArchiveFiles.WriteAtomic(identity, _tabletId); }
                string local = Path.Combine(_root, "backend.json");
                _config = File.Exists(local) ? JsonUtility.FromJson<ArchiveBackendConfig>(File.ReadAllText(local)) : new ArchiveBackendConfig();
                Update();
                _running = Run(lifetime.Token);
            }
            catch (Exception e) { Status = "Archive storage unavailable: " + e.Message; }
        }
        void OnDisable() { _lifetime?.Cancel(); _cycle?.Cancel(); _idle.Set(); }
        void OnApplicationPause(bool paused) { _background = paused; Update(); }
        void Update() { if (!_background && Recorder != null && !Recorder.Store.IsRecording && !Recorder.Store.IsSaving) _idle.Set(); else _idle.Reset(); }
        public bool IsBusy(string id) => BusyRecordingId == id;
        public string StatusFor(string id) => _states.TryGetValue(id, out var value) ? value : UploadEnabled ? "Queued" : "Local only";
        public string StatusFor(RecordingInfo info)
        {
            if (info == null || info.Status == RecordingStatus.Recording || info.Status == RecordingStatus.Saving) return "Recording / saving · not queued";
            if (info.Status != RecordingStatus.Complete) return "Incomplete · local only";
            if (!string.IsNullOrEmpty(info.Error)) return "Recording unavailable";
            if (Acknowledged(info)) return "Uploaded · " + ReviewStatus(info.Id);
            if (_states.TryGetValue(info.Id, out var value)) return value;
            return UploadEnabled ? "Pending for upload" : "Local only";
        }
        public void Retry() { _restartRequested.UnionWith(_states.Keys); _retryAt.Clear(); _failures.Clear(); _reviewDue.Clear(); _nextReview=default; }
        public bool Configure(string setupJson, string address, bool enabled, bool review, out string error)
        {
            try
            {
                var next = string.IsNullOrWhiteSpace(setupJson) ? JsonUtility.FromJson<ArchiveBackendConfig>(JsonUtility.ToJson(_config ?? new ArchiveBackendConfig())) : JsonUtility.FromJson<ArchiveBackendConfig>(setupJson);
                if (!string.IsNullOrWhiteSpace(address)) next.Address = address.Trim().TrimEnd('/');
                next.Enabled = enabled; next.Review = review;
                if (!ArchiveProtocol.ValidConfig(next)) { error = "Import the PC setup JSON and enter its https:// address."; return false; }
                ArchiveFiles.WriteAtomic(Path.Combine(_root, "backend.json"), JsonUtility.ToJson(next));
                _cycle?.Cancel(); _config = next; _states.Clear(); _reviewStatus.Clear(); StatusRevision++; Retry(); error = null; return true;
            }
            catch (Exception) { error = "Could not save archive settings. Check the setup JSON and tablet storage."; return false; }
        }
        void State(string id, string value)
        { if (StatusFor(id) != value) { _states[id] = value; StatusRevision++; } }
        string CachePath(string id) => Path.Combine(_root, id + ".state.json");
        Cache ReadCache(string id)
        {
            if (!ArchiveProtocol.IsId(id) || _root == null) return new Cache();
            if (_cache.TryGetValue(id, out var cached)) return cached;
            try { cached = JsonUtility.FromJson<Cache>(File.ReadAllText(CachePath(id))); } catch { }
            return _cache[id] = cached ?? new Cache();
        }
        void SaveCache(string id, Cache cache) { ArchiveFiles.WriteAtomic(CachePath(id), JsonUtility.ToJson(cache)); _cache[id] = cache; }
        public bool Acknowledged(RecordingInfo info)
        {
            if (info == null || Recorder == null || string.IsNullOrEmpty(_root)) return false;
            var cache = ReadCache(info.Id);
            // Acceptance is terminal for this immutable recording ID. Copies are not synchronized after upload.
            var file = new FileInfo(Recorder.Store.PathFor(info.Id));
            return file.Exists && file.LastWriteTimeUtc.Ticks == cache.SourceTicks && file.Length == info.Size &&
                ArchiveProtocol.ValidManifest(cache.Manifest) && cache.Manifest.RecordingId == info.Id &&
                ArchiveProtocol.IsId(cache.Receipt?.ServerId) && ArchiveProtocol.Matches(cache.Receipt, cache.Manifest, cache.Receipt.ServerId);
        }
        async Task Run(CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    if (Recorder != null && DateTime.UtcNow >= _nextSweep)
                    {
                        _nextSweep = DateTime.UtcNow.AddSeconds(30);
                        string directory = Recorder.Store.DirectoryPath;
                        try
                        {
                            foreach (string id in ArchiveFiles.CleanupOrphans(_root, id => File.Exists(Path.Combine(directory, id + ".json")) ||
                                File.Exists(Path.Combine(directory, id + ".partial.json")) || File.Exists(Path.Combine(directory, id + ".meta.json")), BusyRecordingId))
                            { _cache.Remove(id); _states.Remove(id); _retryAt.Remove(id); _failures.Remove(id); _restartRequested.Remove(id); StatusRevision++; }
                        }
                        catch (IOException) { } // Retry cleanup later; never block upload because a cache is temporarily locked.
                        catch (UnauthorizedAccessException) { }
                    }
                    if (!UploadEnabled || Recorder == null) { Status = Configured ? "Archive uploads disabled" : "Archive not configured"; await Task.Delay(1500, token); continue; }
                    if (!_idle.IsSet) { Status = "Archive paused during training"; await Task.Delay(1000, token); continue; }
                    RecordingInfo candidate = null, review = null;
                    try
                    {
                        foreach (var info in Recorder.Store.List())
                        {
                            if (info.Status != RecordingStatus.Complete || !string.IsNullOrEmpty(info.Error) || !ArchiveProtocol.IsId(info.Id)) continue;
                            if (Acknowledged(info))
                            {
                                State(info.Id, "Uploaded · independent local copy");
                                if (ReviewDue(info.Id, review)) review = info;
                                continue;
                            }
                            if (!info.IsProtected && candidate == null && (!_retryAt.TryGetValue(info.Id, out var due) || DateTime.UtcNow >= due)) candidate = info;
                        }
                        if (candidate != null)
                        {
                            BusyRecordingId = candidate.Id; StatusRevision++;
                            using (_cycle = CancellationTokenSource.CreateLinkedTokenSource(token))
                                await Upload(candidate, _config, _cycle.Token);
                        }
                        else if (review != null)
                        {
                            using (_cycle = CancellationTokenSource.CreateLinkedTokenSource(token))
                                await FetchReview(review.Id, _cycle.Token);
                        }
                        else Status = _retryAt.Count > 0 ? "Archive waiting to retry · local copies safe" : "Archive up to date · local copies kept";
                    }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
                    catch (Exception e) when (!(e is OperationCanceledException))
                    {
                        Status = "Archive will retry · local copies safe";
                        if (candidate != null)
                        {
                            string id = candidate.Id;
                            int failures = _failures.TryGetValue(id, out int n) ? n + 1 : 1; _failures[id] = failures;
                            _retryAt[id] = DateTime.UtcNow.AddSeconds(Math.Min(300, 5 * Math.Pow(2, Math.Min(6, failures - 1))));
                            State(id, "Retry pending: " + e.Message);
                        }
                    }
                    finally { _cycle = null; if (BusyRecordingId != null) { BusyRecordingId = null; StatusRevision++; } }
                    await Task.Delay(2000, token);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { Status = "Archive stopped: " + e.Message; }
        }
        async Task Idle(CancellationToken token)
        { while (!_idle.IsSet) { Status = "Archive paused during training"; await Task.Delay(250, token); } token.ThrowIfCancellationRequested(); }
        async Task Upload(RecordingInfo info, ArchiveBackendConfig config, CancellationToken token)
        {
            string path = Recorder.Store.PathFor(info.Id);
            if (!RecordingFiles.Acquire(path, false)) return;
            try { await Transfer(info, config, token, path); }
            finally { RecordingFiles.Release(path); }
        }
        async Task Transfer(RecordingInfo info, ArchiveBackendConfig config, CancellationToken token, string source)
        {
            string id = info.Id, zip = Path.Combine(_root, id + ".json.gz");
            var file = new FileInfo(source); var cache = ReadCache(id);
            Action checkpoint = () => _idle.Wait(token);
            // Hash cached archives once per attempt; restart-safe and catches incomplete/corrupt storage.
            bool reusable = cache.Manifest != null && cache.Manifest.RecordingId == id && ArchiveProtocol.ValidManifest(cache.Manifest) && cache.SourceTicks == file.LastWriteTimeUtc.Ticks &&
                cache.Manifest.OriginalBytes == file.Length && File.Exists(zip) && new FileInfo(zip).Length == cache.Manifest.CompressedBytes;
            State(id, "Preparing upload"); Status = "Preparing recording for archive";
            if (reusable) reusable = await Task.Run(() => ArchiveFiles.HashFile(zip, token, checkpoint), token) == cache.Manifest.CompressedSha256;
            if (!reusable)
            {
                cache = new Cache { SourceTicks = file.LastWriteTimeUtc.Ticks };
                cache.Manifest = await Task.Run(() => ArchiveFiles.Prepare(source, zip, id, _tabletId, _tabletName, token, checkpoint), token);
                SaveCache(id, cache);
            }
            var manifest = cache.Manifest;
            await Idle(token);
            ArchiveStatus result;
            try { result = await Request(config, "POST", "/v1/archives", Encoding.UTF8.GetBytes(JsonUtility.ToJson(manifest)), null, token); }
            catch (IOException)
            {
                if (!await DiscoverPair(config, token)) throw;
                result = await Request(config, "POST", "/v1/archives", Encoding.UTF8.GetBytes(JsonUtility.ToJson(manifest)), null, token);
            }
            if (result.Phase == "failed" && _restartRequested.Remove(id))
                result = await Request(config, "POST", "/v1/archives/" + id + "/restart", null, null, token);
            if (result.Phase == "failed") throw new IOException("PC rejected this recording: " + result.Error);
            using (var stream = new FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                while (result.Phase == "receiving" && result.ReceivedBytes < manifest.CompressedBytes)
                {
                    await Idle(token);
                    long offset = result.ReceivedBytes;
                    if (offset < 0 || offset > manifest.CompressedBytes) throw new IOException("Invalid archive resume offset.");
                    byte[] bytes = await Task.Run(() =>
                    {
                        stream.Position = offset; var chunk = new byte[(int)Math.Min(ArchiveProtocol.ChunkBytes, manifest.CompressedBytes - offset)];
                        int read = 0; while (read < chunk.Length) { int n = stream.Read(chunk, read, chunk.Length - read); if (n == 0) throw new EndOfStreamException(); read += n; }
                        return chunk;
                    }, token);
                    State(id, "Uploading"); Status = $"Archiving recording · {100 * offset / manifest.CompressedBytes}%";
                    result = await Request(config, "PUT", "/v1/archives/" + id + "/chunk?offset=" + offset, bytes, ArchiveProtocol.Hash(bytes), token);
                    if (result.ReceivedBytes != offset + bytes.Length) throw new IOException("Unexpected archive acknowledgement.");
                }
            }
            if (result.Phase == "receiving") { await Idle(token); result = await Request(config, "POST", "/v1/archives/" + id + "/complete", null, null, token); }
            while (result.Phase == "verifying")
            {
                State(id, "PC verifying recording"); Status = "PC verifying recording";
                await Task.Delay(2000, token); await Idle(token);
                result = await Request(config, "GET", "/v1/archives/" + id, null, null, token);
            }
            if (result.Phase != "uploaded" || !ArchiveProtocol.Matches(result.Receipt, manifest, config.ServerId))
                throw new IOException(string.IsNullOrEmpty(result.Error) ? "PC has not verified this recording." : "PC rejected recording: " + result.Error);
            CheckPairing(config, token);
            cache.Receipt = result.Receipt; SaveCache(id, cache);
            File.Delete(zip); _retryAt.Remove(id); _failures.Remove(id);
            State(id, "Uploaded · local copy kept"); Status = "Recording archived · local copy kept";
        }
        async Task<bool> DiscoverPair(ArchiveBackendConfig config, CancellationToken token)
        {
            string discovered = await Task.Run(() => ArchiveConnection.Discover(config, token), token);
            CheckPairing(config, token);
            if (string.IsNullOrEmpty(discovered)) return false;
            config.Address = discovered;
            ArchiveFiles.WriteAtomic(Path.Combine(_root, "backend.json"), JsonUtility.ToJson(config));
            return true;
        }
        void CheckPairing(ArchiveBackendConfig config, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(config, _config)) throw new OperationCanceledException("The paired PC settings changed.");
        }
        static async Task<ArchiveStatus> Request(ArchiveBackendConfig config, string method, string path,
            byte[] bytes, string hash, CancellationToken token)
        {
            var reply = await ArchiveConnection.Request(config, method, path, bytes, hash, 1024 * 1024, 90, token);
            var status = JsonUtility.FromJson<ArchiveStatus>(Encoding.UTF8.GetString(reply.Bytes));
            if (status == null || status.ServerId != config.ServerId) throw new IOException("Unexpected archive server.");
            return status;
        }
    }
}
