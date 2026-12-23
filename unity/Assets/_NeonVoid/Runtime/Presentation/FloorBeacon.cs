using UnityEngine;
using UnityEngine.Rendering;

namespace NeonVoid.Presentation
{
    /// <summary>
    /// A place you walk to, drawn so it reads from a top-down camera: a console block, a floor
    /// ring at exactly the radius that counts, a rotating emblem, and an optional progress arc.
    /// Used by the hub terminals and the motherboard's hardware portals, which were both empty
    /// transforms before - positions with nothing drawn. Presentation only: the caller decides
    /// the state from the rules each frame.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FloorBeacon : MonoBehaviour
    {
        private const int RingSegments = 64;
        private const int ArcSegments = 48;

        private static Material _sharedMaterial;
        private static int _users;

        private Color _color = Color.white;
        private float _radius = 2.5f;
        private LineRenderer _ring, _emblem, _core, _arc;
        private GameObject _console;
        private MaterialPropertyBlock _block;
        private Renderer _consoleRenderer;
        private float _time;
        private bool _acquired;
        private NeonModelAnimator _hologram;
        private bool _wasHighlighted;

        public bool Highlighted { get; private set; }
        public bool Disabled { get; private set; }
        public float Progress { get; private set; }

        public void Configure(Color color, int emblemSides, float radius, float consoleSize = 1.3f)
        {
            _color = color;
            _radius = radius;
            Build(Mathf.Max(3, emblemSides), consoleSize);
            DrawCircle(_ring, _radius, 0.04f);
        }

        /// <summary>Floats a model over the console, so a place is recognised by shape and not only by ring colour.</summary>
        public void ShowHologram(ModelSpec spec, float scale, float heightUnits = 1.35f)
        {
            if (_hologram == null)
            {
                var host = new GameObject("Hologram");
                host.transform.SetParent(transform, false);
                host.transform.localPosition = new Vector3(0f, heightUnits, 0f);
                _hologram = NeonModelAnimator.Attach(host, spec, scale, 0f, hologram: true);
            }
            NeonVfx.AddGlow(transform, _radius * 0.95f, _color);
        }

        /// <summary>Called every frame by whoever knows the rules.</summary>
        public void SetState(bool highlighted, bool disabled, float progress)
        {
            Highlighted = highlighted && !disabled;
            Disabled = disabled;
            Progress = Mathf.Clamp01(progress);
        }

        private void Build(int sides, float consoleSize)
        {
            if (_console == null)
            {
                _console = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _console.name = "Console";
                CombatSurfaceVisual.RemovePrimitiveCollider(_console);
                _console.transform.SetParent(transform, false);
                _consoleRenderer = _console.GetComponent<MeshRenderer>();
                var consoleMaterial = Resources.Load<Material>("NV_Wall");
                if (consoleMaterial != null) _consoleRenderer.sharedMaterial = consoleMaterial;
                _consoleRenderer.shadowCastingMode = ShadowCastingMode.Off;
                _block = new MaterialPropertyBlock();
            }
            _console.transform.localPosition = new Vector3(0f, 0.3f, 0f);
            _console.transform.localScale = new Vector3(consoleSize, 0.6f, consoleSize);

            if (_ring != null)
            {
                _emblem.positionCount = sides;
                return;
            }

            Material material = Acquire();
            if (material == null)
                return;
            _ring = Line("Reach ring", material, RingSegments, true);
            _core = Line("Core ring", material, 40, true);
            DrawCircle(_core, consoleSize * 0.8f, 0.62f);
            _emblem = Line("Emblem", material, sides, true);
            _arc = Line("Progress arc", material, ArcSegments + 1, false);
        }

        private LineRenderer Line(string label, Material material, int count, bool loop)
        {
            var child = new GameObject(label);
            child.transform.SetParent(transform, false);
            child.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            LineRenderer line = child.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.sharedMaterial = material;
            line.positionCount = count;
            line.loop = loop;
            line.alignment = LineAlignment.TransformZ;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            // A new line is a unit wide and white. Nothing shows until its first state is drawn.
            line.widthMultiplier = 0f;
            return line;
        }

        /// <summary>The child is rotated so its local XY lies on the floor; -z is up.</summary>
        private static void DrawCircle(LineRenderer line, float radius, float height)
        {
            if (line == null) return;
            int n = line.positionCount;
            for (int i = 0; i < n; ++i)
            {
                float a = i / (float)n * Mathf.PI * 2f;
                line.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, -height));
            }
        }

        private void LateUpdate()
        {
            bool reduced = PresentationOptions.ReducedMotion;
            _time += reduced ? 0f : Time.unscaledDeltaTime;

            Color tint = Disabled ? Color.Lerp(_color, new Color(0.35f, 0.38f, 0.45f), 0.75f) : _color;
            if (_consoleRenderer != null)
            {
                Color body = Color.Lerp(new Color(0.05f, 0.08f, 0.14f), tint, Disabled ? 0.12f : 0.3f);
                _block.SetColor("_BaseColor", body);
                _block.SetColor("_Color", body);
                _consoleRenderer.SetPropertyBlock(_block);
            }
            if (_hologram != null)
                _hologram.SetGlow(Disabled ? new Color(0.30f, 0.33f, 0.40f) : Highlighted ? new Color(1.35f, 1.35f, 1.35f) : Color.white);
            if (Highlighted && !_wasHighlighted)
                NeonVfx.Floor(FloorEffect.Shockwave, transform.position, _radius * 1.15f, tint * 0.8f, 0.45f);
            _wasHighlighted = Highlighted;
            if (_ring == null)
                return;

            float pulse = 0.5f + 0.5f * Mathf.Sin(_time * (Highlighted ? 6f : 2.2f));
            Color ring = tint;
            ring.a = Disabled ? 0.18f : Highlighted ? 0.85f + 0.15f * pulse : 0.3f + 0.15f * pulse;
            Set(_ring, ring, Highlighted ? 0.16f : 0.08f);

            Color core = tint;
            core.a = Disabled ? 0.35f : Highlighted ? 1f : 0.7f;
            Set(_core, core, 0.09f);

            int sides = _emblem.positionCount;
            float spin = Disabled ? 0f : _time * (Highlighted ? 1.6f : 0.5f);
            float r = 0.62f + (Highlighted ? 0.08f * pulse : 0f);
            for (int i = 0; i < sides; ++i)
            {
                float a = spin + i / (float)sides * Mathf.PI * 2f;
                _emblem.SetPosition(i, new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, -0.64f));
            }
            Set(_emblem, Color.Lerp(tint, Color.white, Highlighted ? 0.35f * pulse : 0f), 0.11f);

            // Progress: a bright arc swept clockwise from the top of the ring.
            _arc.enabled = Progress > 0f && !Disabled;
            if (_arc.enabled)
            {
                float rr = _radius + 0.25f;
                for (int i = 0; i <= ArcSegments; ++i)
                {
                    float a = Mathf.PI * 0.5f - (i / (float)ArcSegments) * Progress * Mathf.PI * 2f;
                    _arc.SetPosition(i, new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, -0.06f));
                }
                Set(_arc, Color.Lerp(tint, Color.white, 0.5f), 0.22f);
            }
        }

        private static void Set(LineRenderer line, Color color, float width)
        {
            line.startColor = color;
            line.endColor = color;
            line.widthMultiplier = width;
        }

        private Material Acquire()
        {
            _acquired = true;
            _users++;
            if (_sharedMaterial != null)
                return _sharedMaterial;
            Shader shader = Resources.Load<Shader>("NeonVoidCombatCue");
            if (shader == null)
            {
                Debug.LogError("Missing NeonVoidCombatCue shader; floor beacons have no rings.");
                return null;
            }
            _sharedMaterial = new Material(shader) { name = "Floor beacon rings (runtime)" };
            return _sharedMaterial;
        }

        private void OnDestroy()
        {
            NeonVfx.RemoveGlow(transform);
            if (!_acquired)
                return;
            if (--_users <= 0 && _sharedMaterial != null)
            {
                Destroy(_sharedMaterial);
                _sharedMaterial = null;
                _users = 0;
            }
        }
    }
}
