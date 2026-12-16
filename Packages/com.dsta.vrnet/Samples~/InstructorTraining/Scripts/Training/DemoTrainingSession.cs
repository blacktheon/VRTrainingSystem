// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DSTA.VRNet.Avatar;
using DSTA.VRNet.Core;
using DSTA.VRNet.Archive;
using DSTA.VRNet.Recording;
using DSTA.VRNet.Training;
using Unity.Netcode;
using UnityEngine;

/// <summary>Sample-only adapter. The package never references this exercise, its lights or UI.</summary>
[RequireComponent(typeof(VRNetRecorder), typeof(DemoReplay))]
public sealed class DemoTrainingSession : MonoBehaviour, IRecordingSource
{
    public const string ProjectId = "vrnet-instructor-demo", ContentVersion = "1";
    public VRNetSession Session;
    public bool Instructor;
    public string[] Roles = { "Operator", "Assistant", "Observer", "Coordinator" };
    public string[] Scenarios = { "Free practice", "Guided exercise" };
    [Min(1)] public int MinimumReady = 1;
    [Min(0), Tooltip("Stop after this many seconds of training. Zero disables the time limit.")]
    public int MaximumSessionSeconds = 3600;
    [Min(0), Tooltip("Local recording budget in GB. Zero disables automatic deletion. Pending uploads are protected.")]
    public float StorageLimitGB;
    double _nextTrim;
    public TrainingLobby Lobby { get; private set; }
    public bool Waiting => Running && Lobby != null && Lobby.Phase == LobbyPhase.Waiting;
    public string RecordingId { get; private set; }
    readonly Dictionary<string, (string name, string role)> _identities = new();
    public DemoSpectatorCamera Spectator;
    public VRNetArchive Archive { get; private set; }
    public VRNetRecorder Recorder { get; private set; }
    public DemoReplay Replay { get; private set; }
    public TrainingControlNetwork Controls { get; private set; }
    public IReadOnlyList<RecordedOperation> Operations => _operations;
    public int OperationRevision { get; private set; }
    public string Error { get; private set; } = "";
    public string Title { get; private set; } = "Training exercise";
    public bool NetworkBusy => _network != null && (_network.IsListening || _network.ShutdownInProgress);
    public bool Running => Session != null && Session.IsServerRunning;
    public string LatestOperation => _operations.Count == 0 ? "Waiting for an operation" : FormatOperation(_operations[_operations.Count - 1]);
    readonly List<RecordedOperation> _operations = new();
    readonly Dictionary<string, bool> _players = new();
    readonly Dictionary<string, DemoControlPointer> _localHolds = new();
    NetworkManager _network;
    DemoSessionState _lighting;
    TrainingControlNetwork _recordedState;
    double _nextRoster;

    [Serializable] public sealed class RoomState
    {
        public TrainingControlState[] Controls = Array.Empty<TrainingControlState>();
        public bool Night;
    }

    void Awake()
    {
        Recorder = GetComponent<VRNetRecorder>();
        Replay = GetComponent<DemoReplay>();
        Replay.Training = this;
    }
    void Start()
    {
        if (Session == null) Session = VRNetSession.Instance;
        if (Instructor) Archive = GetComponent<VRNetArchive>() ?? gameObject.AddComponent<VRNetArchive>();
        else gameObject.AddComponent<DemoLobbyPanel>().Training = this;
        _network = Session != null ? Session.GetComponent<NetworkManager>() : null;
        if (_network != null) _network.OnPreShutdown += BeforeShutdown;
    }
    void Update()
    {
        TrainingControlNetwork next = null;
        DemoSessionState lighting = null;
        if (_network != null && _network.IsListening && _network.SpawnManager != null)
            foreach (var obj in _network.SpawnManager.SpawnedObjectsList)
                if (obj != null && obj.TryGetComponent<TrainingControlNetwork>(out var controls))
                { next = controls; lighting = obj.GetComponent<DemoSessionState>(); break; }
        if (Controls != next)
        {
            if (Controls != null) Controls.OperationAccepted -= OperationAccepted;
            Controls = next;
            Lobby = next != null ? next.GetComponent<TrainingLobby>() : null;
            _lighting = lighting;
            if (Instructor && Controls != null) Controls.OperationAccepted += OperationAccepted;
        }
        if (!Instructor) return;
        if (Recorder.IsRecording && MaximumSessionSeconds > 0 && Recorder.Elapsed >= MaximumSessionSeconds)
        {
            RecordInstructor("Session time limit reached");
            StopSession();
            return;
        }
        if (StorageLimitGB > 0 && RecordingId != null && !NetworkBusy && !Replay.Active &&
            !Recorder.IsRecording && !Recorder.Store.IsSaving && Time.unscaledTimeAsDouble >= _nextTrim)
        {
            _nextTrim = Time.unscaledTimeAsDouble + 30;
            Recorder.Store.TrimToBudget((long)(StorageLimitGB * 1_000_000_000d),
                info => Archive != null && (!Archive.Configured || Archive.Acknowledged(info)));
        }
        // Also isolate replay when a project starts networking through VRNetSession directly.
        if (Replay.Active && NetworkBusy) { Replay.Close(); return; }
        if (Running && !Waiting && Controls != null && _recordedState != Controls && !Recorder.Store.IsSaving)
        {
            _recordedState = Controls;
            _operations.Clear(); OperationRevision++; _players.Clear(); _identities.Clear();
            var header = new RecordingHeader
            {
                SessionId = Guid.NewGuid().ToString("N"), Title = Title, Scenario = Lobby?.Scenario ?? "",
                StartedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                ProjectId = ProjectId, ContentVersion = ContentVersion, SampleRate = 10
            };
            if (Recorder.Begin(header, this))
            {
                RecordingId = header.SessionId;
                RecordInstructor("Start training", header.Scenario);
            }
            else Error = Recorder.Error;
        }
        if (!Running && Recorder.IsRecording) Recorder.Finish("Network stopped");
        if (Recorder.IsRecording && Time.unscaledTimeAsDouble >= _nextRoster)
        { _nextRoster = Time.unscaledTimeAsDouble + .2; RecordRosterChanges(); }
    }

    public bool CreateLobby(string title, string team)
    {
        if (!CreateSession(title, team)) return false;
        foreach (var obj in Session.GetComponent<NetworkManager>().SpawnManager.SpawnedObjectsList)
            if (obj.TryGetComponent<TrainingLobby>(out var lobby) && lobby.Open(Roles, Scenarios, MinimumReady))
            { Lobby = lobby; return true; }
        Session.StopSession();
        Error = "Check the lobby prefab, role names, minimum attendance and exercise list.";
        return false;
    }

    public bool CreateSession(string title, string team)
    {
        Error = "";
        if (!Instructor || Session == null || NetworkBusy || Replay.Active || Recorder.Store.IsSaving)
        { Error = "Finish training, saving or replay before creating a session."; return false; }
        Title = string.IsNullOrWhiteSpace(title) ? "Training exercise" : title.Trim().Substring(0, Math.Min(80, title.Trim().Length));
        if (!string.IsNullOrWhiteSpace(team)) Session.Config.teamId = team.Trim();
        RecordingId = null; Lobby = null; _recordedState = null;
        Session.StartServer();
        if (!Session.IsServerRunning) Error = "Server could not start. Check the port and connection status.";
        return Session.IsServerRunning;
    }
    public void StopSession()
    {
        if (!Instructor || Session == null) return;
        if (Recorder.IsRecording) RecordInstructor("Stop session", Title);
        Recorder.Finish("Instructor stopped session");
        Session.StopSession();
        Spectator?.ShowOverview();
    }
    void BeforeShutdown() => Recorder.Finish("Network shutdown");
    public void ToggleDayNight()
    {
        if (Instructor && Running && !Waiting && _lighting != null && _lighting.ToggleDayNight())
            RecordInstructor("Lighting", _lighting.IsNight ? "Night" : "Day");
    }
    public void RecordInstructor(string label, string detail = "")
    {
        if (Running && Recorder.IsRecording && !Replay.Active)
            Observe(new RecordedOperation { ActorId = "instructor", ActorName = "Instructor", TargetId = "session", Label = label, Phase = "Changed", Detail = detail });
    }

    public bool TryClaimControl(string id, DemoControlPointer pointer)
    {
        if (string.IsNullOrEmpty(id) || pointer == null) return false;
        if (_localHolds.TryGetValue(id, out var owner) && owner != null && owner != pointer) return false;
        _localHolds[id] = pointer;
        return true;
    }
    public void ReleaseControl(string id, DemoControlPointer pointer)
    {
        if (id != null && _localHolds.TryGetValue(id, out var owner) && owner == pointer) _localHolds.Remove(id);
    }

    void OperationAccepted(TrainingOperation value)
    {
        if (!Running || Waiting) return;
        string id = "instructor", name = "Instructor";
        if (!value.IsInstructor)
        {
            var player = Session.Registry.AllPlayers.FirstOrDefault(x => x.ClientId == value.ClientId);
            id = player?.PlayerGuid ?? value.ClientId.ToString(CultureInfo.InvariantCulture);
            name = player == null ? "Trainee" : Identity(player).name;
        }
        string phase = value.Phase == TrainingOperationPhase.Begin ? "Started" : value.Phase == TrainingOperationPhase.End ? "Released" : "Changed";
        string detail = value.Reason == TrainingOperationReason.Interaction ? value.Value.ToString("0.00", CultureInfo.InvariantCulture) : value.Reason.ToString();
        Observe(new RecordedOperation { ActorId = id, ActorName = name, TargetId = value.ControlId, Label = value.Label, Phase = phase, Detail = detail });
    }
    void Observe(RecordedOperation operation)
    {
        operation.Time = Recorder.Elapsed;
        _operations.Add(operation);
        if (_operations.Count > 100) _operations.RemoveAt(0);
        OperationRevision++;
        if (Recorder.IsRecording) Recorder.RecordOperation(operation);
    }
    (string name, string role) Identity(VRNetPlayerRegistry.PlayerRecord player)
    {
        if (player.Connected && Lobby != null && Lobby.TryGet(player.ClientId, out var member) && member.Ready)
            _identities[player.PlayerGuid] = (member.Name, Lobby.RoleAt(member.Role));
        return _identities.TryGetValue(player.PlayerGuid, out var known) ? known : (player.PlayerName, "");
    }

    void RecordRosterChanges()
    {
        foreach (var player in Session.Registry.AllPlayers)
        {
            if (_players.TryGetValue(player.PlayerGuid, out bool connected) && connected == player.Connected) continue;
            _players[player.PlayerGuid] = player.Connected;
            Observe(new RecordedOperation { ActorId = player.PlayerGuid, ActorName = Identity(player).name,
                TargetId = "roster", Label = "Connection", Phase = player.Connected ? "Joined" : "Disconnected" });
        }
    }

    public RecordingFrame CaptureFrame()
    {
        var actors = new List<RecordedActor>();
        if (Session != null)
            foreach (var player in Session.Registry.AllPlayers)
            {
                VRNetAvatar avatar = null;
                if (player.Connected && _network != null && _network.SpawnManager != null)
                    foreach (var obj in _network.SpawnManager.SpawnedObjectsList)
                        if (obj != null && obj.OwnerClientId == player.ClientId && obj.TryGetComponent<VRNetAvatar>(out var found)) { avatar = found; break; }
                actors.Add(new RecordedActor { Id = player.PlayerGuid, Name = Identity(player).name, Role = Identity(player).role, Connected = player.Connected,
                    Root = Pose(avatar != null ? avatar.transform : null), Head = Pose(avatar != null ? avatar.Head : null),
                    LeftHand = Pose(avatar != null ? avatar.LeftHand : null), RightHand = Pose(avatar != null ? avatar.RightHand : null) });
            }
        return new RecordingFrame { Actors = actors.ToArray(), States = new[] { new RecordedState { Id = "demo.room",
            Json = JsonUtility.ToJson(new RoomState { Controls = Controls != null ? Controls.CaptureState() : Array.Empty<TrainingControlState>(), Night = _lighting != null && _lighting.IsNight }) } } };
    }
    static RecordedPose Pose(Transform value) => value == null ? new RecordedPose() :
        new RecordedPose { Available = true, Position = value.position, Rotation = value.rotation };
    public static string FormatOperation(RecordedOperation op) => $"{DemoReplay.FormatTime(op.Time)}  {op.ActorName} · {op.Label} · {op.Phase}";
    void OnDestroy()
    {
        if (Controls != null) Controls.OperationAccepted -= OperationAccepted;
        if (_network != null) _network.OnPreShutdown -= BeforeShutdown;
    }
}
}
