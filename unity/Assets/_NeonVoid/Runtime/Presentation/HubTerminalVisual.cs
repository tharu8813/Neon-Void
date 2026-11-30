using NeonVoid.Missions;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonVoid.Presentation
{
    /// <summary>
    /// What a hub terminal looks like: a console block, a rotating neon emblem on top, and a
    /// floor ring at exactly the reach radius, which brightens while the player can use it.
    /// <para>
    /// Before this the four terminals were empty transforms - positions with nothing drawn -
    /// so the only way to find one was to walk around until the prompt appeared. The camera
    /// looks straight down, so everything that has to be read is drawn flat on the floor.
    /// Presentation only: reach is still <see cref="HubRuntime.IsInReach"/>.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HubTerminalVisual : MonoBehaviour
    {
        private const int RingSegments = 64;

        private static Material _sharedMaterial;
        private static int _users;

        private HubRuntime _hub;
        private HubTerminalKind _kind;
        private float _reach;
        private LineRenderer _ring, _emblem, _core;
        private GameObject _console;
        private float _time;

        /// <summary>Whether the reach ring is drawn as in reach this frame. Read by tests.</summary>
        public bool ShowingInReach { get; private set; }

        public HubTerminalKind Kind => _kind;

        public static Color ColorOf(HubTerminalKind kind)
        {
            switch (kind)
            {
                case HubTerminalKind.Mission: return new Color(0.49f, 0.92f, 1f);
                case HubTerminalKind.Growth: return new Color(0.43f, 1f, 0.63f);
                case HubTerminalKind.Database: return new Color(0.75f, 0.55f, 1f);
                case HubTerminalKind.Skills: return new Color(1f, 0.83f, 0.48f);
                default: return Color.white;
            }
        }

        /// <summary>Short glyph drawn as the emblem's side count, so the four read differently in silhouette.</summary>
        private static int SidesOf(HubTerminalKind kind)
        {
            switch (kind)
            {
                case HubTerminalKind.Mission: return 3;
                case HubTerminalKind.Growth: return 4;
                case HubTerminalKind.Database: return 6;
                default: return 5;
            }
        }

        public void Configure(HubRuntime hub, HubTerminalKind kind, float reach)
        {
            _hub = hub;
            _kind = kind;
            _reach = reach;
            Build();
        }

        private void Build()
        {
            if (_ring != null)
            {
                DrawCircle(_ring, _reach, 0.04f);
                return;
            }

            Material material = Acquire();
            Color color = ColorOf(_kind);

            _console = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _console.name = "Console";
            Object.Destroy(_console.GetComponent<Collider>());
            _console.transform.SetParent(transform, false);
            _console.transform.localPosition = new Vector3(0f, 0.3f, 0f);
            _console.transform.localScale = new Vector3(1.3f, 0.6f, 1.3f);
            var renderer = _console.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            var block = new MaterialPropertyBlock();
            Color body = Color.Lerp(new Color(0.05f, 0.08f, 0.14f), color, 0.25f);
            block.SetColor("_BaseColor", body);
            block.SetColor("_Color", body);
            renderer.SetPropertyBlock(block);

            if (material == null)
                return;

            _ring = Line("Reach ring", material, RingSegments, loop: true);
            DrawCircle(_ring, _reach, 0.04f);

            _core = Line("Core ring", material, 40, loop: true);
            DrawCircle(_core, 1.05f, 0.62f);

            _emblem = Line("Emblem", material, SidesOf(_kind), loop: true);
        }

        private LineRenderer Line(string label, Material material, int count, bool loop)
        {
            var child = new GameObject(label);
            child.transform.SetParent(transform, false);
            LineRenderer line = child.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.sharedMaterial = material;
            line.positionCount = count;
            line.loop = loop;
            line.alignment = LineAlignment.TransformZ;
            child.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        /// <summary>Points in the line's local plane; the child is rotated so local XY lies on the floor.</summary>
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
            if (_ring == null)
                return;

            bool reduced = PresentationOptions.ReducedMotion;
            _time += reduced ? 0f : Time.deltaTime;

            bool inReach = _hub != null && _hub.IsInReach(_kind) &&
                           _hub.Flow != null && _hub.Flow.Phase == MissionFlowPhase.Hub;
            ShowingInReach = inReach;

            Color color = ColorOf(_kind);
            float pulse = 0.5f + 0.5f * Mathf.Sin(_time * (inReach ? 6f : 2.2f));

            Color ring = color;
            ring.a = inReach ? 0.85f + 0.15f * pulse : 0.28f + 0.14f * pulse;
            SetColor(_ring, ring, inReach ? 0.16f : 0.08f);

            Color core = color;
            core.a = inReach ? 1f : 0.65f;
            SetColor(_core, core, 0.09f);

            int sides = _emblem.positionCount;
            float spin = _time * (inReach ? 1.6f : 0.5f);
            float r = 0.62f + (inReach ? 0.08f * pulse : 0f);
            for (int i = 0; i < sides; ++i)
            {
                float a = spin + i / (float)sides * Mathf.PI * 2f;
                _emblem.SetPosition(i, new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, -0.64f));
            }
            Color emblem = Color.Lerp(color, Color.white, inReach ? 0.35f * pulse : 0f);
            SetColor(_emblem, emblem, 0.11f);
        }

        private static void SetColor(LineRenderer line, Color color, float width)
        {
            line.startColor = color;
            line.endColor = color;
            line.widthMultiplier = width;
        }

        private static Material Acquire()
        {
            _users++;
            if (_sharedMaterial != null)
                return _sharedMaterial;
            Shader shader = Resources.Load<Shader>("NeonVoidCombatCue");
            if (shader == null)
            {
                Debug.LogError("Missing NeonVoidCombatCue shader; hub terminals have no floor rings.");
                return null;
            }
            _sharedMaterial = new Material(shader) { name = "Hub terminal rings (runtime)" };
            return _sharedMaterial;
        }

        private void OnDestroy()
        {
            if (_ring == null && _console == null)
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
