using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace DSTA.VRNet.Recording
{
    [Serializable] internal sealed class RecordingTag { public string Kind; public long Sequence; public double Time; }
    [Serializable] internal sealed class FrameRow { public string Kind = "frame"; public long Sequence; public double Time; public RecordingFrame Frame; }
    [Serializable] internal sealed class OperationRow { public string Kind = "operation"; public long Sequence; public double Time; public RecordedOperation Operation; }
    [Serializable] internal sealed class RecordingSummary
    {
        public double Duration;
        public long RecordCount, FrameCount, OperationCount;
        public string Reason = "";
        public bool Interrupted;
    }

    /// <summary>The file is ordinary JSON. One bounded record per line permits streaming and prefix recovery.</summary>
    internal static class RecordingFormat
    {
        internal const int MaximumLineBytes = 2 * 1024 * 1024;
        internal const int MaximumHeaderBytes = 64 * 1024;
        internal const int MaximumFooterBytes = 16 * 1024;
        internal const string HeaderPrefix = "{\"Header\":", HeaderSuffix = ",\"Records\":[", SummaryPrefix = "],\"Summary\":";
        internal static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        internal static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        internal static string Id(string value)
        {
            if (!Guid.TryParse(value, out var id) || id == Guid.Empty) throw new ArgumentException("A non-empty session UUID is required.");
            return id.ToString("N");
        }

        internal static void Validate(RecordingHeader header)
        {
            if (header == null || header.SchemaVersion != 1) throw new InvalidDataException("Unsupported recording schema.");
            try { Id(header.SessionId); } catch (ArgumentException e) { throw new InvalidDataException(e.Message, e); }
            if (!Finite(header.SampleRate) || header.SampleRate <= 0 || header.SampleRate > 240)
                throw new InvalidDataException("The sample rate must be finite and between 0 and 240 Hz.");
            Text(header.Scenario, 1024); Text(header.Title, 1024); Text(header.StartedUtc, 128); Text(header.ProjectId, 1024); Text(header.ContentVersion, 1024);
        }

        internal static void Validate(RecordingFrame frame)
        {
            if (frame == null) throw new InvalidDataException("A recording frame is required.");
            if (frame.Actors == null) frame.Actors = Array.Empty<RecordedActor>();
            if (frame.States == null) frame.States = Array.Empty<RecordedState>();
            if (frame.Actors.Length > 4096 || frame.States.Length > 4096) throw new InvalidDataException("Too many entries in a recording frame.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var actor in frame.Actors)
            {
                if (actor == null || string.IsNullOrEmpty(actor.Id) || !ids.Add(actor.Id)) throw new InvalidDataException("Actor IDs must be present and unique.");
                Text(actor.Id, 1024); Text(actor.Name, 1024); Text(actor.Role, 1024);
                Pose(actor.Root); Pose(actor.Head); Pose(actor.LeftHand); Pose(actor.RightHand);
            }
            ids.Clear();
            foreach (var state in frame.States)
            {
                if (state == null || string.IsNullOrEmpty(state.Id) || !ids.Add(state.Id)) throw new InvalidDataException("State IDs must be present and unique.");
                Text(state.Id, 1024); Text(state.Json, MaximumLineBytes / 2);
            }
        }

        internal static void Validate(RecordedOperation operation)
        {
            if (operation == null) throw new InvalidDataException("A recording operation is required.");
            Text(operation.ActorId, 1024); Text(operation.ActorName, 1024); Text(operation.TargetId, 1024);
            Text(operation.Label, 4096); Text(operation.Phase, 256); Text(operation.Detail, 16 * 1024);
        }

        static void Pose(RecordedPose pose)
        {
            if (pose == null) return;
            var p = pose.Position; var q = pose.Rotation;
            if (!Finite(p.x) || !Finite(p.y) || !Finite(p.z) || !Finite(q.x) || !Finite(q.y) || !Finite(q.z) || !Finite(q.w))
                throw new InvalidDataException("Recorded poses must contain finite values.");
        }

        static void Text(string value, int maximum)
        {
            if (value != null && value.Length > maximum) throw new InvalidDataException("A recording text field exceeds its limit.");
        }

        internal static string Json(object value, int maximumBytes = MaximumLineBytes)
        {
            string json = JsonUtility.ToJson(value);
            if (json.Length > maximumBytes || Utf8.GetByteCount(json) > maximumBytes) throw new InvalidDataException("The recording entry exceeds its size limit.");
            return json;
        }

        internal static T Parse<T>(string json)
        {
            try
            {
                RecordingJsonSyntax.Validate(json);
                return JsonUtility.FromJson<T>(json);
            }
            catch (Exception e) when (e is ArgumentException || e is FormatException)
            { throw new InvalidDataException("Invalid recording JSON.", e); }
        }

        internal static RecordingHeader ParseHeader(string line)
        {
            if (line == null || !line.StartsWith(HeaderPrefix, StringComparison.Ordinal) || !line.EndsWith(HeaderSuffix, StringComparison.Ordinal))
                throw new InvalidDataException("The recording header is missing or malformed.");
            var header = Parse<RecordingHeader>(line.Substring(HeaderPrefix.Length, line.Length - HeaderPrefix.Length - HeaderSuffix.Length));
            Validate(header);
            return header;
        }

        internal static RecordingSummary ParseSummary(string line)
        {
            if (line == null || !line.StartsWith(SummaryPrefix, StringComparison.Ordinal) || !line.EndsWith("}", StringComparison.Ordinal))
                throw new InvalidDataException("The recording is unfinished. Recover it through RecordingStore before replay.");
            var summary = Parse<RecordingSummary>(line.Substring(SummaryPrefix.Length, line.Length - SummaryPrefix.Length - 1));
            if (summary == null || !Finite(summary.Duration) || summary.Duration < 0 || summary.RecordCount < 0 ||
                summary.FrameCount < 0 || summary.OperationCount < 0 || summary.FrameCount > summary.RecordCount ||
                summary.OperationCount != summary.RecordCount - summary.FrameCount)
                throw new InvalidDataException("Invalid recording summary.");
            Text(summary.Reason, 1024);
            return summary;
        }

        internal static string RecordJson(string line, long previousSequence)
        {
            if (string.IsNullOrEmpty(line)) throw new InvalidDataException("A recording entry is empty.");
            if (previousSequence == 0)
            {
                if (line[0] != '{') throw new InvalidDataException("Invalid first recording entry.");
                return line;
            }
            if (line[0] != ',') throw new InvalidDataException("A recording entry separator is missing.");
            return line.Substring(1);
        }

        internal static RecordingTag ParseRecord(string line, long previousSequence, double previousTime, out string json)
        {
            json = RecordJson(line, previousSequence);
            var tag = Parse<RecordingTag>(json);
            if (tag == null || tag.Sequence != previousSequence + 1 || !Finite(tag.Time) || tag.Time < 0 || tag.Time < previousTime ||
                (tag.Kind != "frame" && tag.Kind != "operation")) throw new InvalidDataException("Recording entries are invalid or out of order.");
            if (tag.Kind == "frame") Validate(Parse<FrameRow>(json).Frame);
            else Validate(Parse<OperationRow>(json).Operation);
            return tag;
        }

        internal static string Footer(RecordingSummary summary) => SummaryPrefix + Json(summary, MaximumFooterBytes - SummaryPrefix.Length - 1) + "}";

        internal static string ReadFooter(FileStream stream)
        {
            int count = (int)Math.Min(stream.Length, MaximumFooterBytes);
            var bytes = new byte[count];
            stream.Position = stream.Length - count;
            int read = 0;
            while (read < count)
            {
                int n = stream.Read(bytes, read, count - read);
                if (n == 0) throw new EndOfStreamException();
                read += n;
            }
            // Locate the ASCII delimiters before decoding, since the first byte may be in a UTF-8 character.
            int end = count;
            while (end > 0 && (bytes[end - 1] == '\n' || bytes[end - 1] == '\r' || bytes[end - 1] == ' ' || bytes[end - 1] == '\t')) end--;
            int start = end;
            while (start > 0 && bytes[start - 1] != '\n') start--;
            if (start == 0 && stream.Length > count) throw new InvalidDataException("The recording summary is too large or missing.");
            return Utf8.GetString(bytes, start, end - start);
        }
    }
}
