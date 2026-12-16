// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using System;
using System.Collections.Generic;
using System.Linq;
using DSTA.VRNet.Recording;
using UnityEngine;

/// <summary>Local-only ghost geometry, with recorded world-space root/head/hand poses.</summary>
public sealed class DemoReplayAvatars : MonoBehaviour
{
    sealed class Ghost { public GameObject Root; public Transform Head, Left, Right; }
    readonly Dictionary<string, Ghost> _ghosts = new();
    public Transform[] Targets { get; private set; } = Array.Empty<Transform>();
    readonly Material[] _palette = new Material[DemoTabletUI.PeopleColors.Length];
    public void Present(RecordingSample sample, double time)
    {
        if (sample?.Before == null) return;
        foreach (var ghost in _ghosts.Values) ghost.Root.SetActive(false);
        float blend = sample.AfterTime > sample.BeforeTime ? Mathf.Clamp01((float)((time - sample.BeforeTime) / (sample.AfterTime - sample.BeforeTime))) : 0;
        var actors = sample.Before.Actors ?? Array.Empty<RecordedActor>();
        for (int i = 0; i < actors.Length; i++)
        {
            var actor = actors[i];
            if (!actor.Connected || actor.Head == null || !actor.Head.Available) continue;
            if (!_ghosts.TryGetValue(actor.Id, out var ghost))
            {
                int color = i % _palette.Length;
                var material = _palette[color] ??= DemoControlBoard.CreateMaterial(DemoTabletUI.PeopleColors[color]);
                var root = new GameObject("Recorded " + actor.Name); root.transform.SetParent(transform, false);
                ghost = new Ghost { Root = root, Head = Part(material, root.transform, "Head", new Vector3(.22f,.25f,.25f)),
                    Left = Part(material, root.transform, "Left hand", new Vector3(.1f,.12f,.18f)), Right = Part(material, root.transform, "Right hand", new Vector3(.1f,.12f,.18f)) };
                _ghosts.Add(actor.Id, ghost);
            }
            ghost.Root.SetActive(true); ghost.Head.name = actor.Name;
            var after = sample.After?.Actors?.FirstOrDefault(x => x.Id == actor.Id && x.Connected);
            Apply(ghost.Root.transform, actor.Root, after?.Root, blend);
            Apply(ghost.Head, actor.Head, after?.Head, blend);
            Apply(ghost.Left, actor.LeftHand, after?.LeftHand, blend);
            Apply(ghost.Right, actor.RightHand, after?.RightHand, blend);
        }
        Targets = _ghosts.Values.Where(x => x.Root.activeSelf).Select(x => x.Head).ToArray();
    }
    static Transform Part(Material material, Transform parent, string label, Vector3 scale)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube); part.name = label; part.transform.SetParent(parent, false);
        part.transform.localScale = scale; Destroy(part.GetComponent<Collider>()); part.GetComponent<Renderer>().sharedMaterial = material;
        return part.transform;
    }
    static void Apply(Transform target, RecordedPose before, RecordedPose after, float blend)
    {
        bool visible = before != null && before.Available;
        target.gameObject.SetActive(visible); if (!visible) return;
        // Discontinuities such as teleporting are discrete; never sweep through the environment.
        bool interpolate = after != null && after.Available && Vector3.Distance(before.Position, after.Position) < 3;
        target.SetPositionAndRotation(interpolate ? Vector3.Lerp(before.Position, after.Position, blend) : before.Position,
            interpolate ? Quaternion.Slerp(before.Rotation, after.Rotation, blend) : before.Rotation);
    }
    public void Clear()
    {
        foreach (var ghost in _ghosts.Values) if (ghost.Root != null) Destroy(ghost.Root);
        _ghosts.Clear(); Targets = Array.Empty<Transform>();
    }
    void OnDestroy()
    {
        Clear();
        foreach (var material in _palette) if (material != null) Destroy(material);
    }
}
}
