using NeonVoid.Combat.AI;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonVoid.Presentation
{
    /// <summary>Two independent, essential ground warnings. Never participates in damage.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AreaBossBrain))]
    public sealed class BossTelegraphVisual : MonoBehaviour
    {
        private AreaBossBrain _brain;
        private Mesh _mesh;
        private Material _material;
        private Slot _attack;
        private Slot _gimmick;
        private float _floorY;

        private sealed class Slot
        {
            public GameObject Object;
            public MeshRenderer Renderer;
            public readonly MaterialPropertyBlock Properties = new MaterialPropertyBlock();
        }

        public void Configure(float floorY) => _floorY = floorY;

        private void Awake() => _brain = GetComponent<AreaBossBrain>();

        private void OnEnable()
        {
            if (_brain == null) _brain = GetComponent<AreaBossBrain>();
            if (_brain != null) _brain.AttackResolved += OnResolved;
        }

        /// <summary>The warned shape goes off in light, over exactly the captured origin and range.</summary>
        private static void OnResolved(BossTelegraph hit)
        {
            BossPattern p = hit.Pattern;
            Color color = hit.IsGimmick ? new Color(0.86f, 0.40f, 1f) : new Color(1f, 0.46f, 0.16f);
            var at = new Vector3(hit.OriginXZ.x, 0.4f, hit.OriginXZ.y);
            if (p.Shape == BossPatternShape.Fan && !p.SafeInsideShape)
                NeonVfx.Floor(FloorEffect.Cone, at, p.RangeUnits, color, 0.45f, hit.FacingXZ, p.HalfAngleDegrees);
            else if (p.Shape == BossPatternShape.Line && !p.SafeInsideShape)
            {
                var forward = new Vector3(hit.FacingXZ.x, 0f, hit.FacingXZ.y).normalized;
                for (float d = 0.5f; d < p.RangeUnits; d += Mathf.Max(1f, p.HalfWidthUnits))
                    NeonVfx.Sparks(at + forward * d, Vector3.zero, color, 5, 7f);
            }
            else
                NeonVfx.Floor(FloorEffect.Shockwave, at, p.RangeUnits, color, 0.5f);
            NeonVfx.Sparks(at, new Vector3(hit.FacingXZ.x, 0f, hit.FacingXZ.y), color, 18, 14f);
            if (ScreenShake.Main != null) ScreenShake.Main.Kick(hit.IsGimmick ? 5f : 9f);
        }

        private void LateUpdate() => Refresh();

        /// <summary>Read only the brain's captured telegraphs, not its live position or target.</summary>
        public void Refresh()
        {
            if (!isActiveAndEnabled || _brain == null || !_brain.isActiveAndEnabled ||
                _brain.Boss == null || !_brain.Boss.IsAlive)
            {
                Hide(_attack);
                Hide(_gimmick);
                return;
            }

            if (_brain.TryGetTelegraph(out BossTelegraph attack))
                Show(ref _attack, attack, "Boss attack warning", 0.065f);
            else
                Hide(_attack);

            if (_brain.TryGetGimmickTelegraph(out BossTelegraph gimmick))
                Show(ref _gimmick, gimmick, "Boss regional warning", 0.055f);
            else
                Hide(_gimmick);
        }

        private bool EnsureResources()
        {
            if (_material != null)
                return true;
            Shader shader = Resources.Load<Shader>("NeonVoidBossTelegraph");
            if (shader == null)
            {
                Debug.LogError("Missing essential boss telegraph shader.", this);
                enabled = false;
                return false;
            }
            _material = new Material(shader) { name = "Boss floor warning (runtime)" };
            _mesh = new Mesh { name = "Boss warning quad (runtime)" };
            _mesh.vertices = new[] { new Vector3(-1,0,-1), new Vector3(-1,0,1),
                new Vector3(1,0,1), new Vector3(1,0,-1) };
            _mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            _mesh.RecalculateBounds();
            return true;
        }

        private void Show(ref Slot slot, in BossTelegraph warning, string label, float height)
        {
            if (!EnsureResources())
                return;
            if (slot == null)
            {
                // Independent world anchor: boss movement and scaling cannot drag a warning.
                var go = new GameObject(label);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, gameObject.scene);
                go.AddComponent<MeshFilter>().sharedMesh = _mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                slot = new Slot { Object = go, Renderer = renderer };
            }

            BossPattern p = warning.Pattern;
            float extent = p.Shape == BossPatternShape.Line && !p.SafeInsideShape
                ? Mathf.Sqrt(p.RangeUnits * p.RangeUnits + p.HalfWidthUnits * p.HalfWidthUnits)
                : p.RangeUnits;
            slot.Object.transform.SetPositionAndRotation(
                new Vector3(warning.OriginXZ.x, _floorY + height, warning.OriginXZ.y), Quaternion.identity);
            slot.Object.transform.localScale = new Vector3(extent, 1f, extent);
            Vector2 facing = warning.FacingXZ;
            var props = slot.Properties;
            props.SetVector("_OriginFacing", new Vector4(warning.OriginXZ.x, warning.OriginXZ.y,
                facing.x, facing.y));
            props.SetVector("_ShapeData", new Vector4((float)p.Shape, p.RangeUnits,
                p.HalfWidthUnits, p.InnerRadiusUnits));
            props.SetVector("_WarningData", new Vector4(Mathf.Cos(p.HalfAngleDegrees * Mathf.Deg2Rad),
                p.SafeInsideShape ? 1f : 0f, Mathf.Clamp01(warning.Progress), warning.IsGimmick ? 1f : 0f));
            slot.Renderer.SetPropertyBlock(props);
            slot.Renderer.enabled = true;
        }

        private static void Hide(Slot slot)
        {
            if (slot != null && slot.Renderer != null)
                slot.Renderer.enabled = false;
        }

        private void OnDisable()
        {
            if (_brain != null) _brain.AttackResolved -= OnResolved;
            Hide(_attack);
            Hide(_gimmick);
        }

        private void OnDestroy()
        {
            if (_attack != null && _attack.Object != null) Destroy(_attack.Object);
            if (_gimmick != null && _gimmick.Object != null) Destroy(_gimmick.Object);
            if (_mesh != null) Destroy(_mesh);
            if (_material != null) Destroy(_material);
        }
    }
}
