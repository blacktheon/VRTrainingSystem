// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using DSTA.VRNet.Core;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Optional headset-free reference rig. Real projects register their own XR transforms.</summary>
public sealed class DemoDesktopRig : MonoBehaviour
{
    public Transform Head, LeftHand, RightHand;
    float _yaw;
    void Start() { VRNetSession.SetLocalRig(transform,Head,LeftHand,RightHand); _yaw=transform.eulerAngles.y; }
    void Update()
    {
        if (UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject?.GetComponent<UnityEngine.UI.InputField>()?.isFocused == true) return;
        var keys=Keyboard.current;
        if(keys!=null)
        {
            var move=new Vector3((keys.dKey.isPressed?1:0)-(keys.aKey.isPressed?1:0),0,(keys.wKey.isPressed?1:0)-(keys.sKey.isPressed?1:0));
            transform.position+=transform.TransformDirection(move)*Time.unscaledDeltaTime*1.5f;
        }
        if(Mouse.current!=null&&Mouse.current.rightButton.isPressed)
        { _yaw+=Mouse.current.delta.ReadValue().x*.15f;transform.rotation=Quaternion.Euler(0,_yaw,0); }
    }
}
}
