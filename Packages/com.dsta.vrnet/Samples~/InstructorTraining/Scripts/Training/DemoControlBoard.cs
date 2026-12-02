// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using System;
using System.Collections.Generic;
using System.Linq;
using DSTA.VRNet.Training;
using UnityEngine;

/// <summary>A small presentation example, not a dependency of the shared control authority.</summary>
public sealed class DemoControlBoard : MonoBehaviour
{
    public DemoTrainingSession Training;
    public Material VisualMaterial;
    public static readonly string[] Ids = { "button", "toggle", "dial" };
    public static readonly string[] Labels = { "BUTTON", "SWITCH", "DIAL" };
    readonly Dictionary<string, Transform> _parts = new();
    readonly List<Material> _materials = new();
    TextMesh _feedback;
    int _revision = -1;
    string _highlight;
    double _highlightUntil;
    public Vector3 ControlPosition(string id) => _parts.TryGetValue(id, out var part) ? part.position : transform.position;

    void Start()
    {
        if (Training == null) Training = FindFirstObjectByType<DemoTrainingSession>();
        var baseObject = Part("Control desk", PrimitiveType.Cube, new Vector3(0, -.16f, .08f), new Vector3(1.65f,.12f,.5f), new Color(.08f,.13f,.2f));
        for (int i = 0; i < Ids.Length; i++)
        {
            var part = Part(Ids[i], i == 2 ? PrimitiveType.Cylinder : PrimitiveType.Cube,
                new Vector3((i - 1) * .52f, 0, 0), i == 2 ? new Vector3(.19f,.035f,.19f) : new Vector3(.24f,.07f,.22f), new Color(.15f,.55f,.7f));
            if (i == 2) part.localRotation = Quaternion.Euler(90, 0, 0);
            _parts[Ids[i]] = part;
            Label(Labels[i], new Vector3((i - 1) * .52f, .2f, 0), .025f);
        }
        _feedback = Label("Shared controls", new Vector3(0, .45f, 0), .025f);
    }
    Transform Part(string label, PrimitiveType shape, Vector3 position, Vector3 scale, Color color)
    {
        var obj = GameObject.CreatePrimitive(shape); obj.name = label; obj.transform.SetParent(transform, false);
        obj.transform.localPosition = position; obj.transform.localScale = scale;
        var material = CreateMaterial(color, VisualMaterial); _materials.Add(material); obj.GetComponent<Renderer>().sharedMaterial = material;
        return obj.transform;
    }
    TextMesh Label(string value, Vector3 position, float scale)
    {
        var obj = new GameObject(value); obj.transform.SetParent(transform, false); obj.transform.localPosition = position;
        var text = obj.AddComponent<TextMesh>(); text.text = value; text.characterSize = scale; text.fontSize = 48;
        text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center; text.color = Color.white;
        return text;
    }
    void Update()
    {
        if (Training == null) return;
        bool replay = Training.Replay != null && Training.Replay.Active;
        var state = replay ? Training.Replay.Room?.Controls : Training.Controls != null ? Training.Controls.CaptureState() : null;
        if (Training.Instructor && !replay && Training.OperationRevision != _revision)
        {
            _revision = Training.OperationRevision;
            var op = Training.Operations.LastOrDefault(); _highlight = op?.TargetId; _highlightUntil = Time.unscaledTimeAsDouble + 1.2;
            if (_feedback != null) _feedback.text = op == null ? "Shared controls" : op.ActorName + " · " + op.Label + " · " + op.Phase;
        }
        if (_feedback != null) _feedback.gameObject.SetActive(Training.Instructor && !replay);
        foreach (var pair in _parts)
        {
            var value = state?.FirstOrDefault(x => x.Id == pair.Key) ?? default;
            var color = value.Held ? new Color(.3f,.95f,.6f) : Color.Lerp(new Color(.15f,.35f,.48f), new Color(.2f,.7f,1f), value.Value);
            if (Training.Instructor && !replay && _highlight == pair.Key && Time.unscaledTimeAsDouble < _highlightUntil) color = new Color(1f,.65f,.15f);
            pair.Value.GetComponent<Renderer>().sharedMaterial.color = color;
            if (pair.Key == "button") pair.Value.localPosition = new Vector3(-.52f, value.Value > .5f ? -.035f : 0, 0);
            if (pair.Key == "toggle") pair.Value.localRotation = Quaternion.Euler(value.Value > .5f ? -25 : 25, 0, 0);
            if (pair.Key == "dial") pair.Value.localRotation = Quaternion.Euler(90, 0, value.Value * 270);
        }
    }
    public static Material CreateMaterial(Color color, Material template = null)
    {
        if (template != null) return new Material(template) { color = color };
        var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default");
        return new Material(shader) { color = color };
    }
    void OnDestroy() { foreach (var material in _materials) if (material != null) Destroy(material); }
}
}
