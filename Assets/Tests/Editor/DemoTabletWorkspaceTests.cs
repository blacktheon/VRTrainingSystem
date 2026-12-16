using System;
using System.IO;
using System.Linq;
using System.Collections;
using DSTA.VRNet.Recording;
using DSTA.VRNet.Core;
using DSTA.VRNet.Training;
using Unity.Netcode;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public partial class DemoNetworkIntegrationTests
{
    [UnityTest]
    public IEnumerator TabletWorkspace_FromLobbyToPersonalFeedback()
    {
        PrepareEditor();
        yield return new EnterPlayMode();
        yield return TabletScenario();
    }

    static Button FindAction(string action) => Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
        .FirstOrDefault(b => b.name == action && b.isActiveAndEnabled);
    static void Tap(string action)
    {
        var button = FindAction(action);
        Assert.IsTrue(button != null && button.IsInteractable(), "Missing or disabled action " + action);
        Canvas.ForceUpdateCanvases();
        var rect=(RectTransform)button.transform;
        var system=UnityEngine.EventSystems.EventSystem.current;
        Assert.IsNotNull(system);
        var data=new UnityEngine.EventSystems.PointerEventData(system)
        {
            position=RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center))
        };
        var hits=new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
        system.RaycastAll(data,hits);
        Assert.IsTrue(hits.Count>0 && hits[0].gameObject.GetComponentInParent<Button>()==button, "Obstructed action "+action+" at "+data.position+" hit "+string.Join(", ",hits.Select(r=>r.gameObject.name)));
        button.onClick.Invoke();
    }

    IEnumerator TabletScenario()
    {
        _managers = new();
        _stateType = Type.GetType("DemoSessionState, Assembly-CSharp");
        EditorSceneManager.LoadSceneInPlayMode("Assets/Scenes/PortableInstructorDemo.unity",new LoadSceneParameters(LoadSceneMode.Single));
        yield return null;
        var recorder = Object.FindFirstObjectByType<VRNetRecorder>();
        recorder.Store = _recordingStore = new RecordingStore(Path.GetFullPath("Library/InstructorIntegration/" + Guid.NewGuid().ToString("N")));
        var session = Object.FindFirstObjectByType<VRNetSession>();
        var server = session.GetComponent<NetworkManager>();
        _managers.Add(server);
        session.Config.serverPort = FreeUdpPort(); session.Config.discoveryPort = FreeUdpPort();
        yield return new WaitForSecondsRealtime(.3f);
        foreach (string tab in new[]{"Live","Replay","Feedback"})
            Assert.IsNotNull(FindAction(tab), "Missing instructor tab " + tab);
        Assert.IsNull(GameObject.Find("Instructor sidebar"));
        Assert.IsTrue(FindAction("Live").GetComponentInChildren<RawImage>().texture != null);
        var camera = Object.FindFirstObjectByType<Camera>();
        Assert.That(camera.rect.xMax, Is.LessThan(.8f));
        Assert.That(camera.rect.yMax, Is.LessThan(.91f));
        Tap("Side panel");
        yield return new WaitForSecondsRealtime(.25f);
        Assert.That(camera.rect.xMax, Is.GreaterThan(.9f));
        Tap("Side panel");
        Tap("Create lobby");
        yield return null;
        Tap("Open lobby");
        yield return Until(()=>State(server)!=null && FindAction("Start training")!=null,"lobby workspace");
        Assert.IsFalse(recorder.IsRecording);
        var client = CreateClient(server, session, GuidA, "Device A");
        Assert.IsTrue(client.StartClient());
        yield return Until(()=>State(client)!=null && State(client).GetComponent<TrainingLobby>().RoleCount>0,"lobby on client");
        Assert.IsTrue(State(client).GetComponent<TrainingLobby>().Submit("Jamie",0,true));
        yield return Until(()=>FindAction("Start training")?.interactable==true,"instructor sees ready member");
        Tap("Start training");
        yield return Until(()=>recorder.IsRecording && FindAction("Bookmark")?.interactable==true,"recording controls");
        Tap("Bookmark");
        Assert.IsFalse(FindAction("Feedback").interactable);
        yield return new WaitForSecondsRealtime(.3f);
        Tap("Stop session");
        yield return null;
        Tap("Stop and save");
        yield return Until(()=>!server.IsListening && !recorder.Store.IsSaving && !recorder.IsRecording,"finished recording");
        var info = recorder.Store.List().Single();
        Assert.AreEqual(1, recorder.Store.Review(info.Id).Bookmarks.Count);
        yield return new WaitForSecondsRealtime(.4f);
        Tap("Replay");
        yield return null;
        Tap("Play recording");
        yield return Until(()=>FindAction("Feedback")?.interactable==true,"reviewable replay");
        Tap("Saved");
        yield return Until(()=>FindAction("Saved moment")!=null,"saved moment in drawer");
        Tap("Saved moment"); Tap("Speed");
        yield return null;
        Tap("2×");
        Tap("Controls"); yield return new WaitForSecondsRealtime(.25f);
        Assert.IsNotNull(GameObject.Find("Control"));
        Tap("Room");
        yield return new WaitForSecondsRealtime(.3f);
        Tap("Feedback");
        yield return Until(()=>FindAction("Achieved")!=null,"feedback page");
        Tap("Achieved"); Tap("Save feedback");
        Assert.AreEqual(2,recorder.Store.Review(info.Id).Assessments.Single().Rating);
        Tap("Hide feedback");
        yield return Until(()=>FindAction("Live")!=null && FindAction("Feedback").interactable,"return to replay");
        Tap("Live");
        yield return Until(()=>FindAction("Create lobby")?.interactable==true,"live workspace restored");
        Assert.IsFalse(server.IsListening);
    }
}
