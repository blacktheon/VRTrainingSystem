// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using DSTA.VRNet.Core;
using UnityEngine;
using UnityEngine.UI;

public sealed class DemoPortableConnect : MonoBehaviour
{
    public VRNetSession Session;
    Canvas _canvas; Text _status;
    void Start()
    {
        _canvas=DemoTrainingUI.Canvas("Desktop connection");
        var panel=DemoTrainingUI.Rect(_canvas.transform,"Connection",16,16,360,180);DemoTrainingUI.Image(panel,DemoTrainingUI.Background);
        DemoTrainingUI.Text(panel,"VRNET / DESKTOP TRAINEE",14,12,332,30,21);
        var ip=DemoTrainingUI.Input(panel,"127.0.0.1",14,54,200,36);
        DemoTrainingUI.Button(panel,"Connect IP",224,54,122,36,()=>Session.StartClient(ip.text));
        DemoTrainingUI.Button(panel,"Find tablet",14,104,160,36,Session.StartClientAuto);
        DemoTrainingUI.Button(panel,"Disconnect",184,104,162,36,Session.StopSession);
        _status=DemoTrainingUI.Text(panel,"WASD to move · right-drag to turn",14,148,332,24,14);
        Session.OnStatusChanged+=Status;
    }
    void Status(string value){if(_status!=null)_status.text=value;}
    void OnDestroy(){if(Session!=null)Session.OnStatusChanged-=Status;if(_canvas!=null)Destroy(_canvas.gameObject);}
}
}
