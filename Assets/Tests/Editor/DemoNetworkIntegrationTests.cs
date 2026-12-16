using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using DSTA.VRNet.Avatar;
using DSTA.VRNet.Core;
using DSTA.VRNet.Training;
using DSTA.VRNet.Recording;
using System.IO;
using NUnit.Framework;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public partial class DemoNetworkIntegrationTests
{
    const string SnapshotKey = "VRNet.Demo.Loopback.EditorSnapshot";
    const string XrAsset = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";
    const string GuidA = "d357c36d-efc6-4d02-b5f8-a7dbb0f99819";
    const string GuidB = "f71d4bf5-c492-4864-853d-b58d18025439";
    List<NetworkManager> _managers = new();
    Type _stateType;
    RecordingStore _recordingStore;

    [Serializable] class EditorSnapshot
    {
        public SceneSnapshot[] scenes;
        public List<XrSnapshot> xr = new();
    }
    [Serializable] class SceneSnapshot { public string path; public bool loaded; public bool active; }
    [Serializable] class XrSnapshot { public long localId; public bool enabled; }

    [UnityTest]
    public IEnumerator Loopback_ReplicatesPoseAndNightAcrossLateJoinRejoinAndRestart()
    {
        PrepareEditor();
        yield return new EnterPlayMode();
        // Create captured scenario locals after the domain reload. Unity's EditMode
        // runner cannot restore compiler-generated closure objects across this yield.
        yield return RunLoopbackScenario();
    }

    [UnityTest]
    public IEnumerator FailedDirectStart_NotifiesAndRetriesUntilStopped()
    {
        PrepareEditor();
        yield return new EnterPlayMode();
        yield return RunFailedStartScenario();
    }

    [UnityTest]
    public IEnumerator TrainingControls_RecordTwoClientsAndReplayWithoutNetwork()
    {
        PrepareEditor();
        yield return new EnterPlayMode();
        yield return RunTrainingScenario();
    }

    [UnityTest]
    public IEnumerator ReplayFailuresReleaseFilesAndMissingStateClearsPresentation()
    {
        PrepareEditor();
        yield return new EnterPlayMode();
        yield return RunReplayFailureScenario();
    }

    IEnumerator RunReplayFailureScenario()
    {
        var sampleType=Type.GetType("DemoTrainingSession, Assembly-CSharp");
        var sampleObject=new GameObject("Replay failure integration");
        var sample=sampleObject.AddComponent(sampleType);sampleType.GetField("Instructor").SetValue(sample,true);
        var recorder=sampleObject.GetComponent<VRNetRecorder>();
        recorder.Store=_recordingStore=new RecordingStore(Path.GetFullPath("Library/InstructorIntegration/"+Guid.NewGuid().ToString("N")));
        var replay=(Component)sampleType.GetProperty("Replay").GetValue(sample);var type=replay.GetType();
        bool Active()=>(bool)type.GetProperty("Active").GetValue(replay);
        bool Open(RecordingInfo info)=>(bool)type.GetMethod("Open").Invoke(replay,new object[]{info});
        RecordingInfo Record(string state,bool missingEnd=false)
        {
            var header=new RecordingHeader{SessionId=Guid.NewGuid().ToString("N"),ProjectId="vrnet-instructor-demo",ContentVersion="1"};
            Assert.That(recorder.Store.Begin(header),Is.True);
            Assert.That(recorder.Store.AppendFrame(0,new RecordingFrame{States=new[]{new RecordedState{Id="demo.room",Json=state}}}),Is.True);
            if(missingEnd)Assert.That(recorder.Store.AppendFrame(1,new RecordingFrame()),Is.True);
            Assert.That(recorder.Store.Finish(1,"Test stopped"),Is.True);Assert.That(recorder.Store.WaitForIdle(5000),Is.True);
            return recorder.Store.List().Single(x=>x.Id==header.SessionId);
        }
        var broken=Record("{}");var brokenPath=recorder.Store.PathFor(broken.Id);File.WriteAllText(brokenPath,"broken document");
        Assert.That(Open(broken),Is.True);
        yield return Until(()=>!Active(),"failed open releases presentation");
        Assert.That(type.GetProperty("OpenedId").GetValue(replay),Is.Null);
        Assert.That((string)type.GetProperty("Error").GetValue(replay),Does.Contain("Could not open replay"));
        Assert.That(recorder.Store.Delete(broken.Id,out var error),Is.True,error);
        var malformed=Record("not room JSON");Assert.That(Open(malformed),Is.True);
        yield return Until(()=>!Active(),"malformed state closes replay");
        Assert.That((string)type.GetProperty("Error").GetValue(replay),Does.Contain("Could not present replay"));
        Assert.That(recorder.Store.Delete(malformed.Id,out error),Is.True,error);
        var valid=Record("{\"Controls\":[],\"Night\":true}",true);Assert.That(Open(valid),Is.True);
        yield return Until(()=>type.GetProperty("Room").GetValue(replay)!=null,"valid room presentation after earlier failures");
        int before=(int)sampleType.GetProperty("OperationRevision").GetValue(sample);
        sampleType.GetMethod("RecordInstructor").Invoke(sample,new object[]{"View","Replay follow"});
        Assert.That((int)sampleType.GetProperty("OperationRevision").GetValue(sample),Is.EqualTo(before),"Replay UI must not add live operations.");
        type.GetMethod("Seek").Invoke(replay,new object[]{1d});
        yield return Until(()=>type.GetProperty("Room").GetValue(replay)==null,"missing room resets prior presentation");
        type.GetMethod("Close").Invoke(replay,null);yield return Until(()=>!Active(),"reader released");
        Assert.That(recorder.Store.Delete(valid.Id,out error),Is.True,error);
        Object.Destroy(sampleObject);yield return null;
    }

    [UnityTest]
    public IEnumerator LobbyDefersRecordingAndRejectsUnassignedControls()
    {
        PrepareEditor();
        yield return new EnterPlayMode();
        yield return RunLobby();
    }

    IEnumerator RunLobby()
    {
        _managers = new List<NetworkManager>();
        _stateType = Type.GetType("DemoSessionState, Assembly-CSharp");
        var core = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/VRNetCore.prefab"));
        var server = core.GetComponent<NetworkManager>();
        var session = core.GetComponent<VRNetSession>();
        _managers.Add(server); server.SetSingleton();
        session.Config.serverPort = FreeUdpPort(); session.Config.discoveryPort = FreeUdpPort();
        var type = Type.GetType("DemoTrainingSession, Assembly-CSharp");
        var sample = new GameObject("Instructor").AddComponent(type);
        type.GetField("Session").SetValue(sample, session);
        type.GetField("Instructor").SetValue(sample, true);
        var recorder = sample.GetComponent<VRNetRecorder>();
        recorder.Store = _recordingStore = new RecordingStore(Path.GetFullPath("Library/InstructorIntegration/" + Guid.NewGuid().ToString("N")));
        yield return null;
        var open = type.GetMethod("CreateLobby");
        Assert.IsNotNull(open, "Opening the instructor room must allow joining before recording.");
        Assert.IsTrue((bool)open.Invoke(sample, new object[]{"Practice", session.Config.teamId}));
        yield return Until(() => State(server) != null, "lobby spawned");
        TrainingLobby Lobby(NetworkManager manager) => State(manager)?.GetComponent<TrainingLobby>();
        Assert.IsFalse(Lobby(server).StartTraining(), "No ready player");
        Assert.IsTrue(Lobby(server).SelectScenario(1));
        var a = CreateClient(server, session, GuidA, "Device A");
        var b = CreateClient(server, session, GuidB, "Device B");
        Assert.IsTrue(a.StartClient()); Assert.IsTrue(b.StartClient());
        yield return Until(() => Lobby(a)!=null && Lobby(b)!=null, "lobby replicated");
        Assert.IsFalse(recorder.IsRecording);
        Assert.IsFalse(State(a).GetComponent<TrainingControlNetwork>().Activate("toggle"));
        Assert.IsTrue(Lobby(a).Submit("Alex",0,true));
        yield return Until(() => Lobby(server).IsReady(a.LocalClientId), "role assignment");
        Lobby(b).Submit("Sam",0,true);
        yield return new WaitForSecondsRealtime(.15f);
        Assert.IsFalse(Lobby(server).IsReady(b.LocalClientId));
        Assert.IsFalse(Lobby(server).StartTraining(), "A connected user has no role");
        Lobby(b).Submit("Sam",1,true);
        yield return Until(() => Lobby(server).IsReady(b.LocalClientId), "second assignment");
        Assert.IsTrue(Lobby(server).StartTraining());
        yield return Until(() => recorder.IsRecording && Lobby(a).CanParticipate(a.LocalClientId), "live session");
        Assert.IsFalse(Lobby(server).SelectScenario(0));
        Assert.That(Lobby(a).Scenario, Is.EqualTo("Guided exercise"));
        Assert.IsTrue(State(a).GetComponent<TrainingControlNetwork>().Activate("toggle"));
        yield return Until(() => State(server).GetComponent<TrainingControlNetwork>().TryGetState("toggle",out var s) && s.Value==1, "live control");
        ulong oldId = a.LocalClientId;
        a.Shutdown();
        yield return Until(() => !a.IsListening && !Lobby(server).IsReady(oldId),"vacant role");
        Assert.IsTrue(a.StartClient());
        yield return Until(() => a.IsConnectedClient && Lobby(a)!=null,"rejoin");
        Lobby(a).Submit("Alex",0,true);
        yield return Until(() => Lobby(server).CanParticipate(a.LocalClientId),"reclaimed role");
        type.GetMethod("StopSession").Invoke(sample,null);
        yield return Until(() => !recorder.Store.IsSaving,"saved");
        var info = recorder.Store.List().Single();
        Assert.That(info.Status,Is.EqualTo(RecordingStatus.Complete));
        using var reader = RecordingReader.OpenProgressive(recorder.Store.PathFor(info.Id));
        Assert.That(reader.Operations.Any(x=>x.ActorName=="Alex" && x.TargetId=="toggle"),Is.True);
        Assert.That(reader.Read(0).Before.Actors.Single(x=>x.Id==GuidB).Name, Is.EqualTo("Sam"));
        Assert.That(reader.Read(0).Before.Actors.Single(x=>x.Id==GuidB).Role, Is.EqualTo("Assistant"));
        Assert.That(reader.Header.Scenario, Is.EqualTo("Guided exercise"));
        Object.Destroy(sample.gameObject);
    }

    IEnumerator RunTrainingScenario()
    {
        _managers = new List<NetworkManager>();
        _stateType = Type.GetType("DemoSessionState, Assembly-CSharp");
        var core = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/VRNetCore.prefab"));
        var server = core.GetComponent<NetworkManager>(); var session = core.GetComponent<VRNetSession>();
        _managers.Add(server); server.SetSingleton();
        session.Config.serverPort = FreeUdpPort(); session.Config.discoveryPort = FreeUdpPort();
        var sampleType = Type.GetType("DemoTrainingSession, Assembly-CSharp");
        Assert.That(sampleType, Is.Not.Null);
        var sampleObject = new GameObject("Recorded training integration");
        var sample = sampleObject.AddComponent(sampleType);
        sampleType.GetField("Session").SetValue(sample, session);
        sampleType.GetField("Instructor").SetValue(sample, true);
        var recorder = sampleObject.GetComponent<VRNetRecorder>();
        string directory = Path.GetFullPath("Library/InstructorIntegration/" + Guid.NewGuid().ToString("N"));
        recorder.Store = _recordingStore = new RecordingStore(directory);
        yield return null;
        session.StartServer();
        yield return Until(() => State(server) != null && recorder.IsRecording, "recording begins with session");
        var authoritative = State(server).GetComponent<TrainingControlNetwork>();
        Assert.That(authoritative, Is.Not.Null, "Run the sample setup to install the opt-in control state on the demo prefab.");
        var pointerType=Type.GetType("DemoControlPointer, Assembly-CSharp");
        var handOne=sampleObject.AddComponent(pointerType);var handTwo=sampleObject.AddComponent(pointerType);
        foreach(var hand in new[]{handOne,handTwo}){pointerType.GetField("Training").SetValue(hand,sample);pointerType.GetField("ControlId").SetValue(hand,"button");}
        Assert.That((bool)pointerType.GetMethod("BeginInteraction").Invoke(handOne,null),Is.True);
        Assert.That((bool)pointerType.GetMethod("BeginInteraction").Invoke(handTwo,null),Is.False,"A second local hand must not share the first hand's hold token.");
        pointerType.GetMethod("EndInteraction").Invoke(handTwo,null);
        Assert.That(authoritative.TryGetState("button",out var held)&&held.Held,Is.True);
        pointerType.GetMethod("EndInteraction").Invoke(handOne,null);
        var operations = new List<TrainingOperation>(); authoritative.OperationAccepted += operations.Add;
        var first = CreateClient(server, session, GuidA, "Operator A"); Assert.That(first.StartClient(), Is.True);
        TrainingControlNetwork Net(NetworkManager manager) => State(manager)?.GetComponent<TrainingControlNetwork>();
        bool Value(NetworkManager manager, string id, float expected) => Net(manager) != null && Net(manager).TryGetState(id, out var state) && Mathf.Abs(state.Value - expected) < .005f;
        yield return Until(() => first.IsConnectedClient && Value(first, "dial", .5f), "first control catalog");
        Assert.That(Net(first).Activate("toggle"), Is.True);
        yield return Until(() => Value(server,"toggle",1), "client toggle accepted");
        // A press/release shorter than the 10Hz pose interval must still leave two operation snapshots.
        Assert.That(Net(first).Begin("button"), Is.True); Assert.That(Net(first).End("button"), Is.True);
        yield return Until(() => operations.Count(x => x.ControlId == "button") == 2, "short press and release");
        Assert.That(Net(first).Begin("dial"), Is.True); Assert.That(Net(first).SetValue("dial", .8f), Is.True);
        yield return Until(() => Value(server,"dial",.8f), "dial owner value");
        var second = CreateClient(server, session, GuidB, "Operator B"); Assert.That(second.StartClient(), Is.True);
        yield return Until(() => second.IsConnectedClient && Value(second,"dial",.8f) && Value(second,"toggle",1), "late join control snapshot");
        // A competing client may queue a request, but cannot overwrite the held dial.
        Net(first).Renew("dial"); Net(second).Begin("dial"); Net(second).SetValue("dial",.2f); Net(second).End("dial");
        yield return new WaitForSecondsRealtime(.15f);
        Assert.That(Value(server,"dial",.8f), Is.True);
        Net(first).SetValue("dial",.9f); Net(first).End("dial");
        yield return Until(() => Value(second,"dial",.9f) && operations.Count(x=>x.ControlId=="dial")==2, "final dial value and non-spam history");
        Net(first).Begin("button");
        yield return Until(() => Value(server,"button",1), "button held before disconnect");
        first.Shutdown();
        yield return Until(() => !first.IsListening && Value(server,"button",0), "disconnect releases button");
        Assert.That(operations.Count(x=>x.ControlId=="button"&&x.Reason==TrainingOperationReason.Disconnected), Is.EqualTo(1));

        var rig = new GameObject("Recorded rig"); rig.transform.position=new Vector3(1,0,2);
        var head=Child(rig,"Recorded head",new Vector3(1,1.6f,2));
        var left=Child(rig,"Recorded left",new Vector3(.7f,1.2f,2.2f));
        var right=Child(rig,"Recorded right",new Vector3(1.3f,1.2f,2.2f));
        VRNetSession.SetLocalRig(rig.transform,head,left,right);
        yield return Until(()=>PoseMatches(Avatar(server,second.LocalClientId),rig.transform,head,left,right),"recorded rig reaches server");
        yield return new WaitForSecondsRealtime(.2f);
        var replay = (Component)sampleType.GetProperty("Replay").GetValue(sample); var replayType = replay.GetType();
        var active = recorder.Store.List().First(x=>x.IsProtected);
        Assert.That((bool)replayType.GetMethod("Open").Invoke(replay,new object[]{active}), Is.False, "Live training blocks replay.");
        sampleType.GetMethod("StopSession").Invoke(sample,null);
        yield return Until(()=>!server.IsListening&&!server.ShutdownInProgress&&!recorder.Store.IsSaving,"stop finalizes record");
        var info=recorder.Store.List().Single(); Assert.That(info.Status,Is.EqualTo(RecordingStatus.Complete));
        using(var reader=RecordingReader.OpenProgressive(recorder.Store.PathFor(info.Id),10))
        {
            while(!reader.Complete)reader.IndexMore(1);
            var pressed=reader.Operations.First(x=>x.ActorId==GuidA&&x.TargetId=="button"&&x.Phase=="Started");
            var frame=reader.Read(pressed.Time).Before;
            var roomType=sampleType.GetNestedType("RoomState");
            var room=JsonUtility.FromJson(frame.States.Single(x=>x.Id=="demo.room").Json,roomType);
            var values=(TrainingControlState[])roomType.GetField("Controls").GetValue(room);
            var button=values.Single(x=>x.Id=="button");
            Assert.That(button.Held&&button.Value==1,Is.True,"The button itself must be pressed, independent of the toggle state.");
            var end=reader.Read(info.Duration).Before;
            var actor=end.Actors.First(x=>x.Id==GuidB);
            Assert.That(actor.Head.Available&&actor.LeftHand.Available&&actor.RightHand.Available,Is.True);
            Assert.That(Vector3.Distance(actor.Head.Position,head.position),Is.LessThan(.05f));
        }
        Assert.That((bool)replayType.GetMethod("Open").Invoke(replay,new object[]{info}),Is.True);
        yield return Until(()=>!(bool)replayType.GetProperty("Loading").GetValue(replay)&&replayType.GetProperty("Room").GetValue(replay)!=null,"offline replay presentation");
        Assert.That(server.IsListening,Is.False);
        replayType.GetMethod("Seek").Invoke(replay,new object[]{info.Duration});
        yield return new WaitForSecondsRealtime(.2f);
        Assert.That((bool)replayType.GetProperty("Active").GetValue(replay),Is.True);
        session.StartServer();
        yield return Until(()=>!(bool)replayType.GetProperty("Active").GetValue(replay)&&recorder.IsRecording,"direct networking start exits replay before recording");
        sampleType.GetMethod("StopSession").Invoke(sample,null);
        yield return Until(()=>!server.IsListening&&!recorder.Store.IsSaving,"second session finalized");
        Assert.That(recorder.Store.Delete(info.Id,out var deleteError),Is.True,deleteError);
        Object.Destroy(rig); Object.Destroy(sampleObject);
        yield return null;
    }

    IEnumerator RunFailedStartScenario()
    {
        _managers = new List<NetworkManager>();
        var core = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/VRNetCore.prefab"));
        var manager = core.GetComponent<NetworkManager>();
        var session = core.GetComponent<VRNetSession>();
        _managers.Add(manager);
        manager.SetSingleton();
        int failures = 0;
        session.OnClientStartFailed += () => failures++;
        yield return null;
        void ExpectInvalidAddress()
        {
            // NGO 2.4 logs endpoint parsing and hostname validation separately;
            // newer supported Editors resolve NGO 2.13, which emits one message.
            var netcodeVersion = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(UnityTransport).Assembly).version;
            if (netcodeVersion == "2.4.0")
            {
                LogAssert.Expect(LogType.Error, new Regex("Invalid network endpoint:.*"));
                LogAssert.Expect(LogType.Error, new Regex("Target server network address.*Fully Qualified Domain Name.*"));
            }
            else LogAssert.Expect(LogType.Error, new Regex("(Invalid server address:|Provided connection address).*"));
            LogAssert.Expect(LogType.Error, new Regex(".*shutting down due to network transport start failure.*"));
        }
        ExpectInvalidAddress();
        session.StartClient("not a valid address");
        yield return Until(() => failures == 1, "initial failed-start notification");
        Assert.That(session.GetComponent<ReconnectController>().Enabled, Is.False,
            "The initial connection remains under the caller's control.");

        // Reconnect is enabled by the first successful join. Exercise that same
        // state with a real transport that cannot start, then stop a pending retry.
        session.GetComponent<ReconnectController>().Enabled = true;
        ExpectInvalidAddress();
        ExpectInvalidAddress();
        session.StartClient("not a valid address");
        yield return Until(() => failures == 3, "automatic retry after a direct start failure");
        session.StopSession();
        yield return new WaitForSecondsRealtime(2.5f);
        Assert.That(failures, Is.EqualTo(3), "Intentional stop must cancel pending retries.");
        Assert.That(manager.IsListening, Is.False);
        Assert.That(session.GetComponent<ReconnectController>().Enabled, Is.False);
    }

    IEnumerator RunLoopbackScenario()
    {
        _managers = new List<NetworkManager>();
        _stateType = Type.GetType("DemoSessionState, Assembly-CSharp");
        Assert.That(_stateType, Is.Not.Null);
        var corePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/VRNetCore.prefab");
        Assert.That(corePrefab, Is.Not.Null);
        var core = Object.Instantiate(corePrefab);
        Assert.That(core, Is.Not.Null, "VRNetCore prefab instantiation failed.");
        core.name = "Loopback Server";
        var server = core.GetComponent<NetworkManager>();
        var session = core.GetComponent<VRNetSession>();
        Assert.That(server, Is.Not.Null, "The VRNetCore prefab root must contain NetworkManager.");
        Assert.That(session, Is.Not.Null, "The VRNetCore prefab root must contain VRNetSession.");
        _managers.Add(server);
        server.SetSingleton();
        session.Config.serverPort = FreeUdpPort();
        session.Config.discoveryPort = FreeUdpPort();
        session.Config.avatarDespawnGraceSeconds = 30f;
        Assert.That(server.NetworkConfig.EnableSceneManagement, Is.False,
            "The two demo entry scenes must connect without NGO loading the server scene.");
        session.StartServer();
        Assert.That(session.IsServerRunning, Is.True, "Server startup failed.");
        yield return Until(() => State(server) != null, "server session-state spawn");
        Assert.That(IsNight(State(server)), Is.False);

        var first = CreateClient(server, session, GuidA, "Trainee A");
        Assert.That(first.StartClient(), Is.True);
        yield return Until(() => first.IsConnectedClient && State(first) != null, "first client connection and initial state");
        Assert.That(IsNight(State(first)), Is.False);
        Assert.That(Toggle(State(server)), Is.True);
        yield return Until(() => IsNight(State(first)), "night propagation to connected client");

        var second = CreateClient(server, session, GuidB, "Trainee B");
        Assert.That(second.StartClient(), Is.True);
        yield return Until(() => second.IsConnectedClient && State(second) != null, "late client connection");
        Assert.That(IsNight(State(second)), Is.True, "Late join must receive current night state without another click.");
        Assert.That(Toggle(State(first)), Is.False, "Clients must not author instructor state.");
        var settleUntil = Time.realtimeSinceStartup + 0.2f;
        while (Time.realtimeSinceStartup < settleUntil) yield return null;
        Assert.That(IsNight(State(server)) && IsNight(State(first)) && IsNight(State(second)), Is.True);
        Assert.That(session.Registry.ConnectedPlayers.Count(), Is.EqualTo(2));

        var firstId = first.LocalClientId;
        yield return Until(() => Avatar(server, firstId) != null && Avatar(first, firstId) != null && Avatar(second, firstId) != null,
            "first trainee avatar on owner, server and peer");
        var rig = new GameObject("Loopback Rig");
        var head = Child(rig, "Head", new Vector3(2.5f, 1.7f, -1.2f));
        var left = Child(rig, "Left", new Vector3(2.1f, 1.2f, -0.9f));
        var right = Child(rig, "Right", new Vector3(2.9f, 1.3f, -0.8f));
        rig.transform.position = new Vector3(2f, 0f, -1f);
        VRNetSession.SetLocalRig(rig.transform, head, left, right);
        yield return Until(() => PoseMatches(Avatar(server, firstId), rig.transform, head, left, right)
            && PoseMatches(Avatar(second, firstId), rig.transform, head, left, right), "owner pose reaching server and peer");

        var frozen = Avatar(server, firstId);
        first.Shutdown();
        yield return Until(() => !first.IsListening && !first.ShutdownInProgress
            && session.Registry.TryGetByGuid(GuidA, out var record) && !record.Connected, "disconnect roster update");
        Assert.That(frozen, Is.Not.Null, "Disconnected avatar should remain during grace time.");
        var frozenHead = frozen.Head.position;
        rig.transform.position += Vector3.right * 3f;
        settleUntil = Time.realtimeSinceStartup + 0.2f;
        while (Time.realtimeSinceStartup < settleUntil) yield return null;
        Assert.That(Vector3.Distance(frozen.Head.position, frozenHead), Is.LessThan(0.03f),
            "A dedicated server must not move an orphaned avatar from the registered local rig.");

        Assert.That(first.StartClient(), Is.True);
        yield return Until(() => first.IsConnectedClient && State(first) != null
            && session.Registry.TryGetByGuid(GuidA, out var record) && record.Connected, "same-identity reconnect");
        Assert.That(first.LocalClientId, Is.Not.EqualTo(firstId));
        Assert.That(session.Registry.AllPlayers.Count(), Is.EqualTo(2), "Rejoin must reuse the persistent roster entry.");
        Assert.That(session.Registry.ConnectedPlayers.Count(), Is.EqualTo(2));
        Assert.That(IsNight(State(first)), Is.True, "Rejoin must receive current state.");
        yield return Until(() => frozen == null || !frozen.IsSpawned, "stale avatar replacement on rejoin");

        first.Shutdown();
        second.Shutdown();
        session.StopSession();
        yield return Until(() => _managers.All(manager => !manager.IsListening && !manager.ShutdownInProgress), "all transports stopped");
        Assert.That(session.Registry.AllPlayers.Count(), Is.Zero);
        session.StartServer();
        Assert.That(session.IsServerRunning, Is.True);
        yield return Until(() => State(server) != null, "new server state after restart");
        Assert.That(IsNight(State(server)), Is.False, "A new instructor session starts in day mode.");
        Assert.That(first.StartClient(), Is.True);
        yield return Until(() => first.IsConnectedClient && State(first) != null, "client reconnect after server restart");
        Assert.That(IsNight(State(first)), Is.False);
        Assert.That(session.Registry.AllPlayers.Count(), Is.EqualTo(1));
        Object.Destroy(rig);
    }

    NetworkManager CreateClient(NetworkManager server, VRNetSession session, string guid, string playerName)
    {
        var go = new GameObject("Loopback " + playerName);
        var transport = go.AddComponent<UnityTransport>();
        var client = go.AddComponent<NetworkManager>();
        _managers.Add(client);
        client.NetworkConfig = new NetworkConfig
        {
            NetworkTransport = transport,
            EnableSceneManagement = false,
            ConnectionApproval = true,
            PlayerPrefab = server.NetworkConfig.PlayerPrefab,
            TickRate = server.NetworkConfig.TickRate,
            ConnectionData = new ConnectionPayload
            {
                playerGuid = guid, playerName = playerName,
                teamId = session.Config.teamId, appVersion = session.Config.appVersion
            }.ToBytes()
        };
        client.NetworkConfig.Prefabs.NetworkPrefabsLists.AddRange(server.NetworkConfig.Prefabs.NetworkPrefabsLists);
        transport.SetConnectionData("127.0.0.1", (ushort)session.Config.serverPort);
        transport.ConnectTimeoutMS = 500;
        transport.MaxConnectAttempts = 5;
        // NGO InstantiateNetworkPrefab assigns NetworkManagerOwner to the receiving
        // manager before spawn. Only the server uses the process-wide session singleton.
        return client;
    }

    Component State(NetworkManager manager)
    {
        if (manager == null || manager.SpawnManager == null) return null;
        return manager.SpawnManager.SpawnedObjectsList
            .Where(value => value != null && value.IsSpawned)
            .Select(value => value.GetComponent(_stateType)).FirstOrDefault(value => value != null);
    }

    static VRNetAvatar Avatar(NetworkManager manager, ulong owner)
        => manager.SpawnManager.SpawnedObjectsList.Where(value => value != null && value.OwnerClientId == owner)
            .Select(value => value.GetComponent<VRNetAvatar>()).FirstOrDefault(value => value != null);

    bool IsNight(Component state) => state != null && (bool)_stateType.GetProperty("IsNight").GetValue(state);
    bool Toggle(Component state) => (bool)_stateType.GetMethod("ToggleDayNight").Invoke(state, null);

    static Transform Child(GameObject parent, string name, Vector3 position)
    {
        var child = new GameObject(name).transform;
        child.SetParent(parent.transform);
        child.position = position;
        return child;
    }

    static bool PoseMatches(VRNetAvatar avatar, Transform root, Transform head, Transform left, Transform right)
        => avatar != null && Vector3.Distance(avatar.transform.position, root.position) < 0.04f
            && Vector3.Distance(avatar.Head.position, head.position) < 0.04f
            && Vector3.Distance(avatar.LeftHand.position, left.position) < 0.04f
            && Vector3.Distance(avatar.RightHand.position, right.position) < 0.04f;

    IEnumerator Until(Func<bool> condition, string phase)
    {
        var deadline = Time.realtimeSinceStartup + 12f;
        while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.That(condition(), Is.True, "Timed out: " + phase + ". " + string.Join("; ", _managers
            .Where(manager => manager != null).Select(manager => $"{manager.name}: listening={manager.IsListening}, connected={manager.IsConnectedClient}, clients={manager.ConnectedClientsIds.Count}, reason={manager.DisconnectReason}")));
    }

    static int FreeUdpPort()
    {
        using var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.Client.LocalEndPoint).Port;
    }

    static void PrepareEditor()
    {
        if (Application.isPlaying) return;
        Assert.That(EditorSceneManager.GetSceneManagerSetup().All(scene => !UnityEngine.SceneManagement.SceneManager.GetSceneByPath(scene.path).isDirty),
            Is.True, "Save open scenes before running the loopback integration test.");
        var snapshot = new EditorSnapshot
        {
            scenes = EditorSceneManager.GetSceneManagerSetup().Select(scene => new SceneSnapshot
                { path = scene.path, loaded = scene.isLoaded, active = scene.isActive }).ToArray()
        };
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(XrAsset))
        {
            var serialized = new SerializedObject(asset);
            var property = serialized.FindProperty("m_InitManagerOnStart");
            if (property == null) continue;
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string _, out long localId);
            snapshot.xr.Add(new XrSnapshot { localId = localId, enabled = property.boolValue });
        }
        SessionState.SetString(SnapshotKey, JsonUtility.ToJson(snapshot));
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(XrAsset))
        {
            var serialized = new SerializedObject(asset);
            var property = serialized.FindProperty("m_InitManagerOnStart");
            if (property == null) continue;
            property.boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
        AssetDatabase.SaveAssets();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        _managers ??= new List<NetworkManager>();
        if (Application.isPlaying)
        {
            foreach (var manager in _managers)
                if (manager != null) manager.Shutdown(true);
            var deadline = Time.realtimeSinceStartup + 5f;
            while (_managers.Any(manager => manager != null && manager.IsListening) && Time.realtimeSinceStartup < deadline)
                yield return null;
            foreach (var manager in _managers)
                if (manager != null) Object.Destroy(manager.gameObject);
            VRNetSession.SetLocalRig(null, null, null, null);
            yield return null;
            yield return new ExitPlayMode();
        }
        _managers.Clear();
        _recordingStore?.Dispose();_recordingStore=null;
        RestoreEditorState();
    }

    public static void RestoreEditorState()
    {
        var json = SessionState.GetString(SnapshotKey, "");
        if (string.IsNullOrEmpty(json)) return;
        var snapshot = JsonUtility.FromJson<EditorSnapshot>(json);
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(XrAsset))
        {
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string _, out long localId);
            var saved = snapshot.xr.FirstOrDefault(value => value.localId == localId);
            if (saved == null) continue;
            var serialized = new SerializedObject(asset);
            serialized.FindProperty("m_InitManagerOnStart").boolValue = saved.enabled;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
        AssetDatabase.SaveAssets();
        if (snapshot.scenes != null && snapshot.scenes.Length > 0)
            EditorSceneManager.RestoreSceneManagerSetup(snapshot.scenes.Select(scene => new SceneSetup
                { path = scene.path, isLoaded = scene.loaded, isActive = scene.active }).ToArray());
        SessionState.EraseString(SnapshotKey);
    }
}
