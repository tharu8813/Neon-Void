using UnityEngine;
using UnityEngine.Rendering;

namespace NeonVoid.Presentation
{
    /// <summary>
    /// What is under the floor: a slow data lattice where the camera used to show flat black.
    /// One quad that follows the camera, no collider, tinted by the place being shown.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class NeonBackdrop : MonoBehaviour
    {
        private const float DepthBelowFloorUnits = 9f;
        private const float HalfSizeUnits = 46f;
        private static readonly int TintId = Shader.PropertyToID("_Tint");
        private static readonly int DriftId = Shader.PropertyToID("_Drift");
        private static readonly int MotionId = Shader.PropertyToID("_Motion");

        /// <summary>The deck's own colour while the player is in the hub or on the motherboard.</summary>
        public static readonly Color DeckTint = new Color(0.16f, 0.46f, 0.72f);

        private static Color _tint = DeckTint;
        private Color _shown = DeckTint;
        private Transform _quad;
        private Mesh _mesh;
        private Material _material;

        public static void AttachTo(Camera camera)
        {
            if (camera != null && camera.GetComponent<NeonBackdrop>() == null)
                camera.gameObject.AddComponent<NeonBackdrop>();
        }

        public static void SetTint(Color tint) => _tint = tint;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlaySession() => _tint = DeckTint;

        private void Awake()
        {
            Shader shader = Resources.Load<Shader>("NeonVoidBackdrop");
            if (shader == null)
            {
                Debug.LogError("Missing backdrop shader.", this);
                enabled = false;
                return;
            }
            _material = new Material(shader) { name = "Neon backdrop (runtime)" };
            _mesh = new Mesh { name = "Neon backdrop quad (runtime)" };
            const float s = HalfSizeUnits;
            _mesh.vertices = new[] { new Vector3(-s, 0, -s), new Vector3(-s, 0, s), new Vector3(s, 0, s), new Vector3(s, 0, -s) };
            _mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            _mesh.RecalculateBounds();
            var host = new GameObject("Neon backdrop");
            // Not a child of the camera: it lies flat whatever the camera's pitch.
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(host, gameObject.scene);
            _quad = host.transform;
            host.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = host.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        // After the follow camera's own LateUpdate the quad is at most one frame behind, which a
        // 92-unit quad hides; rendering order does not depend on it.
        private void LateUpdate()
        {
            if (_quad == null) return;
            Vector3 forward = transform.forward;
            float floor = -DepthBelowFloorUnits;
            float t = forward.y < -0.01f ? (floor - transform.position.y) / forward.y : 0f;
            Vector3 at = transform.position + forward * t;
            _quad.position = new Vector3(at.x, floor, at.z);
            _shown = Color.Lerp(_shown, _tint, 1f - Mathf.Exp(-2.5f * Time.unscaledDeltaTime));
            _material.SetColor(TintId, _shown);
            // The lattice slides at a third of the camera's speed, which is what gives an
            // orthographic view its only sense of depth.
            _material.SetVector(DriftId, new Vector4(transform.position.x, transform.position.z, 0f, 0f) * 0.34f);
            _material.SetFloat(MotionId, PresentationOptions.ReducedMotion ? 0f : 1f);
        }

        private void OnEnable() { if (_quad != null) _quad.gameObject.SetActive(true); }
        private void OnDisable() { if (_quad != null) _quad.gameObject.SetActive(false); }

        private void OnDestroy()
        {
            if (_quad != null) Destroy(_quad.gameObject);
            if (_mesh != null) Destroy(_mesh);
            if (_material != null) Destroy(_material);
        }
    }
}
