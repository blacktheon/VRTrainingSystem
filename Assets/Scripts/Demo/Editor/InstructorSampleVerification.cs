using System;
using System.IO;
using System.Linq;
using DSTA.VRNet.Editor;
using DSTA.VRNet.Core;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Explicit batch visual probe. It restores XR startup and never runs on ordinary editor startup.</summary>
[InitializeOnLoad]
public static class InstructorSampleVerification
{
    const string Key="VRNet.Instructor.VisualProbe", XrPath="Assets/XR/XRGeneralSettingsPerBuildTarget.asset", Backup="Library/InstructorVisualXrBackup.bin";
    static double _stageAt;
    static int _restoreAttempts, _exitCode;
    static InstructorSampleVerification()=>EditorApplication.update+=Tick;

    public static void ExportForVerification()
    {
        InstructorSampleSetup.Setup();
        InstructorSampleExport.Export();
        InstructorSampleExport.ImportForVerification();
    }

    public static void VerifyImported()
    {
        InstructorSampleExport.Validate();
        var original=EditorSceneManager.GetSceneManagerSetup();
        try
        {
            foreach(var name in new[]{"ServerDemoScene","ClientDemoScene"})
            {
                var scene=EditorSceneManager.OpenScene(InstructorSampleExport.VerificationImportPath+"/Scenes/"+name+".unity");
                var objects=scene.GetRootGameObjects().SelectMany(x=>x.GetComponentsInChildren<Transform>(true)).Select(x=>x.gameObject).ToArray();
                if(objects.Any(x=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(x)>0))throw new InvalidOperationException("Missing script in "+name);
                if(!objects.SelectMany(x=>x.GetComponents<MonoBehaviour>()).Any(x=>x!=null&&x.GetType().FullName=="DSTA.VRNet.Samples.DemoTrainingSession"))
                    throw new InvalidOperationException("Imported sample assembly is not bound in "+name);
                var panel=objects.SelectMany(x=>x.GetComponents<MonoBehaviour>()).FirstOrDefault(
                    x=>x!=null && x.GetType().FullName=="DSTA.VRNet.Samples.DemoInstructorDashboard");
                if(name=="ServerDemoScene")
                {
                    if(panel==null || new SerializedObject(panel).FindProperty("InstructorIcons")?.objectReferenceValue==null)
                        throw new InvalidOperationException("Imported instructor icons are missing.");
                }
                else if(panel!=null) throw new InvalidOperationException("Instructor UI imported into client scene.");
                var core=objects.Select(x=>x.GetComponent<VRNetSession>()).FirstOrDefault(x=>x!=null);
                if(core==null||core.GetComponent<NetworkManager>().NetworkConfig.PlayerPrefab==null)throw new InvalidOperationException("Missing imported network prefab in "+name);
            }
        }
        finally
        {
            if(original.Length>0&&original.All(x=>!string.IsNullOrEmpty(x.path)))EditorSceneManager.RestoreSceneManagerSetup(original);
            else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }
        Debug.Log("[VRNet] Imported sample compiled independently and both scenes resolved all scripts and avatar bindings.");
    }

    public static void Capture()
    {
        VerifyImported();
        if(File.Exists(XrPath))
        {
            File.Copy(XrPath,Backup,true);
            foreach(var asset in AssetDatabase.LoadAllAssetsAtPath(XrPath))
            {
                var so=new SerializedObject(asset);var p=so.FindProperty("m_InitManagerOnStart");if(p==null)continue;
                p.boolValue=false;so.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.SaveAssets();
        }
        EditorSceneManager.OpenScene("Assets/Scenes/PortableInstructorDemo.unity");
        SessionState.SetInt(Key,1);EditorApplication.isPlaying=true;
    }
    static void Tick()
    {
        int stage=SessionState.GetInt(Key,0);if(stage==0)return;
        try
        {
            if(stage==8){if(EditorApplication.timeSinceStartup-_stageAt>.25)Finish(_exitCode);return;}
            if(stage==1&&EditorApplication.isPlaying&&!EditorApplication.isCompiling)
            {SessionState.SetInt(Key,2);_stageAt=EditorApplication.timeSinceStartup;return;}
            if(stage==2&&EditorApplication.timeSinceStartup-_stageAt>2)
            {
                var training=UnityEngine.Object.FindFirstObjectByType<DemoTrainingSession>();
                if(training==null)throw new InvalidOperationException("Training sample did not start.");
                if(!training.CreateSession("Instructor sample verification","TEAM-A"))throw new InvalidOperationException(training.Error);
                CreateTrainee(training.Session);
                SessionState.SetInt(Key,3);_stageAt=EditorApplication.timeSinceStartup;return;
            }
            if(stage==3&&EditorApplication.timeSinceStartup-_stageAt>2)
            {
                var training=UnityEngine.Object.FindFirstObjectByType<DemoTrainingSession>();
                training.Controls.InstructorActivate("toggle");
                training.Controls.InstructorBegin("dial");training.Controls.InstructorSetValue("dial",.75f);training.Controls.InstructorEnd("dial");
                SessionState.SetInt(Key,4);_stageAt=EditorApplication.timeSinceStartup;return;
            }
            if(stage==4&&EditorApplication.timeSinceStartup-_stageAt>.5)
            {
                CaptureCanvas("Logs/instructor-live.png",1280,800);
                CaptureCanvas("Logs/instructor-wide.png",1920,1080);
                CaptureCanvas("Logs/instructor-compact.png",1024,768);
                var training=UnityEngine.Object.FindFirstObjectByType<DemoTrainingSession>();training.StopSession();
                SessionState.SetInt(Key,5);_stageAt=EditorApplication.timeSinceStartup;return;
            }
            if(stage==5)
            {
                var training=UnityEngine.Object.FindFirstObjectByType<DemoTrainingSession>();if(training.Recorder.Store.IsSaving||training.NetworkBusy)return;
                var info=training.Recorder.Store.List().OrderByDescending(x=>x.Header?.StartedUtc).First(x=>x.Header?.Title=="Instructor sample verification");
                File.Copy(training.Recorder.Store.PathFor(info.Id),"Logs/instructor-example-record.json",true);
                if(!training.Replay.Open(info))throw new InvalidOperationException(training.Replay.Error);
                SessionState.SetInt(Key,6);_stageAt=EditorApplication.timeSinceStartup;return;
            }
            if(stage==6&&EditorApplication.timeSinceStartup-_stageAt>2)
            {
                CaptureCanvas("Logs/instructor-replay.png");
                UnityEngine.Object.FindFirstObjectByType<DemoTrainingSession>().Replay.Close();
                SessionState.SetInt(Key,7);EditorApplication.isPlaying=false;return;
            }
            if(stage==7&&!EditorApplication.isPlayingOrWillChangePlaymode)Finish(0);
        }
        catch(Exception error){Debug.LogException(error);Finish(1);}
    }
    static void CaptureCanvas(string path,int width=1280,int height=800)
    {
        var canvas=UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).First(x=>x.name=="VRNet instructor dashboard");
        var camera=Camera.main;var target=new RenderTexture(width,height,24);target.Create();
        var oldMode=canvas.renderMode;var oldCamera=canvas.worldCamera;var oldTarget=camera.targetTexture;var oldRect=camera.rect;float oldPlane=canvas.planeDistance;
        // A single render request preserves the 3D scene under screen-space UI in URP.
        // The probe uses a full viewport; the spectator camera fits the tablet workspace in Play mode.
        camera.targetTexture=target;camera.rect=new Rect(0,0,1,1);
        canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
        Canvas.ForceUpdateCanvases();
        if(GraphicsSettings.currentRenderPipeline!=null)RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest{destination=target});
        else camera.Render();
        var previous=RenderTexture.active;RenderTexture.active=target;var texture=new Texture2D(width,height,TextureFormat.RGB24,false);
        texture.ReadPixels(new Rect(0,0,width,height),0,0);texture.Apply();Directory.CreateDirectory("Logs");File.WriteAllBytes(path,texture.EncodeToPNG());
        RenderTexture.active=previous;canvas.renderMode=oldMode;canvas.worldCamera=oldCamera;canvas.planeDistance=oldPlane;camera.targetTexture=oldTarget;camera.rect=oldRect;
        UnityEngine.Object.Destroy(texture);target.Release();UnityEngine.Object.Destroy(target);
        Debug.Log("[VRNet visual] Saved "+path);
    }
    static void CreateTrainee(VRNetSession session)
    {
        var server=session.GetComponent<NetworkManager>();
        var go=new GameObject("Visual probe trainee");var transport=go.AddComponent<UnityTransport>();var client=go.AddComponent<NetworkManager>();
        client.NetworkConfig=new NetworkConfig{NetworkTransport=transport,EnableSceneManagement=false,ConnectionApproval=true,PlayerPrefab=server.NetworkConfig.PlayerPrefab,
            ConnectionData=new ConnectionPayload{playerGuid=Guid.NewGuid().ToString(),playerName="Sample trainee",teamId=session.Config.teamId,appVersion=session.Config.appVersion}.ToBytes()};
        client.NetworkConfig.Prefabs.NetworkPrefabsLists.AddRange(server.NetworkConfig.Prefabs.NetworkPrefabsLists);
        transport.SetConnectionData("127.0.0.1",(ushort)session.Config.serverPort);
        var rig=new GameObject("Visual probe rig");
        Transform Part(string name,Vector3 point){var child=new GameObject(name).transform;child.SetParent(rig.transform,false);child.localPosition=point;return child;}
        VRNetSession.SetLocalRig(rig.transform,Part("Head",new Vector3(-.8f,1.6f,.3f)),Part("Left",new Vector3(-1.1f,1.2f,.6f)),Part("Right",new Vector3(-.5f,1.2f,.6f)));
        client.StartClient();
    }
    static void Finish(int code)
    {
        if(File.Exists(Backup)&&(!File.Exists(XrPath)||!File.ReadAllBytes(XrPath).SequenceEqual(File.ReadAllBytes(Backup))))
        {
            try{BuildSettingsFiles.Restore(XrPath,File.ReadAllBytes(Backup));}
            catch(IOException)when(++_restoreAttempts<12)
            {
                // Unity can briefly retain a write handle while leaving Play mode.
                _exitCode=code;_stageAt=EditorApplication.timeSinceStartup;SessionState.SetInt(Key,8);return;
            }
        }
        SessionState.EraseInt(Key);
        Debug.Log("[VRNet visual] Completed with exit code "+code);
        EditorApplication.Exit(code);
    }
}
