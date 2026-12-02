// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>Minimal SDK-neutral controller example. Hold an index trigger within 25cm of a control.</summary>
public sealed class DemoControlInteractor : MonoBehaviour
{
    public DemoTrainingSession Training;
    public DemoControlBoard Board;
    public Transform LeftHand, RightHand;
    readonly List<InputDevice> _devices = new();
    readonly Hand _left = new(), _right = new();
    sealed class Hand { public bool Pressed; public DemoControlPointer Grab; public Vector3 Start; public float Value; }
    void Update()
    {
        if (Training == null || Training.Controls == null || Board == null) { Release(_left); Release(_right); return; }
        Tick(LeftHand, XRNode.LeftHand, _left); Tick(RightHand, XRNode.RightHand, _right);
    }
    void Tick(Transform anchor, XRNode node, Hand hand)
    {
        if (anchor == null) { Release(hand); return; }
        var device = InputDevices.GetDeviceAtXRNode(node);
        bool pressed = device.isValid && device.TryGetFeatureValue(CommonUsages.triggerButton, out bool value) && value;
        if (pressed && !hand.Pressed)
        {
            string nearest = null; float distance = .25f;
            foreach (var id in DemoControlBoard.Ids)
            {
                float next = Vector3.Distance(anchor.position, Board.ControlPosition(id));
                if (next < distance) { nearest = id; distance = next; }
            }
            if (nearest != null)
            {
                var adapter = gameObject.AddComponent<DemoControlPointer>(); adapter.Training = Training; adapter.ControlId = nearest; adapter.IsToggle = nearest == "toggle";
                if (adapter.BeginInteraction())
                {
                    hand.Grab = adapter; hand.Start = anchor.position;
                    hand.Value = Training.Controls.TryGetState(nearest, out var initial) ? initial.Value : 0;
                }
                else Destroy(adapter);
            }
        }
        if (pressed && hand.Grab != null && hand.Grab.ControlId == "dial")
            hand.Grab.SetNormalizedValue(Mathf.Clamp01(hand.Value + Vector3.Dot(anchor.position - hand.Start, Board.transform.right) * 2));
        if (!pressed && hand.Pressed) Release(hand);
        hand.Pressed = pressed;
    }
    static void Release(Hand hand)
    {
        if (hand.Grab != null) { hand.Grab.EndInteraction(); Destroy(hand.Grab); hand.Grab = null; }
        hand.Pressed = false;
    }
    void OnDisable() { Release(_left); Release(_right); }
}
}
