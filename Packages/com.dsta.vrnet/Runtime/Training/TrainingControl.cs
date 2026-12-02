using System;

namespace DSTA.VRNet.Training
{
    public enum TrainingControlKind { MomentaryButton, Toggle, Dial }
    public enum TrainingControlCommand { Begin, Renew, SetValue, End, Activate }
    public enum TrainingOperationPhase { Begin, End, Activate }
    public enum TrainingOperationReason { Interaction, Disconnected, LeaseExpired, SessionStopped }

    [Serializable]
    public sealed class TrainingControlDefinition
    {
        public string Id;
        public string Label;
        public TrainingControlKind Kind;
        public float InitialValue;

        public TrainingControlDefinition() { }

        public TrainingControlDefinition(string id, string label, TrainingControlKind kind, float initialValue = 0)
        {
            Id = id;
            Label = label;
            Kind = kind;
            InitialValue = initialValue;
        }
    }

    [Serializable]
    public struct TrainingControlState
    {
        public string Id;
        public TrainingControlKind Kind;
        public float Value;
        public bool Held;
        public ulong HolderClientId;
        public bool HolderIsInstructor;
        public uint InteractionId;
    }

    public readonly struct TrainingOperation
    {
        public readonly ulong ClientId;
        public readonly bool IsInstructor;
        public readonly string ControlId;
        public readonly string Label;
        public readonly TrainingOperationPhase Phase;
        public readonly float Value;
        public readonly TrainingOperationReason Reason;
        public readonly double Time;
        public readonly uint InteractionId;

        public TrainingOperation(ulong clientId, bool isInstructor, string controlId, string label,
            TrainingOperationPhase phase, float value, TrainingOperationReason reason, double time, uint interactionId)
        {
            ClientId = clientId;
            IsInstructor = isInstructor;
            ControlId = controlId;
            Label = label;
            Phase = phase;
            Value = value;
            Reason = reason;
            Time = time;
            InteractionId = interactionId;
        }
    }
}
