using UnityEngine;

namespace DSTA.VRNet.Training
{
    /// <summary>Rejects touch-centroid jitter while allowing slow intentional movement to accumulate.</summary>
    public sealed class TouchOrbitFilter
    {
        public float SmoothingSeconds { get; set; } = .09f;
        public float DeadbandPixels { get; set; } = 16f;
        Vector2 _filtered, _accepted;

        public void Reset(Vector2 position) => _filtered = _accepted = position;

        public Vector2 Step(Vector2 position, float deltaTime)
        {
            if (!float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(deltaTime))
                return Vector2.zero;
            float blend = 1 - Mathf.Exp(-Mathf.Max(0, deltaTime) / Mathf.Max(.001f, SmoothingSeconds));
            _filtered = Vector2.Lerp(_filtered, position, blend);
            var offset = _filtered - _accepted;
            float distance = offset.magnitude;
            if (distance <= Mathf.Max(0, DeadbandPixels)) return Vector2.zero;
            var movement = offset * ((distance - Mathf.Max(0, DeadbandPixels)) / distance);
            _accepted += movement;
            return movement;
        }
    }
}
