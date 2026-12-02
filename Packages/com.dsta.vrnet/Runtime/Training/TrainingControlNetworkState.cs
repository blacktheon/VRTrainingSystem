using System;
using Unity.Netcode;

namespace DSTA.VRNet.Training
{
    /// <summary>Compact wire state. The validated shared catalog supplies stable IDs and kinds.</summary>
    public struct TrainingControlNetworkState : INetworkSerializable, IEquatable<TrainingControlNetworkState>
    {
        public int Index;
        public float Value;
        public bool Held;
        public ulong HolderClientId;
        public bool HolderIsInstructor;
        public uint InteractionId;

        public TrainingControlNetworkState(int index, TrainingControlState state)
        {
            Index = index;
            Value = state.Value;
            Held = state.Held;
            HolderClientId = state.HolderClientId;
            HolderIsInstructor = state.HolderIsInstructor;
            InteractionId = state.InteractionId;
        }

        public TrainingControlState ToState(TrainingControlDefinition definition) => new()
        {
            Id = definition.Id,
            Kind = definition.Kind,
            Value = Value,
            Held = Held,
            HolderClientId = HolderClientId,
            HolderIsInstructor = HolderIsInstructor,
            InteractionId = InteractionId
        };

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Index);
            serializer.SerializeValue(ref Value);
            serializer.SerializeValue(ref Held);
            serializer.SerializeValue(ref HolderClientId);
            serializer.SerializeValue(ref HolderIsInstructor);
            serializer.SerializeValue(ref InteractionId);
        }

        public bool Equals(TrainingControlNetworkState other) => Index == other.Index && Value.Equals(other.Value)
            && Held == other.Held && HolderClientId == other.HolderClientId
            && HolderIsInstructor == other.HolderIsInstructor && InteractionId == other.InteractionId;
    }
}
