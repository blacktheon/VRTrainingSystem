using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DSTA.VRNet.Recording;
using UnityEngine;

namespace DSTA.VRNet.Archive
{
    public sealed partial class VRNetArchive
    {
        readonly Dictionary<string, DateTime> _reviewDue = new();
        readonly Dictionary<string, string> _reviewStatus = new();
        readonly HashSet<string> _updateOnOpen = new();
        DateTime _nextReview;
        public int ReviewRevision { get; private set; }
        public bool LocalReviewEnabled => Configured && _config.Review;

        public DebriefReport Report(string id)
        {
            if (!ArchiveProtocol.IsId(id) || Recorder == null) return null;
            var cache = ReadCache(id);
            var hash = cache.Receipt?.OriginalSha256;
            var file = new FileInfo(Recorder.Store.PathFor(id));
            if (!file.Exists || file.LastWriteTimeUtc.Ticks != cache.SourceTicks || hash == null) return null;
            var path = Path.Combine(Recorder.Store.DirectoryPath, id + ".analysis.json");
            try
            {
                if (!File.Exists(path) || new FileInfo(path).Length > 1024 * 1024) return null;
                var report = JsonUtility.FromJson<DebriefReport>(File.ReadAllText(path));
                return report != null && report.Matches(id, hash) ? report : null;
            }
            catch (Exception) { return null; }
        }

        public string ReviewStatus(string id)
        {
            _reviewStatus.TryGetValue(id, out var state);
            if (!LocalReviewEnabled || !UploadEnabled) return "Manual review";
            return state ?? "Review pending";
        }
        // Refresh only the opened legacy replay. Do not resubmit the entire library after an upgrade.
        public void ReviewOnOpen(string id)
        {
            if (!LocalReviewEnabled || !UploadEnabled || !ArchiveProtocol.IsId(id)) return;
            _updateOnOpen.Add(id);
            _reviewDue.Remove(id);
        }
        void SetReview(string id, string status)
        {
            if (_reviewStatus.TryGetValue(id, out var current) && current == status) return;
            _reviewStatus[id] = status; StatusRevision++;
        }
        bool ReviewDue(string id, RecordingInfo candidate)
        {
            var now=DateTime.UtcNow;
            if (!LocalReviewEnabled || _nextReview>now) return false;
            _reviewDue.TryGetValue(id, out var due);
            if (due>now) return false;
            if (candidate!=null)
            {
                // Give each due recording a turn, even when earlier ones are still pending.
                _reviewDue.TryGetValue(candidate.Id,out var earlier);
                if (earlier<=due) return false;
            }
            var receipt = ReadCache(id).Receipt;
            if (receipt.ServerId != _config.ServerId) return false;
            try
            {
                var cached = Report(id);
                if (cached?.Status == "ready" && cached.OriginalSha256 == receipt.OriginalSha256)
                {
                    if (cached.Revision < DebriefReport.CurrentRevision && _updateOnOpen.Contains(id)) return true;
                    _updateOnOpen.Remove(id);
                    SetReview(id, cached.ResultLabel()); _reviewDue[id] = DateTime.MaxValue; return false;
                }
            }
            catch (Exception) { /* Retrieve the authenticated report again if the local cache is damaged. */ }
            return true;
        }
        async Task FetchReview(string id, CancellationToken token)
        {
            var config = _config;
            var hash = ReadCache(id).Receipt.OriginalSha256;
            _reviewDue[id] = DateTime.UtcNow.AddMinutes(2);
            try
            {
                string path = "/v1/archives/" + id + "/review?sha=" + hash;
                var reply = await ArchiveConnection.Request(config, "POST", path, null, null, 512 * 1024, 8, token);
                CheckPairing(config, token);
                var report = JsonUtility.FromJson<DebriefReport>(Encoding.UTF8.GetString(reply.Bytes));
                if (report == null || report.RecordingId != id || report.OriginalSha256 != hash || report.Version != 1) throw new IOException();
                if (report.Status == "absent")
                {
                    _updateOnOpen.Remove(id);
                    _reviewDue[id] = DateTime.MaxValue; SetReview(id, "Manual review · no PC copy"); return;
                }
                if (report.Status == "pending")
                {
                    _reviewDue[id] = DateTime.UtcNow.AddSeconds(4); SetReview(id, "PC reviewing"); return;
                }
                if (!report.Matches(id, hash)) throw new IOException();
                // The instructor may have removed the tablet copy while this request was in flight.
                var current = new FileInfo(Recorder.Store.PathFor(id));
                if (!current.Exists || current.LastWriteTimeUtc.Ticks != ReadCache(id).SourceTicks) return;
                ArchiveFiles.WriteAtomic(Path.Combine(Recorder.Store.DirectoryPath, id + ".analysis.json"), JsonUtility.ToJson(report));
                bool ready = report.Status == "ready";
                _updateOnOpen.Remove(id);
                _reviewDue[id] = ready ? DateTime.MaxValue : DateTime.UtcNow.AddSeconds(12);
                SetReview(id, report.ResultLabel());
                ReviewRevision++;
            }
            catch (Exception e) when (!(e is OperationCanceledException))
            {
                _nextReview = DateTime.UtcNow.AddSeconds(30);
                SetReview(id, "Review pending · offline");
                if (e is IOException && _idle.IsSet) await DiscoverPair(config, token);
            }
        }
    }
}
