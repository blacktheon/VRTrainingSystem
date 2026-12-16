// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using System;
using DSTA.VRNet.Training;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

/// <summary>Desktop form and controller-operated headset keyboard. No headset vendor SDK required.</summary>
public sealed class DemoLobbyPanel : MonoBehaviour
{
    public DemoTrainingSession Training;
    Canvas _canvas;
    InputField _name;
    Button _role, _ready;
    Text _heading, _status, _keyboard;
    TrainingLobby _room;
    int _choice, _key;
    bool _held, _xr;
    double _refresh;
    const string Keys = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 -";
    void Update()
    {
        var room = Training != null ? Training.Lobby : null;
        bool xr = XRSettings.isDeviceActive;
        if (room == null || !room.IsSpawned || room.Phase == LobbyPhase.Inactive ||
            !room.TryGet(room.NetworkManager.LocalClientId, out var me) || room.CanParticipate(me.ClientId))
        {
            if (_canvas) _canvas.enabled = false;
            return;
        }
        if (!_canvas || room != _room || xr != _xr)
        {
            if (_canvas) Destroy(_canvas.gameObject);
            _room = room;
            _xr = xr;
            _choice = Math.Max(0, me.Role);
            Build(me.Name);
        }
        _canvas.enabled = true;
        if (xr)
        {
            var eye = Camera.main;
            if (eye != null)
            {
                var t = eye.transform;
                _canvas.transform.SetPositionAndRotation(t.position + t.forward * 1.15f, t.rotation);
            }
            Controller();
        }
        if (Time.unscaledTimeAsDouble < _refresh) return;
        _refresh = Time.unscaledTimeAsDouble + .1;
        _heading.text = "TRAINING LOBBY   /   " + room.Scenario;
        _role.GetComponentInChildren<Text>().text = "Role   ·   " + room.RoleAt(_choice) + "   ›";
        _ready.GetComponentInChildren<Text>().text = me.Ready ? "Edit details" : "Ready";
        _role.interactable = _name.interactable = !me.Ready;
        _status.text = me.Ready ? me.Name + "   ·   " + room.RoleAt(me.Role) + "   ·   Waiting for instructor" :
            string.IsNullOrEmpty(room.LastRejection) ? "Enter your name and choose an available role." : room.LastRejection;
        if (xr) _keyboard.text = me.Ready ? "Press the right stick to change your details." :
            "Letter   ‹   " + Keys[_key] + "   ›      Right stick selects · A adds · B deletes\nX changes role · Click right stick to confirm";
    }

    void Build(string name)
    {
        _canvas = DemoTrainingUI.Canvas("Trainee lobby");
        _canvas.sortingOrder = 40;
        if (_xr)
        {
            _canvas.renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)_canvas.transform;
            rect.sizeDelta = new Vector2(620, 400);
            rect.localScale = Vector3.one * .00125f;
        }
        var p = DemoTrainingUI.Rect(_canvas.transform, "Choose role", 0, 0, 620, _xr ? 392 : 272);
        p.anchorMin = p.anchorMax = p.pivot = new Vector2(.5f,.5f);
        DemoTrainingUI.Image(p, DemoTrainingUI.Background);
        _heading = DemoTrainingUI.Text(p, "", 24, 20, 572, 46, 22);
        _name = DemoTrainingUI.Input(p, name, 24, 72, 572, 46);
        _name.characterLimit = 20;
        _role = DemoTrainingUI.Button(p,"Role",24,136,324,52,NextRole);
        _ready = DemoTrainingUI.Button(p,"Ready",360,136,236,52,Submit);
        _status = DemoTrainingUI.Text(p, "", 24, 210, 572, 58, 18);
        if (_xr) _keyboard = DemoTrainingUI.Text(p, "", 24, 273, 572, 108, 21);
    }
    void NextRole()
    {
        int count = _room.RoleCount;
        for (int i = 0; i < count; i++)
        {
            _choice = (_choice + 1) % count;
            bool taken = false;
            for (int j = 0; j < _room.MemberCount; j++)
            {
                var other = _room.MemberAt(j);
                if (other.Role == _choice && other.ClientId != _room.NetworkManager.LocalClientId) taken = true;
            }
            if (!taken) break;
        }
        _refresh = 0;
    }
    void Submit()
    {
        if (_room != null) _room.Submit(_name.text, _choice, !_room.IsReady(_room.NetworkManager.LocalClientId));
    }
    void Controller()
    {
        var hand = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        hand.TryGetFeatureValue(CommonUsages.primaryButton, out bool add);
        hand.TryGetFeatureValue(CommonUsages.secondaryButton, out bool delete);
        hand.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out bool confirm);
        hand.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 stick);
        InputDevices.GetDeviceAtXRNode(XRNode.LeftHand).TryGetFeatureValue(CommonUsages.primaryButton, out bool role);
        bool pressed = add || delete || confirm || role || Mathf.Abs(stick.x) > .65f;
        if (pressed && !_held)
        {
            if (confirm) Submit();
            else if (!_room.IsReady(_room.NetworkManager.LocalClientId))
            {
                if (role) NextRole();
                else if (add && _name.text.Length < _name.characterLimit) _name.text += Keys[_key];
                else if (delete && _name.text.Length > 0) _name.text = _name.text.Substring(0, _name.text.Length-1);
                else if (Mathf.Abs(stick.x) > .65f) _key = (_key + (stick.x > 0 ? 1 : -1) + Keys.Length) % Keys.Length;
            }
            _refresh = 0;
        }
        _held = pressed;
    }
    void OnDestroy() { if (_canvas) Destroy(_canvas.gameObject); }
}
}
