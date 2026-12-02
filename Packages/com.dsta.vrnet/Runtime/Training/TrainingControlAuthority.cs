using System;
using System.Collections.Generic;

namespace DSTA.VRNet.Training
{
    /// <summary>Pure server-side rules. Callers supply authenticated client IDs and a monotonic clock.</summary>
    public sealed class TrainingControlAuthority
    {
        public const ulong InstructorClientId = ulong.MaxValue;
        const int MaximumControls = 128;
        const double MinimumStartInterval = 0.05;

        sealed class Control
        {
            public string Label;
            public TrainingControlState State;
            public double LeaseUntil;
        }

        sealed class InteractionHistory
        {
            public uint LastToken;
            public double NextStartAt;
        }

        sealed class Actor
        {
            public readonly Dictionary<string, InteractionHistory> Interactions = new(StringComparer.Ordinal);

            public InteractionHistory History(string id)
            {
                if (!Interactions.TryGetValue(id, out var history))
                    Interactions.Add(id, history = new InteractionHistory());
                return history;
            }
        }

        readonly List<Control> _controls = new();
        readonly Dictionary<string, Control> _byId = new(StringComparer.Ordinal);
        readonly Dictionary<ulong, Actor> _actors = new();
        readonly Actor _instructor = new();
        readonly double _leaseSeconds;
        double _lastTime;
        bool _stopped;

        internal ulong Revision { get; private set; }
        public event Action<TrainingOperation> OperationAccepted;

        public TrainingControlAuthority(IEnumerable<TrainingControlDefinition> definitions, double leaseSeconds = 2)
        {
            if (definitions == null) throw new ArgumentNullException(nameof(definitions));
            if (!Finite(leaseSeconds) || leaseSeconds <= 0)
                throw new ArgumentOutOfRangeException(nameof(leaseSeconds));
            _leaseSeconds = leaseSeconds;

            foreach (var definition in definitions)
            {
                if (_controls.Count >= MaximumControls)
                    throw new ArgumentException("A catalog may contain at most 128 controls.", nameof(definitions));
                if (definition == null || string.IsNullOrWhiteSpace(definition.Id) || definition.Id.Length > 128)
                    throw new ArgumentException("Controls need a nonempty ID of at most 128 characters.", nameof(definitions));
                if (_byId.ContainsKey(definition.Id))
                    throw new ArgumentException("Control IDs must be unique.", nameof(definitions));
                if (definition.Label != null && definition.Label.Length > 128)
                    throw new ArgumentException("Control labels may contain at most 128 characters.", nameof(definitions));
                if (definition.Kind < TrainingControlKind.MomentaryButton || definition.Kind > TrainingControlKind.Dial)
                    throw new ArgumentException("Unknown control kind.", nameof(definitions));
                if (!Normalized(definition.InitialValue)
                    || definition.Kind == TrainingControlKind.MomentaryButton && definition.InitialValue != 0
                    || definition.Kind == TrainingControlKind.Toggle && definition.InitialValue != 0 && definition.InitialValue != 1)
                    throw new ArgumentException("Invalid initial control value.", nameof(definitions));

                var control = new Control
                {
                    Label = string.IsNullOrWhiteSpace(definition.Label) ? definition.Id : definition.Label,
                    State = new TrainingControlState
                    {
                        Id = definition.Id,
                        Kind = definition.Kind,
                        Value = definition.InitialValue
                    }
                };
                _controls.Add(control);
                _byId.Add(definition.Id, control);
            }
        }

        /// <summary>Only authenticated transport connections belong in this set.</summary>
        public void Connect(ulong clientId)
        {
            if (!_stopped && clientId != InstructorClientId && !_actors.ContainsKey(clientId))
                _actors.Add(clientId, new Actor());
        }

        public void Disconnect(ulong clientId, double now)
        {
            if (!Advance(now) || !_actors.Remove(clientId)) return;
            foreach (var control in _controls)
                if (control.State.Held && !control.State.HolderIsInstructor && control.State.HolderClientId == clientId)
                    Release(control, TrainingOperationReason.Disconnected, now);
        }

        public void Tick(double now) => Advance(now);

        /// <summary>Ends this authority instance. A new live session uses a new instance.</summary>
        public void Stop(double now)
        {
            if (!Advance(now)) return;
            _stopped = true;
            _actors.Clear();
            foreach (var control in _controls)
                if (control.State.Held) Release(control, TrainingOperationReason.SessionStopped, now);
        }

        public bool TryApply(ulong clientId, string id, TrainingControlCommand command, float value,
            uint interactionId, double now)
        {
            if (!Advance(now) || _stopped || clientId == InstructorClientId || !_actors.TryGetValue(clientId, out var actor))
                return false;
            return Apply(actor, clientId, false, id, command, value, interactionId, now);
        }

        public bool TryApplyInstructor(string id, TrainingControlCommand command, float value,
            uint interactionId, double now)
        {
            if (!Advance(now) || _stopped) return false;
            return Apply(_instructor, InstructorClientId, true, id, command, value, interactionId, now);
        }

        public bool TryGetState(string id, out TrainingControlState state)
        {
            state = default;
            if (id == null || !_byId.TryGetValue(id, out var control)) return false;
            state = control.State;
            return true;
        }

        public TrainingControlState[] CaptureState()
        {
            var states = new TrainingControlState[_controls.Count];
            for (var index = 0; index < states.Length; index++) states[index] = _controls[index].State;
            return states;
        }

        bool Apply(Actor actor, ulong clientId, bool instructor, string id, TrainingControlCommand command,
            float value, uint token, double now)
        {
            if (id == null || token == 0 || !_byId.TryGetValue(id, out var control)) return false;
            var state = control.State;
            bool owns = state.Held && state.HolderClientId == clientId
                && state.HolderIsInstructor == instructor && state.InteractionId == token;

            switch (command)
            {
                case TrainingControlCommand.Begin:
                    if (state.Kind == TrainingControlKind.Toggle) return false;
                    if (owns)
                    {
                        control.LeaseUntil = now + _leaseSeconds;
                        return true;
                    }
                    if (state.Held || !AcceptNewToken(actor, id, token, now)) return false;
                    state.Held = true;
                    state.HolderClientId = clientId;
                    state.HolderIsInstructor = instructor;
                    state.InteractionId = token;
                    if (state.Kind == TrainingControlKind.MomentaryButton) state.Value = 1;
                    control.State = state;
                    control.LeaseUntil = now + _leaseSeconds;
                    Revision++;
                    Emit(control, clientId, instructor, token, TrainingOperationPhase.Begin, TrainingOperationReason.Interaction, now);
                    return true;

                case TrainingControlCommand.Renew:
                    if (!owns) return false;
                    control.LeaseUntil = now + _leaseSeconds;
                    return true;

                case TrainingControlCommand.SetValue:
                    if (!owns || state.Kind != TrainingControlKind.Dial || !Normalized(value)) return false;
                    control.LeaseUntil = now + _leaseSeconds;
                    if (state.Value != value)
                    {
                        state.Value = value;
                        control.State = state;
                        Revision++;
                    }
                    return true;

                case TrainingControlCommand.End:
                    if (!owns) return false;
                    Release(control, TrainingOperationReason.Interaction, now);
                    return true;

                case TrainingControlCommand.Activate:
                    if (state.Kind != TrainingControlKind.Toggle || !AcceptNewToken(actor, id, token, now)) return false;
                    state.Value = state.Value == 0 ? 1 : 0;
                    control.State = state;
                    Revision++;
                    Emit(control, clientId, instructor, token, TrainingOperationPhase.Activate, TrainingOperationReason.Interaction, now);
                    return true;

                default:
                    return false;
            }
        }

        static bool AcceptNewToken(Actor actor, string id, uint token, double now)
        {
            var history = actor.History(id);
            if (token <= history.LastToken || now < history.NextStartAt) return false;
            history.LastToken = token;
            history.NextStartAt = now + MinimumStartInterval;
            return true;
        }

        bool Advance(double now)
        {
            if (!Finite(now) || now < _lastTime) return false;
            _lastTime = now;
            foreach (var control in _controls)
                if (control.State.Held && now >= control.LeaseUntil)
                    Release(control, TrainingOperationReason.LeaseExpired, now);
            return true;
        }

        void Release(Control control, TrainingOperationReason reason, double now)
        {
            var state = control.State;
            ulong clientId = state.HolderClientId;
            bool instructor = state.HolderIsInstructor;
            uint token = state.InteractionId;
            state.Held = false;
            state.HolderClientId = 0;
            state.HolderIsInstructor = false;
            state.InteractionId = 0;
            if (state.Kind == TrainingControlKind.MomentaryButton) state.Value = 0;
            control.State = state;
            control.LeaseUntil = 0;
            Revision++;
            Emit(control, clientId, instructor, token, TrainingOperationPhase.End, reason, now);
        }

        void Emit(Control control, ulong clientId, bool instructor, uint token, TrainingOperationPhase phase,
            TrainingOperationReason reason, double now)
        {
            OperationAccepted?.Invoke(new TrainingOperation(clientId, instructor, control.State.Id, control.Label,
                phase, control.State.Value, reason, now, token));
        }

        static bool Normalized(float value) => !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0 && value <= 1;
        static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
