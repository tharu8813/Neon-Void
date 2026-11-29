using UnityEngine;
using UnityEngine.Rendering;

namespace NeonVoid.Missions
{
    /// <summary>
    /// Essential, non-colliding floor marker. The simulation owns timing and radius;
    /// this component only presents them. No optional particles, lights or quality switches.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class AreaHazardVisual : MonoBehaviour
    {
        private static readonly int PhaseId = Shader.PropertyToID("_HazardPhase");
        private static readonly int ProgressId = Shader.PropertyToID("_HazardProgress");
        private Mesh _mesh;
        private Material _material;
        private MeshRenderer _renderer;

        public const float FloorOffset = 0.045f;

        public void Configure(float radius)
        {
            _renderer = GetComponent<MeshRenderer>();
            _renderer.enabled = false;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            if (radius <= 0f)
                return;

            if (_material == null)
            {
                // Explicit Resources reference ensures the shader is included in player builds.
                Shader shader = Resources.Load<Shader>("NeonVoidHazardUnlit");
                if (shader == null)
                {
                    Debug.LogError("Missing essential hazard overlay shader.", this);
                    return;
                }

                _material = new Material(shader) { name = "Hazard phase marker (runtime)" };
                _renderer.sharedMaterial = _material;
            }

            if (_mesh == null)
            {
                _mesh = new Mesh { name = "Hazard floor quad (runtime)" };
                GetComponent<MeshFilter>().sharedMesh = _mesh;
            }

            _mesh.Clear();
            _mesh.vertices = new[]
            {
                new Vector3(-radius, FloorOffset, -radius),
                new Vector3(-radius, FloorOffset, radius),
                new Vector3(radius, FloorOffset, radius),
                new Vector3(radius, FloorOffset, -radius),
            };
            _mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            _mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            _mesh.RecalculateBounds();
        }

        public void Sync(AreaHazardPhase phase, float progress)
        {
            if (_renderer == null || _material == null || _mesh == null)
                return;

            bool visible = phase != AreaHazardPhase.Resting && isActiveAndEnabled;
            _renderer.enabled = visible;
            if (!visible)
                return;

            _material.SetFloat(PhaseId, (float)phase);
            _material.SetFloat(ProgressId, Mathf.Clamp01(progress));
        }

        private void OnDisable()
        {
            if (_renderer != null)
                _renderer.enabled = false;
        }

        private void OnDestroy()
        {
            if (_mesh != null)
                Destroy(_mesh);
            if (_material != null)
                Destroy(_material);
        }
    }
}
