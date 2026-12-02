// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>UGUI adapter; another XR interaction system can call these public methods directly.</summary>
public sealed class DemoControlPointer : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IEndDragHandler
{
    public DemoTrainingSession Training;
    public string ControlId;
    public bool IsToggle;
    public Slider Dial;
    bool _holding;
    int _pointer = int.MinValue;
    double _renewAt;
    public bool BeginInteraction()
    {
        var net = Training != null ? Training.Controls : null;
        if (net == null || Training.Replay.Active) return false;
        if (IsToggle) return Training.Instructor ? net.InstructorActivate(ControlId) : net.Activate(ControlId);
        if (_holding) return true;
        if (!Training.TryClaimControl(ControlId, this)) return false;
        _holding = Training.Instructor ? net.InstructorBegin(ControlId) : net.Begin(ControlId);
        if (!_holding) Training.ReleaseControl(ControlId, this);
        _renewAt = Time.unscaledTimeAsDouble + .4;
        return _holding;
    }
    public void SetNormalizedValue(float value)
    {
        if (!_holding || Training == null || Training.Controls == null || Training.Replay.Active) return;
        if (Training.Instructor) Training.Controls.InstructorSetValue(ControlId, value);
        else Training.Controls.SetValue(ControlId, value);
    }
    public void EndInteraction()
    {
        if (_holding && Training != null && Training.Controls != null && !Training.Replay.Active)
        {
            if (Training.Instructor) Training.Controls.InstructorEnd(ControlId);
            else Training.Controls.End(ControlId);
        }
        Training?.ReleaseControl(ControlId, this);
        _holding = false; _pointer = int.MinValue;
    }
    void Update()
    {
        if (!_holding) return;
        if (Training == null || Training.Controls == null || Training.Replay.Active) { EndInteraction(); return; }
        if (Time.unscaledTimeAsDouble >= _renewAt)
        {
            _renewAt = Time.unscaledTimeAsDouble + .4;
            if (Training.Instructor) Training.Controls.InstructorRenew(ControlId); else Training.Controls.Renew(ControlId);
        }
    }
    public void OnPointerDown(PointerEventData e)
    {
        if (_pointer != int.MinValue && _pointer != e.pointerId) return;
        _pointer = e.pointerId;
        BeginInteraction();
        if (Dial != null) SetNormalizedValue(Dial.value);
    }
    public void OnPointerUp(PointerEventData e) { if (_pointer == e.pointerId) EndInteraction(); }
    public void OnEndDrag(PointerEventData e) { if (_pointer == e.pointerId) EndInteraction(); }
    void OnDisable() => EndInteraction();
    void OnApplicationFocus(bool focused) { if (!focused) EndInteraction(); }
}
}
