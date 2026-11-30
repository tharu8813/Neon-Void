using System.Collections.Generic;
using NeonVoid.Combat;
using NeonVoid.Combat.Projectiles;
using NeonVoid.Player;
using NeonVoid.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace NeonVoid.UI
{
    /// <summary>What the custom cursor draws.</summary>
    public enum NeonCursorMode
    {
        Hidden = 0,

        /// <summary>A neon arrow, over menus and the title.</summary>
        Menu = 1,

        /// <summary>The Python reference's combat reticle: rotating arcs, ticks, hit marker.</summary>
        Aim = 2,
    }

    /// <summary>Tells the cursor whether the player is looking at a menu or aiming.</summary>
    public interface INeonCursorModeSource
    {
        NeonCursorMode CursorMode { get; }
    }

    /// <summary>
    /// The custom cursor, ported from the Python reference (view.py <c>draw_cursor</c>): the
    /// OS cursor is hidden and a reticle is drawn in its place, turning red over an enemy,
    /// spreading with fire and dashes, and flashing a hit marker when a shot lands.
    /// <para>
    /// Drawn with UI Toolkit's vector API on the scene's UIDocument, so it scales with the
    /// panel and sits above every HUD screen. Presentation only: it reads the pointer and
    /// resolved hits, and the aim the simulation uses is still the input router's ray.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NeonCursor : MonoBehaviour
    {
        [Tooltip("The document to draw on. The one on this object when left empty.")]
        [SerializeField] private UIDocument document;

        [Tooltip("Decides aim vs menu. A component on this object implementing INeonCursorModeSource when empty; menu otherwise.")]
        [SerializeField] private MonoBehaviour modeSource;

        [Tooltip("The vaccine whose hits flash the marker. Found from the player driver when empty.")]
        [SerializeField] private CombatActor player;

        private CursorElement _element;
        private INeonCursorModeSource _source;
        private PlayerSimulationDriver _driver;
        private AutoAttacker _attacker;
        private readonly Collider[] _overlap = new Collider[8];

        /// <summary>What was drawn last frame. Read by tests.</summary>
        public NeonCursorMode Mode => _element != null ? _element.Mode : NeonCursorMode.Hidden;

        /// <summary>Whether the reticle is red because an enemy is under it.</summary>
        public bool Hot => _element != null && _element.Hot;

        private void OnEnable()
        {
            if (document == null)
                document = GetComponent<UIDocument>();
            _source = modeSource as INeonCursorModeSource ?? GetComponent<INeonCursorModeSource>();

            _driver = FindFirstObjectByType<PlayerSimulationDriver>();
            if (player == null && _driver != null)
                player = _driver.GetComponent<CombatActor>();
            if (player != null)
            {
                player.HitLanded += OnHit;
                _attacker = player.GetComponent<AutoAttacker>();
            }
            if (_driver != null) _driver.DashStarted += OnDash;
            if (_attacker != null) _attacker.ShotFired += OnShot;
        }

        private void OnDisable()
        {
            if (player != null) player.HitLanded -= OnHit;
            if (_driver != null) _driver.DashStarted -= OnDash;
            if (_attacker != null) _attacker.ShotFired -= OnShot;
            _element?.RemoveFromHierarchy();
            _element = null;
            UnityEngine.Cursor.visible = true;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
                UnityEngine.Cursor.visible = true;
        }

        private void OnHit(HitReport hit)
        {
            if (hit.Landed && _element != null) _element.HitTimer = 0.17f;
        }

        private void OnDash(PlayerMotionState state)
        {
            if (_element != null) _element.DashTimer = 0.145f;
        }

        private void OnShot(Vector3 at)
        {
            if (_element != null) _element.Heat = Mathf.Min(1f, _element.Heat + 0.35f);
        }

        private void Update()
        {
            VisualElement root = document != null ? document.rootVisualElement : null;
            if (root == null || root.panel == null)
                return;

            if (_element == null || _element.parent != root)
            {
                _element?.RemoveFromHierarchy();
                _element = new CursorElement();
                root.Add(_element);
            }
            else if (root.IndexOf(_element) != root.childCount - 1)
            {
                // Screens opened after this was added must not draw over the pointer.
                _element.BringToFront();
            }

            Mouse mouse = Mouse.current;
            bool inside = mouse != null && Application.isFocused;
            Vector2 screen = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            inside &= screen.x >= 0f && screen.y >= 0f && screen.x <= Screen.width && screen.y <= Screen.height;

            NeonCursorMode mode = !inside ? NeonCursorMode.Hidden
                : _source != null ? _source.CursorMode : NeonCursorMode.Menu;

            UnityEngine.Cursor.visible = !inside;

            Vector2 panel = RuntimePanelUtils.ScreenToPanel(root.panel,
                new Vector2(screen.x, Screen.height - screen.y));

            bool hot = mode == NeonCursorMode.Aim && EnemyUnder(screen);
            _element.Step(Time.unscaledDeltaTime, mode, panel, hot);
        }

        private bool EnemyUnder(Vector2 screen)
        {
            Camera cam = Camera.main;
            if (cam == null || player == null)
                return false;

            Ray ray = cam.ScreenPointToRay(new Vector3(screen.x, screen.y, 0f));
            ray.origin -= ScreenShake.AppliedOffsetOf(cam);
            var ground = new Plane(Vector3.up, Vector3.zero);
            if (!ground.Raycast(ray, out float distance))
                return false;

            Vector3 point = ray.GetPoint(distance);
            int count = Physics.OverlapSphereNonAlloc(point + Vector3.up * 0.5f, 0.6f, _overlap,
                Physics.AllLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; ++i)
            {
                CombatActor actor = _overlap[i] != null ? _overlap[i].GetComponentInParent<CombatActor>() : null;
                if (actor != null && actor != player && actor.IsAlive && actor.IsHostileTo(player))
                    return true;
            }
            return false;
        }

        /// <summary>The drawing. One element, redrawn every frame the pointer is visible.</summary>
        private sealed class CursorElement : VisualElement
        {
            private static readonly Color Cyan = new Color(125f / 255f, 234f / 255f, 1f);
            private static readonly Color Bad = new Color(1f, 92f / 255f, 112f / 255f);
            private static readonly Color HaloCool = new Color(0x24 / 255f, 0x56 / 255f, 0x65 / 255f);
            private static readonly Color HaloHot = new Color(0x87 / 255f, 0x4b / 255f, 0x2b / 255f);
            private const int TrailLength = 8;

            public NeonCursorMode Mode { get; private set; }
            public bool Hot { get; private set; }
            public float HitTimer;
            public float DashTimer;
            public float Heat;

            private Vector2 _at;
            private float _time;
            private float _spin;
            private readonly List<Vector3> _trail = new List<Vector3>(TrailLength + 1);

            public CursorElement()
            {
                name = "neonCursor";
                pickingMode = PickingMode.Ignore;
                style.position = Position.Absolute;
                style.left = 0; style.top = 0; style.right = 0; style.bottom = 0;
                generateVisualContent += Draw;
            }

            public void Step(float dt, NeonCursorMode mode, Vector2 at, bool hot)
            {
                dt = Mathf.Clamp(dt, 0f, 0.1f);
                bool reduced = PresentationOptions.ReducedMotion;
                Mode = mode;
                Hot = hot;
                _time += reduced ? 0f : dt;
                HitTimer = Mathf.Max(0f, HitTimer - dt);
                DashTimer = Mathf.Max(0f, DashTimer - dt);
                Heat = Mathf.Max(0f, Heat - dt * 2.5f);

                float dash = Mathf.Clamp01(DashTimer / 0.145f);
                _spin = reduced ? 0f : _spin + (0.9f + Heat * 7.5f + dash * 13f) * dt;

                for (int i = _trail.Count - 1; i >= 0; --i)
                {
                    Vector3 p = _trail[i];
                    p.z -= dt;
                    if (p.z <= 0f) _trail.RemoveAt(i); else _trail[i] = p;
                }
                if (mode == NeonCursorMode.Aim && !reduced && (at - _at).sqrMagnitude > 4f)
                {
                    _trail.Add(new Vector3(at.x, at.y, 0.26f));
                    if (_trail.Count > TrailLength) _trail.RemoveAt(0);
                }

                _at = at;
                MarkDirtyRepaint();
            }

            private void Draw(MeshGenerationContext context)
            {
                if (Mode == NeonCursorMode.Hidden)
                    return;
                Painter2D p = context.painter2D;
                if (Mode == NeonCursorMode.Menu) DrawArrow(p); else DrawReticle(p);
            }

            private void DrawArrow(Painter2D p)
            {
                Vector2 o = _at;
                Vector2[] shape =
                {
                    o, o + new Vector2(0f, 21f), o + new Vector2(5.5f, 16f),
                    o + new Vector2(9.5f, 24f), o + new Vector2(13f, 22.5f),
                    o + new Vector2(9f, 14.5f), o + new Vector2(16f, 14.5f),
                };
                p.lineJoin = LineJoin.Round;
                p.fillColor = new Color(0.03f, 0.06f, 0.11f, 0.92f);
                p.strokeColor = Cyan;
                p.lineWidth = 1.8f;
                p.BeginPath();
                p.MoveTo(shape[0]);
                for (int i = 1; i < shape.Length; ++i) p.LineTo(shape[i]);
                p.ClosePath();
                p.Fill();
                p.Stroke();

                float pulse = 0.35f + 0.25f * Mathf.Sin(_time * 4f);
                p.strokeColor = new Color(Cyan.r, Cyan.g, Cyan.b, pulse);
                p.lineWidth = 1f;
                p.BeginPath();
                p.Arc(o, 5f, 0f, 360f);
                p.Stroke();
            }

            private void DrawReticle(Painter2D p)
            {
                Vector2 o = _at;
                float u = _time;
                float dash = Mathf.Clamp01(DashTimer / 0.145f);
                Color col = Hot ? Bad : Cyan;

                float rad = 26f + 2.2f * Mathf.Sin(u * 3.8f) + Heat * 3.5f + dash * 12f;
                if (Hot) rad += 1f + 0.8f * Mathf.Sin(u * 12f);
                rad *= 0.8f; // Python drew at 1:1 on a 720px canvas; this panel is 1080 tall.

                p.lineCap = LineCap.Round;

                // Halo
                p.strokeColor = Hot ? HaloHot : HaloCool;
                p.lineWidth = 2f;
                p.BeginPath();
                p.Arc(o, rad + 10f + 1.5f * Mathf.Sin(u * 2.9f), 0f, 360f);
                p.Stroke();

                // Trail
                for (int i = 0; i < _trail.Count; ++i)
                {
                    Vector3 t = _trail[i];
                    float size = 1.6f + t.z * 9f;
                    p.fillColor = i >= _trail.Count - 3 ? col : HaloCool;
                    p.BeginPath();
                    p.Arc(new Vector2(t.x, t.y), size, 0f, 360f);
                    p.Fill();
                }

                // Three rotating arcs
                p.strokeColor = col;
                p.lineWidth = Hot ? 3f : 2f;
                float spinDeg = _spin * Mathf.Rad2Deg;
                for (int i = 0; i < 3; ++i)
                {
                    float a0 = spinDeg + i * 120f;
                    p.BeginPath();
                    p.Arc(o, rad, a0, a0 + 62f);
                    p.Stroke();
                }

                // Four outer ticks
                p.lineWidth = 2f;
                for (int i = 0; i < 4; ++i)
                {
                    float a = _spin * 0.55f + Mathf.PI * 2f * i / 4f;
                    Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    p.BeginPath();
                    p.MoveTo(o + d * (rad + 3f));
                    p.LineTo(o + d * (rad + 10f));
                    p.Stroke();
                }

                // Centre cross (horizontal, with a gap that opens with fire and dashes)
                float gap = 5f + Heat * 3f + dash * 5f;
                float r2 = 15f + dash * 7f;
                p.lineWidth = 1.2f;
                p.BeginPath(); p.MoveTo(o + new Vector2(-r2, 0f)); p.LineTo(o + new Vector2(-gap, 0f)); p.Stroke();
                p.BeginPath(); p.MoveTo(o + new Vector2(gap, 0f)); p.LineTo(o + new Vector2(r2, 0f)); p.Stroke();

                // Dot
                p.fillColor = Hot ? col : Color.white;
                p.BeginPath();
                p.Arc(o, 2f + 0.5f * Mathf.Sin(u * 9f), 0f, 360f);
                p.Fill();

                // Hit marker
                if (HitTimer > 0f)
                {
                    float k = Mathf.Clamp01(HitTimer / 0.15f);
                    p.strokeColor = new Color(1f, 1f, 1f, Mathf.Clamp01(k + 0.2f));
                    p.lineWidth = 2f;
                    for (int i = 0; i < 4; ++i)
                    {
                        float a = Mathf.PI / 4f + Mathf.PI / 2f * i;
                        Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                        p.BeginPath();
                        p.MoveTo(o + d * (11f + (1f - k) * 6f));
                        p.LineTo(o + d * (19f + (1f - k) * 8f));
                        p.Stroke();
                    }
                }
            }
        }
    }
}
