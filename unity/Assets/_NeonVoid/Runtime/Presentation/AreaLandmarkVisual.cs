using NeonVoid.Missions.Generation;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonVoid.Presentation
{
    /// <summary>One combined renderer on the area root's child, with owned runtime assets.</summary>
    [DisallowMultipleComponent]
    public sealed class AreaLandmarkVisual : MonoBehaviour
    {
        private Mesh _mesh;
        private Material _material;
        private GameObject _host;
        private MeshRenderer _renderer;
        public int LandmarkCount { get; private set; }
        public Mesh Mesh => _mesh;
        public Material Material => _material;

        public void Configure(AreaLayout layout, Vector3 origin, float wallHeight)
        {
            if (_host != null) return;
            var cells = AreaLandmarkMesh.SelectCells(layout.Grid);
            if (cells.Count == 0) return;
            Shader shader = Resources.Load<Shader>("NeonVoidLandmarks");
            if (shader == null)
            {
                Debug.LogError("Missing landmark shader.", this);
                return;
            }

            _mesh = AreaLandmarkMesh.Build(layout, wallHeight, cells);
            _material = new Material(shader) { name = "Hardware landmark material (runtime)" };
            _host = new GameObject("Hardware wall landmarks");
            _host.transform.SetParent(transform, false);
            _host.transform.position = origin;
            _host.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = _host.AddComponent<MeshRenderer>();
            _renderer=renderer;
            _renderer.enabled=PresentationOptions.Landmarks;
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            LandmarkCount = cells.Count;
        }

        private void LateUpdate()
        {
            if(_renderer!=null && _renderer.enabled!=PresentationOptions.Landmarks)
                _renderer.enabled=PresentationOptions.Landmarks;
        }

        private void OnDestroy()
        {
            if (_host != null) Destroy(_host);
            if (_mesh != null) Destroy(_mesh);
            if (_material != null) Destroy(_material);
        }
    }
}
