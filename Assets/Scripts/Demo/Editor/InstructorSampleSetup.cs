using System;
using System.IO;
using System.Linq;
using DSTA.VRNet.Core;
using DSTA.VRNet.Training;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>Idempotent authoring for the reference scenes; never runs merely by importing the package.</summary>
public static class InstructorSampleSetup
{
    const string Server="Assets/Scenes/ServerDemoScene.unity", Client="Assets/Scenes/ClientDemoScene.unity";
    const string PortableServer="Assets/Scenes/PortableInstructorDemo.unity", PortableClient="Assets/Scenes/DesktopClientDemo.unity";
    public static TrainingControlDefinition[] Definitions()=>new[]
    {
        new TrainingControlDefinition("button","Practice button",TrainingControlKind.MomentaryButton),
        new TrainingControlDefinition("toggle","Shared switch",TrainingControlKind.Toggle),
        new TrainingControlDefinition("dial","Adjustment dial",TrainingControlKind.Dial,.5f)
    };

    [MenuItem("VRNet/Setup Instructor Training Sample")]
    public static void Setup()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Stop Play mode before sample setup.");
        for(int i=0;i<SceneManager.sceneCount;i++)
            if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Save your open scenes before running sample setup.");
        var original=EditorSceneManager.GetSceneManagerSetup();
        try
        {
            var prefab=PrefabUtility.LoadPrefabContents("Assets/Prefabs/DemoSessionState.prefab");
            try
            {
                var controls=prefab.GetComponent<TrainingControlNetwork>()??prefab.AddComponent<TrainingControlNetwork>();controls.Configure(Definitions());
                if (!prefab.GetComponent<TrainingLobby>()) prefab.AddComponent<TrainingLobby>();
                PrefabUtility.SaveAsPrefabAsset(prefab,"Assets/Prefabs/DemoSessionState.prefab");
            }
            finally{PrefabUtility.UnloadPrefabContents(prefab);}
            ConfigureExisting(Server,true); ConfigureExisting(Client,false);
            CreatePortable(PortableServer,true); CreatePortable(PortableClient,false);
            AssetDatabase.SaveAssets();
        }
        finally
        {
            if(original.Length>0&&original.All(x=>!string.IsNullOrEmpty(x.path)))EditorSceneManager.RestoreSceneManagerSetup(original);
            else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }
        Debug.Log("[VRNet] Instructor sample scenes configured. STBC was not touched.");
    }
    static void ConfigureExisting(string path,bool instructor)
    {
        var scene=EditorSceneManager.OpenScene(path);
        var session=UnityEngine.Object.FindFirstObjectByType<VRNetSession>();
        var spectator=UnityEngine.Object.FindFirstObjectByType<DemoSpectatorCamera>();
        if(instructor)
        {
            foreach(var old in UnityEngine.Object.FindObjectsByType<DemoServerUI>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            {
                var serialized=new SerializedObject(old);var panel=serialized.FindProperty("_startPanel").objectReferenceValue as GameObject;
                var canvas=panel!=null?panel.GetComponentInParent<Canvas>(true):null;
                if(canvas!=null)canvas.gameObject.SetActive(false);
                old.enabled=false;
            }
        }
        var training=ConfigureTraining(scene,session,spectator,instructor);
        if(!instructor)
        {
            var rig=UnityEngine.Object.FindFirstObjectByType<DemoRigBinder>();
            if(rig!=null)
            {
                var so=new SerializedObject(rig);var interactor=training.GetComponent<DemoControlInteractor>();
                interactor.LeftHand=so.FindProperty("_leftHand").objectReferenceValue as Transform;
                interactor.RightHand=so.FindProperty("_rightHand").objectReferenceValue as Transform;
            }
        }
        EditorSceneManager.SaveScene(scene,path);
    }
    static DemoTrainingSession ConfigureTraining(Scene scene,VRNetSession session,DemoSpectatorCamera camera,bool instructor)
    {
        var root=scene.GetRootGameObjects().FirstOrDefault(x=>x.name=="Instructor training sample")??new GameObject("Instructor training sample");
        var training=root.GetComponent<DemoTrainingSession>()??root.AddComponent<DemoTrainingSession>();training.Session=session;training.Instructor=instructor;training.Spectator=camera;
        var boardObject=root.transform.Find("Shared control board");
        if(boardObject==null){boardObject=new GameObject("Shared control board").transform;boardObject.SetParent(root.transform,false);}
        boardObject.localPosition=new Vector3(0,1.15f,1.4f);
        var board=boardObject.GetComponent<DemoControlBoard>()??boardObject.gameObject.AddComponent<DemoControlBoard>();board.Training=training;board.VisualMaterial=VisualMaterial();
        if(instructor)
        {var dashboard=root.GetComponent<DemoInstructorDashboard>()??root.AddComponent<DemoInstructorDashboard>();dashboard.Training=training;
            dashboard.InstructorIcons=AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Settings/VRNetInstructorIcons.png");}
        else
        {
            var controls=root.GetComponent<DemoClientControls>()??root.AddComponent<DemoClientControls>();controls.Training=training;
            var interactor=root.GetComponent<DemoControlInteractor>()??root.AddComponent<DemoControlInteractor>();interactor.Training=training;interactor.Board=board;
        }
        return training;
    }
    static void CreatePortable(string path,bool instructor)
    {
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var core=PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/VRNetCore.prefab")) as GameObject;
        var session=core.GetComponent<VRNetSession>();
        var floor=GameObject.CreatePrimitive(PrimitiveType.Plane);floor.name="Practice floor";floor.transform.localScale=new Vector3(2,1,2);
        var sun=new GameObject("Sun",typeof(Light));sun.GetComponent<Light>().type=LightType.Directional;sun.GetComponent<Light>().intensity=1.1f;sun.transform.rotation=Quaternion.Euler(45,-30,0);RenderSettings.sun=sun.GetComponent<Light>();
        new GameObject("Lighting",typeof(DemoLightingController));
        CreateEventSystem();
        var camera=new GameObject("Main Camera",typeof(Camera),typeof(AudioListener));camera.tag="MainCamera";camera.GetComponent<Camera>().clearFlags=CameraClearFlags.SolidColor;camera.GetComponent<Camera>().backgroundColor=new Color(.06f,.1f,.15f);
        DemoSpectatorCamera spectator=null;
        if(instructor)
        {
            floor.AddComponent<DemoPracticeFloor>();
            camera.transform.SetPositionAndRotation(new Vector3(.87f,3.12f,-1.8f),Quaternion.Euler(34,-16,0));
            spectator=camera.AddComponent<DemoSpectatorCamera>();
        }
        var training=ConfigureTraining(scene,session,spectator,instructor);
        if(!instructor)
        {
            var rig=new GameObject("Desktop test rig").AddComponent<DemoDesktopRig>();camera.transform.SetParent(rig.transform,false);camera.transform.localPosition=new Vector3(0,1.65f,-.4f);rig.Head=camera.transform;
            rig.LeftHand=new GameObject("Left hand pose").transform;rig.LeftHand.SetParent(rig.transform,false);rig.LeftHand.localPosition=new Vector3(-.25f,1.25f,.3f);
            rig.RightHand=new GameObject("Right hand pose").transform;rig.RightHand.SetParent(rig.transform,false);rig.RightHand.localPosition=new Vector3(.25f,1.25f,.3f);
            var interactor=training.GetComponent<DemoControlInteractor>();interactor.LeftHand=rig.LeftHand;interactor.RightHand=rig.RightHand;
            var connect=new GameObject("Desktop connection").AddComponent<DemoPortableConnect>();connect.Session=session;
        }
        EditorSceneManager.SaveScene(scene,path);
    }

    // Called by the isolated batch editor; scene edits are complete before running tests or builds.
    public static void SetupBatch()=>Setup();

    static void CreateEventSystem()
    {
        const string path="Packages/com.unity.inputsystem/InputSystem/Plugins/PlayerInput/DefaultInputActions.inputactions";
        var actions=AssetDatabase.LoadAssetAtPath<InputActionAsset>(path);
        var references=AssetDatabase.LoadAllAssetsAtPath(path).OfType<InputActionReference>().ToArray();
        InputActionReference Ref(string name)=>references.First(x=>x.action!=null&&x.action.actionMap.name=="UI"&&x.action.name==name);
        var go=new GameObject("EventSystem");go.SetActive(false);go.AddComponent<EventSystem>();
        var module=go.AddComponent<InputSystemUIInputModule>();module.actionsAsset=actions;
        module.point=Ref("Point");module.move=Ref("Navigate");module.submit=Ref("Submit");module.cancel=Ref("Cancel");
        module.leftClick=Ref("Click");module.rightClick=Ref("RightClick");module.middleClick=Ref("MiddleClick");module.scrollWheel=Ref("ScrollWheel");
        module.trackedDevicePosition=Ref("TrackedDevicePosition");module.trackedDeviceOrientation=Ref("TrackedDeviceOrientation");go.SetActive(true);
    }
    static Material VisualMaterial()
    {
        const string path="Assets/Materials/VRNetSampleUnlit.mat";
        if(!AssetDatabase.IsValidFolder("Assets/Materials"))AssetDatabase.CreateFolder("Assets","Materials");
        var material=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(material==null){material=DemoControlBoard.CreateMaterial(Color.white);AssetDatabase.CreateAsset(material,path);}
        return material;
    }
}
