using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace DSTA.VRNet.Training
{
    /// <summary>Opt-in server-owned control replication. Configure the same catalog on every peer before spawn.</summary>
    [RequireComponent(typeof(NetworkObject))]
    public sealed class TrainingControlNetwork : NetworkBehaviour
    {
        const double ValueInterval = 1.0 / 30;
        const double RenewalInterval = 0.4;
        const double RequestRate = 120;
        const double RequestBurst = 60;

        sealed class PendingInteraction
        {
            public uint Token;
            public double LastValueSent = double.NegativeInfinity;
            public double LastRenewalSent;
            public bool HasValue;
            public float Value;
        }

        sealed class RequestBudget
        {
            public double Tokens = RequestBurst;
            public double UpdatedAt;
        }

        [SerializeField] TrainingControlDefinition[] _definitions = Array.Empty<TrainingControlDefinition>();
        [SerializeField, Min(0.5f)] float _leaseSeconds = 2;
        readonly NetworkVariable<ulong> _catalogSignature = new(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        NetworkList<TrainingControlNetworkState> _states;
        readonly Dictionary<string, int> _indices = new(StringComparer.Ordinal);
        readonly Dictionary<int, PendingInteraction> _localHolds = new();
        readonly Dictionary<int, PendingInteraction> _instructorHolds = new();
        readonly Dictionary<ulong, RequestBudget> _requestBudgets = new();
        TrainingControlDefinition[] _catalog;
        TrainingControlAuthority _authority;
        NetworkManager _manager;
        TrainingLobby _lobby;
        ulong _localSignature;
        ulong _publishedRevision = ulong.MaxValue;
        uint _nextToken;

        public IReadOnlyList<TrainingControlDefinition> Definitions => _definitions;
        public event Action StateChanged;
        /// <summary>Server-only accepted transitions. CaptureState already includes this transition.</summary>
        public event Action<TrainingOperation> OperationAccepted;

        void Awake() => _states = new NetworkList<TrainingControlNetworkState>();

        /// <summary>Call before spawn on every peer, or serialize a matching catalog into the prefab/scene.</summary>
        public void Configure(TrainingControlDefinition[] definitions)
        {
            if (IsSpawned) throw new InvalidOperationException("Configure controls before spawning the NetworkObject.");
            _ = new TrainingControlAuthority(definitions);
            _definitions = CopyDefinitions(definitions);
            _catalog = null;
        }

        public override void OnNetworkSpawn()
        {
            _lobby = GetComponent<TrainingLobby>();
            _catalog = CopyDefinitions(_definitions);
            _ = new TrainingControlAuthority(_catalog, _leaseSeconds);
            _indices.Clear();
            for (var index = 0; index < _catalog.Length; index++) _indices.Add(_catalog[index].Id, index);
            _localSignature = ComputeSignature(_catalog);
            _localHolds.Clear();
            _instructorHolds.Clear();
            _nextToken = 0;
            _states.OnListChanged += OnListChanged;
            _catalogSignature.OnValueChanged += OnCatalogChanged;

            if (IsServer)
            {
                _authority = new TrainingControlAuthority(_catalog, _leaseSeconds);
                _authority.OperationAccepted += OnOperation;
                _manager = NetworkManager;
                _manager.OnClientConnectedCallback += OnClientConnected;
                _manager.OnClientDisconnectCallback += OnClientDisconnected;
                foreach (ulong clientId in _manager.ConnectedClientsIds) OnClientConnected(clientId);
                _catalogSignature.Value = _localSignature;
                _publishedRevision = ulong.MaxValue;
                SynchronizeState();
            }
            StateChanged?.Invoke();
        }

        public override void OnNetworkDespawn()
        {
            if (_manager != null)
            {
                _manager.OnClientConnectedCallback -= OnClientConnected;
                _manager.OnClientDisconnectCallback -= OnClientDisconnected;
                _manager = null;
            }
            if (_authority != null)
            {
                _authority.Stop(Time.realtimeSinceStartupAsDouble);
                _authority.OperationAccepted -= OnOperation;
                _authority = null;
            }
            _states.OnListChanged -= OnListChanged;
            _catalogSignature.OnValueChanged -= OnCatalogChanged;
            _localHolds.Clear();
            _instructorHolds.Clear();
            _requestBudgets.Clear();
            _catalog = null;
            StateChanged?.Invoke();
        }

        void Update()
        {
            if (!IsSpawned) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (_authority != null)
            {
                _authority.Tick(now);
                SynchronizeState();
            }
            if (CanUse(false)) FlushValues(_localHolds, false, now);
            if (CanUse(true)) FlushValues(_instructorHolds, true, now);
        }

        /// <summary>On a client, true means queued locally; authoritative state arrives through StateChanged.</summary>
        public bool Begin(string id) => BeginInteraction(id, false);
        public bool Renew(string id) => RenewInteraction(id, false);
        public bool SetValue(string id, float value) => SetInteractionValue(id, value, false);
        public bool End(string id) => EndInteraction(id, false);
        public bool Activate(string id) => ActivateControl(id, false);
        public bool InstructorBegin(string id) => BeginInteraction(id, true);
        public bool InstructorRenew(string id) => RenewInteraction(id, true);
        public bool InstructorSetValue(string id, float value) => SetInteractionValue(id, value, true);
        public bool InstructorEnd(string id) => EndInteraction(id, true);
        public bool InstructorActivate(string id) => ActivateControl(id, true);

        public bool TryGetState(string id, out TrainingControlState state)
        {
            state = default;
            if (_authority != null) return _authority.TryGetState(id, out state);
            var definitions = _catalog ?? _definitions;
            if (id == null || definitions == null) return false;
            for (var index = 0; index < definitions.Length; index++)
            {
                if (definitions[index] == null || !string.Equals(definitions[index].Id, id, StringComparison.Ordinal)) continue;
                if (!IsSpawned)
                {
                    state = InitialState(definitions[index]);
                    return true;
                }
                if (_catalogSignature.Value != _localSignature || _states.Count != definitions.Length) return false;
                var replicated = _states[index];
                if (replicated.Index != index) return false;
                state = replicated.ToState(definitions[index]);
                return true;
            }
            return false;
        }

        public TrainingControlState[] CaptureState()
        {
            if (_authority != null) return _authority.CaptureState();
            var definitions = _catalog ?? _definitions;
            if (definitions == null) return Array.Empty<TrainingControlState>();
            var states = new TrainingControlState[definitions.Length];
            for (var index = 0; index < definitions.Length; index++)
                if (!TryGetState(definitions[index]?.Id, out states[index])) return Array.Empty<TrainingControlState>();
            return states;
        }

        bool CanUse(bool instructor)
        {
            if (!IsSpawned || _catalog == null) return false;
            if (_lobby != null && (_lobby.Phase == LobbyPhase.Waiting ||
                !instructor && !_lobby.CanParticipate(NetworkManager.LocalClientId))) return false;
            if (instructor) return IsServer && _authority != null;
            return IsClient && NetworkManager != null && NetworkManager.IsConnectedClient
                && _catalogSignature.Value == _localSignature;
        }

        bool FindControl(string id, bool instructor, out int index)
        {
            index = -1;
            return CanUse(instructor) && id != null && _indices.TryGetValue(id, out index);
        }

        Dictionary<int, PendingInteraction> Holds(bool instructor) => instructor ? _instructorHolds : _localHolds;

        bool BeginInteraction(string id, bool instructor)
        {
            if (!FindControl(id, instructor, out int index) || _catalog[index].Kind == TrainingControlKind.Toggle) return false;
            var holds = Holds(instructor);
            if (holds.TryGetValue(index, out var existing))
                return Submit(index, TrainingControlCommand.Begin, 0, existing.Token, instructor);
            uint token = NextToken();
            if (token == 0) return false;
            if (!Submit(index, TrainingControlCommand.Begin, 0, token, instructor)) return false;
            holds.Add(index, new PendingInteraction { Token = token, LastRenewalSent = Time.realtimeSinceStartupAsDouble });
            return true;
        }

        bool RenewInteraction(string id, bool instructor)
        {
            if (!FindControl(id, instructor, out int index) || !Holds(instructor).TryGetValue(index, out var interaction)) return false;
            double now = Time.realtimeSinceStartupAsDouble;
            if (now - interaction.LastRenewalSent < RenewalInterval) return true;
            interaction.LastRenewalSent = now;
            return Submit(index, TrainingControlCommand.Renew, 0, interaction.Token, instructor);
        }

        bool SetInteractionValue(string id, float value, bool instructor)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0 || value > 1
                || !FindControl(id, instructor, out int index) || _catalog[index].Kind != TrainingControlKind.Dial
                || !Holds(instructor).TryGetValue(index, out var interaction)) return false;
            interaction.Value = value;
            interaction.HasValue = true;
            return FlushValue(index, interaction, instructor, Time.realtimeSinceStartupAsDouble, false);
        }

        bool EndInteraction(string id, bool instructor)
        {
            if (!FindControl(id, instructor, out int index) || !Holds(instructor).TryGetValue(index, out var interaction)) return false;
            // The last drag value must precede End on the reliable ordered RPC stream.
            FlushValue(index, interaction, instructor, Time.realtimeSinceStartupAsDouble, true);
            Holds(instructor).Remove(index);
            return Submit(index, TrainingControlCommand.End, 0, interaction.Token, instructor);
        }

        bool ActivateControl(string id, bool instructor)
        {
            if (!FindControl(id, instructor, out int index) || _catalog[index].Kind != TrainingControlKind.Toggle) return false;
            uint token = NextToken();
            return token != 0 && Submit(index, TrainingControlCommand.Activate, 0, token, instructor);
        }

        uint NextToken() => _nextToken == uint.MaxValue ? 0 : ++_nextToken;

        void FlushValues(Dictionary<int, PendingInteraction> holds, bool instructor, double now)
        {
            foreach (var pair in holds) FlushValue(pair.Key, pair.Value, instructor, now, false);
        }

        bool FlushValue(int index, PendingInteraction interaction, bool instructor, double now, bool force)
        {
            if (!interaction.HasValue || !force && now - interaction.LastValueSent < ValueInterval) return true;
            interaction.HasValue = false;
            interaction.LastValueSent = now;
            return Submit(index, TrainingControlCommand.SetValue, interaction.Value, interaction.Token, instructor);
        }

        bool Submit(int index, TrainingControlCommand command, float value, uint token, bool instructor)
        {
            if (!CanUse(instructor)) return false;
            if (instructor)
            {
                bool accepted = _authority.TryApplyInstructor(_catalog[index].Id, command, value, token, Time.realtimeSinceStartupAsDouble);
                SynchronizeState();
                return accepted;
            }
            if (IsServer)
            {
                bool accepted = _authority.TryApply(NetworkManager.LocalClientId, _catalog[index].Id, command, value,
                    token, Time.realtimeSinceStartupAsDouble);
                SynchronizeState();
                return accepted;
            }
            SubmitServerRpc(index, command, value, token, _localSignature);
            return true;
        }

        [ServerRpc(RequireOwnership = false)]
        void SubmitServerRpc(int index, TrainingControlCommand command, float value, uint interactionId,
            ulong catalogSignature, ServerRpcParams rpcParams = default)
        {
            // Identity is transport-authenticated; the payload contains no actor or instructor flag.
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (_lobby != null && !_lobby.CanParticipate(clientId)) return;
            if (!IsServer || _authority == null || catalogSignature != _localSignature
                || index < 0 || index >= _catalog.Length || interactionId == 0
                || command < TrainingControlCommand.Begin || command > TrainingControlCommand.Activate) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (!ConsumeBudget(clientId, now))
            {
                // A valid holder may always release even after exhausting its update budget.
                if (command != TrainingControlCommand.End
                    || !_authority.TryGetState(_catalog[index].Id, out var held) || !held.Held
                    || held.HolderIsInstructor || held.HolderClientId != clientId || held.InteractionId != interactionId) return;
            }
            _authority.TryApply(clientId, _catalog[index].Id, command, value, interactionId, now);
            SynchronizeState();
        }

        bool ConsumeBudget(ulong clientId, double now)
        {
            if (!_requestBudgets.TryGetValue(clientId, out var budget)) return false;
            budget.Tokens = Math.Min(RequestBurst, budget.Tokens + Math.Max(0, now - budget.UpdatedAt) * RequestRate);
            budget.UpdatedAt = now;
            if (budget.Tokens < 1) return false;
            budget.Tokens--;
            return true;
        }

        void OnClientConnected(ulong clientId)
        {
            _authority.Connect(clientId);
            if (!_requestBudgets.ContainsKey(clientId))
                _requestBudgets.Add(clientId, new RequestBudget { UpdatedAt = Time.realtimeSinceStartupAsDouble });
        }

        void OnClientDisconnected(ulong clientId)
        {
            _requestBudgets.Remove(clientId);
            _authority.Disconnect(clientId, Time.realtimeSinceStartupAsDouble);
            SynchronizeState();
        }

        void OnOperation(TrainingOperation operation)
        {
            SynchronizeState();
            OperationAccepted?.Invoke(operation);
        }

        void SynchronizeState()
        {
            if (_authority == null || !IsSpawned || !IsServer || _publishedRevision == _authority.Revision) return;
            var snapshot = _authority.CaptureState();
            _publishedRevision = _authority.Revision;
            while (_states.Count > snapshot.Length) _states.RemoveAt(_states.Count - 1);
            for (var index = 0; index < snapshot.Length; index++)
            {
                var state = new TrainingControlNetworkState(index, snapshot[index]);
                if (index >= _states.Count) _states.Add(state);
                else if (!_states[index].Equals(state)) _states[index] = state;
            }
        }

        void OnListChanged(NetworkListEvent<TrainingControlNetworkState> change) => StateChanged?.Invoke();
        void OnCatalogChanged(ulong previous, ulong current) => StateChanged?.Invoke();

        static TrainingControlState InitialState(TrainingControlDefinition definition) => new()
        {
            Id = definition.Id,
            Kind = definition.Kind,
            Value = definition.InitialValue
        };

        static TrainingControlDefinition[] CopyDefinitions(TrainingControlDefinition[] definitions)
        {
            if (definitions == null) throw new ArgumentNullException(nameof(definitions));
            var copy = new TrainingControlDefinition[definitions.Length];
            for (var index = 0; index < copy.Length; index++)
            {
                var definition = definitions[index];
                if (definition == null) throw new ArgumentException("Control definitions must not be null.", nameof(definitions));
                copy[index] = new TrainingControlDefinition(definition.Id, definition.Label, definition.Kind, definition.InitialValue);
            }
            return copy;
        }

        static ulong ComputeSignature(TrainingControlDefinition[] definitions)
        {
            // Deterministic across runtimes; string.GetHashCode is intentionally unsuitable for a wire contract.
            unchecked
            {
                ulong hash = 14695981039346656037;
                foreach (var definition in definitions)
                {
                    foreach (char character in definition.Id) hash = (hash ^ character) * 1099511628211;
                    hash = (hash ^ 0) * 1099511628211;
                    hash = (hash ^ (ulong)definition.Kind) * 1099511628211;
                    hash = (hash ^ (uint)BitConverter.SingleToInt32Bits(definition.InitialValue)) * 1099511628211;
                }
                return (hash ^ (uint)definitions.Length) * 1099511628211;
            }
        }
    }
}
