using System;
using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace DSTA.VRNet.Training
{
    public enum LobbyPhase : byte { Inactive, Waiting, Running }

    public struct LobbyMember : INetworkSerializable, IEquatable<LobbyMember>
    {
        internal FixedString64Bytes DisplayName;
        public string Name => DisplayName.ToString();
        public ulong ClientId;
        public int Role;
        public bool Ready;
        public bool Equals(LobbyMember other) => ClientId == other.ClientId && Role == other.Role
            && Ready == other.Ready && DisplayName.Equals(other.DisplayName);
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref ClientId);
            serializer.SerializeValue(ref DisplayName);
            serializer.SerializeValue(ref Role);
            serializer.SerializeValue(ref Ready);
        }
    }

    /// <summary>Optional per-session lobby. Only the server opens a room, chooses an exercise and starts it.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(NetworkObject))]
    public sealed class TrainingLobby : NetworkBehaviour
    {
        NetworkList<LobbyMember> _members;
        NetworkList<FixedString64Bytes> _roles, _scenarios;
        readonly NetworkVariable<LobbyPhase> _phase = new();
        readonly NetworkVariable<int> _selected = new();
        readonly NetworkVariable<int> _minimum = new(1);
        NetworkManager _server;
        public LobbyPhase Phase => _phase.Value;
        public int MemberCount => _members.Count;
        public int RoleCount => _roles.Count;
        public int ScenarioCount => _scenarios.Count;
        public int SelectedIndex => _selected.Value;
        public string Scenario => ScenarioAt(SelectedIndex);
        public string RoleAt(int index) => index < 0 || index >= RoleCount ? "" : _roles[index].ToString();
        public string ScenarioAt(int index) => index < 0 || index >= ScenarioCount ? "" : _scenarios[index].ToString();
        public LobbyMember MemberAt(int index) => _members[index];
        public string LastRejection { get; private set; } = "";
        public event Action<LobbyPhase> PhaseChanged;

        void Awake()
        {
            _members = new NetworkList<LobbyMember>();
            _roles = new NetworkList<FixedString64Bytes>();
            _scenarios = new NetworkList<FixedString64Bytes>();
        }

        public override void OnNetworkSpawn()
        {
            LastRejection = "";
            if (IsServer)
            {
                _phase.Value = LobbyPhase.Inactive;
                _members.Clear(); _roles.Clear(); _scenarios.Clear();
                _server = NetworkManager;
                _server.OnClientConnectedCallback += Connected;
                _server.OnClientDisconnectCallback += Disconnected;
            }
            _phase.OnValueChanged += Changed;
            PhaseChanged?.Invoke(Phase);
        }

        void Changed(LobbyPhase previous, LobbyPhase next) => PhaseChanged?.Invoke(next);

        public override void OnNetworkDespawn()
        {
            _phase.OnValueChanged -= Changed;
            if (_server != null)
            {
                _server.OnClientConnectedCallback -= Connected;
                _server.OnClientDisconnectCallback -= Disconnected;
                _server = null;
            }
        }

        static bool Valid(string value) => !string.IsNullOrWhiteSpace(value) &&
            Encoding.UTF8.GetByteCount(value) <= 60 && !Array.Exists(value.ToCharArray(), char.IsControl);

        static bool Catalog(string[] items)
        {
            if (items == null || items.Length == 0 || items.Length > 64) return false;
            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var value in items)
                if (!Valid(value) || !unique.Add(value.Trim())) return false;
            return true;
        }

        public bool Open(string[] roles, string[] scenarios, int minimumReady = 1)
        {
            if (!IsSpawned || !IsServer || Phase != LobbyPhase.Inactive || !Catalog(roles) ||
                !Catalog(scenarios) || minimumReady < 1 || minimumReady > roles.Length) return false;
            foreach (string role in roles) _roles.Add(new FixedString64Bytes(role.Trim()));
            foreach (string scenario in scenarios) _scenarios.Add(new FixedString64Bytes(scenario.Trim()));
            _selected.Value = 0; _minimum.Value = minimumReady;
            _phase.Value = LobbyPhase.Waiting;
            foreach (ulong id in _server.ConnectedClientsIds) Connected(id);
            return true;
        }

        public bool SelectScenario(int index)
        {
            if (!IsSpawned || !IsServer || Phase != LobbyPhase.Waiting || index < 0 || index >= ScenarioCount) return false;
            _selected.Value = index;
            return true;
        }

        public bool CanStart
        {
            get
            {
                if (!IsSpawned || !IsServer || Phase != LobbyPhase.Waiting || MemberCount < _minimum.Value) return false;
                for (int i = 0; i < MemberCount; i++) if (!_members[i].Ready) return false;
                return true;
            }
        }

        public bool StartTraining()
        {
            if (!CanStart) return false;
            _phase.Value = LobbyPhase.Running;
            return true;
        }

        int Index(ulong id)
        {
            for (int i = 0; i < MemberCount; i++) if (_members[i].ClientId == id) return i;
            return -1;
        }

        public bool TryGet(ulong id, out LobbyMember member)
        {
            int index = Index(id);
            member = index < 0 ? default : _members[index];
            return index >= 0;
        }

        public bool IsReady(ulong id) => TryGet(id, out var member) && member.Ready;
        public bool CanParticipate(ulong id) => IsSpawned && (Phase == LobbyPhase.Inactive ||
            Phase == LobbyPhase.Running && IsReady(id));

        void Connected(ulong id)
        {
            if (Phase == LobbyPhase.Inactive || Index(id) >= 0) return;
            if (MemberCount >= RoleCount) { _server.DisconnectClient(id, "Lobby full"); return; }
            _members.Add(new LobbyMember { ClientId = id, Role = -1 });
        }

        void Disconnected(ulong id)
        {
            int index = Index(id);
            if (index >= 0) _members.RemoveAt(index);
        }

        /// <summary>True means queued. Read TryGet for the authoritative result.</summary>
        public bool Submit(string name, int role, bool ready)
        {
            LastRejection = "";
            name = name?.Trim();
            if (!IsSpawned || !IsClient || Phase == LobbyPhase.Inactive || !Valid(name) || role < 0 || role >= RoleCount)
            { LastRejection = "Choose a role and enter a short name."; return false; }
            SubmitServerRpc(new FixedString64Bytes(name), role, ready);
            return true;
        }

        [ServerRpc(RequireOwnership = false)]
        void SubmitServerRpc(FixedString64Bytes name, int role, bool ready, ServerRpcParams rpc = default)
        {
            ulong id = rpc.Receive.SenderClientId;
            int index = Index(id);
            if (!IsServer || index < 0 || Phase == LobbyPhase.Inactive || role < 0 || role >= RoleCount) return;
            if (Phase == LobbyPhase.Running && (_members[index].Ready || !ready)) return;
            string label = name.ToString().Trim();
            if (!Valid(label)) return;
            for (int i = 0; i < MemberCount; i++)
            {
                if (i == index) continue;
                if (_members[i].Role == role || string.Equals(_members[i].Name, label, StringComparison.OrdinalIgnoreCase))
                {
                    RejectedClientRpc(new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new[] { id } } });
                    return;
                }
            }
            _members[index] = new LobbyMember { ClientId = id, Role = role, DisplayName = new FixedString64Bytes(label), Ready = ready };
        }

        [ClientRpc]
        void RejectedClientRpc(ClientRpcParams rpc = default) => LastRejection = "Name or role already taken.";
    }
}
