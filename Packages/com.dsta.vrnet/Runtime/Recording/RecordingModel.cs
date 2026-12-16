using System;
using UnityEngine;

namespace DSTA.VRNet.Recording
{
    [Serializable]
    public sealed class RecordingHeader
    {
        public int SchemaVersion = 1;
        public string SessionId = "";
        public string Title = "";
        public string Scenario = "";
        public string StartedUtc = "";
        public string ProjectId = "";
        public string ContentVersion = "";
        public float SampleRate = 10f;
    }

    [Serializable]
    public sealed class RecordedPose
    {
        public bool Available;
        public Vector3 Position;
        public Quaternion Rotation = Quaternion.identity;
    }

    [Serializable]
    public sealed class RecordedActor
    {
        public string Id = "";
        public string Name = "";
        public string Role = "";
        public bool Connected;
        public RecordedPose Root = new RecordedPose();
        public RecordedPose Head = new RecordedPose();
        public RecordedPose LeftHand = new RecordedPose();
        public RecordedPose RightHand = new RecordedPose();
    }

    [Serializable]
    public sealed class RecordedState
    {
        public string Id = "";
        public string Json = "";
    }

    [Serializable]
    public sealed class RecordingFrame
    {
        public RecordedActor[] Actors = Array.Empty<RecordedActor>();
        public RecordedState[] States = Array.Empty<RecordedState>();
    }

    [Serializable]
    public sealed class RecordedOperation
    {
        public string ActorId = "";
        public string ActorName = "";
        public string TargetId = "";
        public string Label = "";
        public string Phase = "";
        public string Detail = "";
        public bool Important = true;
        public double Time;
    }

    public enum RecordingStatus { Recording, Saving, Complete, Interrupted, Invalid }

    public sealed class RecordingInfo
    {
        public string Id { get; internal set; }
        public RecordingHeader Header { get; internal set; }
        public double Duration { get; internal set; }
        public long Size { get; internal set; }
        public RecordingStatus Status { get; internal set; }
        public bool IsProtected { get; internal set; }
        public string Error { get; internal set; }
    }

    public sealed class RecordingSample
    {
        public RecordingFrame Before { get; internal set; }
        public RecordingFrame After { get; internal set; }
        public double BeforeTime { get; internal set; }
        public double AfterTime { get; internal set; }
    }

    /// <summary>Capture an absolute snapshot on Unity's main thread. IDs must be stable within a session.</summary>
    public interface IRecordingSource
    {
        RecordingFrame CaptureFrame();
    }
}
