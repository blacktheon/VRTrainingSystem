#nullable disable
using System;

namespace DSTA.VRNet.Archive
{
    // This DTO is compiled by both Unity and the optional PC application.
    [Serializable] public sealed class DebriefFlag
    {
        public string Id = "", ActorId = "", Fact = "", Question = "";
        public double Time;
        public int SuggestedScore = -1;
    }

    [Serializable] public sealed class DebriefReport
    {
        public const int CurrentRevision = 1, MaxFlags = 32;
        public int Version = 1, Revision, TotalFlags;
        public string RecordingId = "", OriginalSha256 = "", Status = "pending", Model = "";
        public DebriefFlag[] Flags = Array.Empty<DebriefFlag>();

        public bool Matches(string id, string sha)
        {
            if (Version != 1 || Revision != CurrentRevision || RecordingId != id || OriginalSha256 != sha ||
                !ArchiveProtocol.IsId(id) || !ArchiveProtocol.IsHash(sha) || Model == null || Model.Length > 128 ||
                (Status != "evidence" && Status != "ready") || Flags == null || Flags.Length > MaxFlags || TotalFlags < Flags.Length)
                return false;
            foreach (var flag in Flags)
                if (flag == null || string.IsNullOrEmpty(flag.Id) || flag.Id.Length > 128 ||
                    flag.ActorId == null || flag.ActorId.Length > 1024 || !double.IsFinite(flag.Time) || flag.Time < 0 ||
                    string.IsNullOrEmpty(flag.Fact) || flag.Fact.Length > 512 || flag.Question == null || flag.Question.Length > 512 ||
                    flag.SuggestedScore < -1 || flag.SuggestedScore > 2) return false;
            return true;
        }

        public string ResultLabel() => Status != "ready" ? "Flags ready · AI pending" :
            Flags.Length == 0 ? "No matching events" : string.IsNullOrEmpty(Model) ? "Evidence only" : "AI review complete";
    }
}
