// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

/// <summary>Desktop test controls, with the same public adapters used by the physical VR examples.</summary>
public sealed class DemoClientControls : MonoBehaviour
{
    public DemoTrainingSession Training;
    Canvas _canvas;
    Text _status;
    Slider _dial;
    Button _button, _toggle;
    double _next;
    void Start()
    {
        _canvas = DemoTrainingUI.Canvas("Desktop shared controls");
        var panel = DemoTrainingUI.Rect(_canvas.transform,"Controls",0,0,430,170);
        panel.anchorMin=panel.anchorMax=panel.pivot=new Vector2(1,0); panel.anchoredPosition=new Vector2(-16,16);
        DemoTrainingUI.Image(panel,DemoTrainingUI.Background);
        DemoTrainingUI.Text(panel,"SHARED TRAINING CONTROLS",16,12,400,28,20);
        _button=DemoTrainingUI.Button(panel,"Hold button",16,50,185,42,null);
        var button = _button.gameObject.AddComponent<DemoControlPointer>(); button.Training=Training; button.ControlId="button";
        _toggle=DemoTrainingUI.Button(panel,"Toggle switch",219,50,195,42,null);
        var toggle = _toggle.gameObject.AddComponent<DemoControlPointer>(); toggle.Training=Training; toggle.ControlId="toggle"; toggle.IsToggle=true;
        DemoTrainingUI.Text(panel,"Dial",16,108,60,28,18);
        _dial=DemoTrainingUI.Slider(panel,80,102,334,32,null);
        var dial = _dial.gameObject.AddComponent<DemoControlPointer>(); dial.Training=Training; dial.ControlId="dial"; dial.Dial=_dial;
        _dial.onValueChanged.AddListener(dial.SetNormalizedValue);
        _status=DemoTrainingUI.Text(panel,"Connect to the tablet to operate controls.",16,140,398,24,15);
    }
    void Update()
    {
        if (_canvas == null) return;
        // The headset uses the physical board and controller example, not a flat overlay.
        _canvas.enabled=!XRSettings.isDeviceActive && Application.platform!=RuntimePlatform.Android;
        if(Time.unscaledTimeAsDouble<_next)return;_next=Time.unscaledTimeAsDouble+.1;
        var controls=Training!=null?Training.Controls:null; bool connected=controls!=null&&controls.IsSpawned &&
            (Training.Lobby==null || Training.Lobby.CanParticipate(controls.NetworkManager.LocalClientId));
        _button.interactable=_toggle.interactable=_dial.interactable=connected;
        if(connected)
        {
            if(controls.TryGetState("dial",out var dial))_dial.SetValueWithoutNotify(dial.Value);
            bool on=controls.TryGetState("toggle",out var toggle)&&toggle.Value>.5f;
            _status.text="Switch "+(on?"ON":"OFF")+" · Shared with every connected trainee";
        }
    }
    void OnDestroy(){if(_canvas!=null)Destroy(_canvas.gameObject);}
}
}
