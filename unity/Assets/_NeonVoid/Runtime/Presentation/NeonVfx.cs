using System.Collections.Generic;
using NeonVoid.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonVoid.Presentation
{
    /// <summary>What a floor effect is drawn as. The order is the shader's contract.</summary>
    public enum FloorEffect { Glow = 0, Shockwave = 1, Cone = 2, Hex = 3, Heal = 4, Cleanse = 5, Implode = 6 }

    /// <summary>
    /// Every decorative particle and floor flash in the game, in two meshes and two draw calls.
    /// <para>
    /// Written here rather than with a ParticleSystem because the project does not ship that
    /// module and the needs are small: a fixed pool, no allocation while playing, and one place
    /// where 효과 수준 and 동작 줄이기 are honoured. Nothing here is read by a rule, and its
    /// randomness is its own, so removing it leaves every tick identical.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(500)]
    public sealed class NeonVfx : MonoBehaviour
    {
        public const int MaxParticles = 900;
        public const int MaxFloorEffects = 64;
        private const int MaxGlows = 96;
        private const int MaxShots = 256;
        private const float FloorOffset = 0.028f;

        private struct Particle
        {
            public Vector3 Position, Velocity;
            public Color Color;
            public float Age, Life, Size, Gravity, Drag, Stretch;
            public bool Square;
        }

        private struct Flash
        {
            public Vector3 Center;
            public Color Color;
            public float Age, Life, Radius, Turn, Shape;
            public FloorEffect Kind;
        }

        private struct Glow { public Transform Anchor; public float Radius; public Color Color; }
        private struct Shot { public Transform Body; public Vector3 Last; public Color Color; public float Radius; public bool Seen; }

        private static NeonVfx _instance;
        private static float _floorY;

        private readonly Particle[] _particles = new Particle[MaxParticles];
        private int _particleCount;
        private readonly Flash[] _flashes = new Flash[MaxFloorEffects];
        private int _flashCount;
        private readonly List<Glow> _glows = new List<Glow>(MaxGlows);
        private readonly List<Shot> _shots = new List<Shot>(MaxShots);

        private readonly List<Vector3> _airV = new List<Vector3>(), _floorV = new List<Vector3>();
        private readonly List<Color> _airC = new List<Color>(), _floorC = new List<Color>();
        private readonly List<Vector4> _airU = new List<Vector4>(), _floorU = new List<Vector4>();
        private readonly List<Vector4> _floorP = new List<Vector4>();
        private readonly List<int> _airI = new List<int>(), _floorI = new List<int>();
        private Mesh _airMesh, _floorMesh;
        private Material _airMaterial, _floorMaterial;
        private readonly System.Random _random = new System.Random(0x0BEE);
        private Camera _camera;
        private float _moteDebt;
        private static Color _moteTint = NeonBackdrop.DeckTint;

        /// <summary>Live decorative particles. Read by tests.</summary>
        public static int LiveParticles => _instance != null ? _instance._particleCount : 0;
        public static int LiveFloorEffects => _instance != null ? _instance._flashCount : 0;

        private static bool Enabled => Application.isPlaying && PresentationOptions.ParticleDensity > 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlaySession()
        {
            _instance = null;
            _floorY = 0f;
            _moteTint = NeonBackdrop.DeckTint;
        }

        public static void SetFloor(float worldY) => _floorY = worldY;
        public static void SetMoteTint(Color tint) => _moteTint = tint;

        private static NeonVfx Get()
        {
            if (_instance != null) return _instance;
            if (!Application.isPlaying) return null;
            var host = new GameObject("Neon VFX");
            _instance = host.AddComponent<NeonVfx>();
            return _instance.enabled ? _instance : null;
        }

        private void Awake()
        {
            Shader air = Resources.Load<Shader>("NeonVoidParticle");
            Shader floor = Resources.Load<Shader>("NeonVoidFloorFx");
            if (air == null || floor == null)
            {
                Debug.LogError("Missing decorative effect shaders.", this);
                enabled = false;
                return;
            }
            _airMaterial = new Material(air) { name = "Neon particles (runtime)" };
            _floorMaterial = new Material(floor) { name = "Neon floor effects (runtime)" };
            _airMesh = Layer("Particles", _airMaterial);
            _floorMesh = Layer("Floor effects", _floorMaterial);
        }

        private Mesh Layer(string label, Material material)
        {
            var mesh = new Mesh { name = label + " (runtime)" };
            mesh.MarkDynamic();
            var host = new GameObject(label);
            host.transform.SetParent(transform, false);
            host.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = host.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return mesh;
        }

        private void OnEnable() => CombatActor.AnyDamageTaken += OnAnyDamage;
        private void OnDisable() => CombatActor.AnyDamageTaken -= OnAnyDamage;

        private float Next() => (float)_random.NextDouble();
        private float Range(float a, float b) => a + (b - a) * Next();

        // --- anchors ----------------------------------------------------------------------------

        /// <summary>A pool of light under a body. Follows it until it is destroyed or removed.</summary>
        public static void AddGlow(Transform anchor, float radius, Color color)
        {
            if (anchor == null) return;
            NeonVfx fx = Get();
            if (fx == null) return;
            RemoveGlow(anchor);
            if (fx._glows.Count < MaxGlows)
                fx._glows.Add(new Glow { Anchor = anchor, Radius = radius, Color = color });
        }

        public static void RemoveGlow(Transform anchor)
        {
            if (_instance == null) return;
            for (int i = _instance._glows.Count - 1; i >= 0; --i)
                if (_instance._glows[i].Anchor == anchor) _instance._glows.RemoveAt(i);
        }

        /// <summary>Gives a flying shot its light trail. The shot's own sphere is still the hit volume.</summary>
        public static void TrackShot(Transform body, float radius, Color color)
        {
            if (body == null) return;
            NeonVfx fx = Get();
            if (fx == null) return;
            for (int i = 0; i < fx._shots.Count; ++i)
                if (fx._shots[i].Body == body)
                {
                    fx._shots[i] = new Shot { Body = body, Radius = radius, Color = color };
                    return;
                }
            if (fx._shots.Count < MaxShots)
                fx._shots.Add(new Shot { Body = body, Radius = radius, Color = color });
        }

        // --- emitters ---------------------------------------------------------------------------

        public static void Floor(FloorEffect kind, Vector3 center, float radius, Color color, float seconds,
            Vector2 facing = default, float halfAngleDegrees = 180f)
        {
            if (!Enabled || !(radius > 0f)) return;
            NeonVfx fx = Get();
            if (fx == null) return;
            // Overwrite the oldest when full: a new event is worth more than a fading one.
            int index = fx._flashCount < MaxFloorEffects ? fx._flashCount++ : 0;
            fx._flashes[index] = new Flash
            {
                Center = new Vector3(center.x, _floorY + FloorOffset, center.z), Color = color, Life = Mathf.Max(0.05f, seconds),
                Radius = radius, Kind = kind, Shape = halfAngleDegrees * Mathf.Deg2Rad,
                Turn = facing.sqrMagnitude > 1e-6f ? Mathf.Atan2(facing.x, facing.y) : 0f,
            };
        }

        private void Emit(Vector3 position, Vector3 velocity, Color color, float life, float size,
            float gravity, float drag, float stretch, bool square)
        {
            if (_particleCount >= MaxParticles) return;
            _particles[_particleCount++] = new Particle
            {
                Position = position, Velocity = velocity, Color = color, Life = life, Size = size,
                Gravity = gravity, Drag = drag, Stretch = stretch, Square = square,
            };
        }

        private static int Count(int wanted) => Mathf.CeilToInt(wanted * PresentationOptions.ParticleDensity);

        /// <summary>Hot streaks thrown out of a point, mostly along <paramref name="direction"/>.</summary>
        public static void Sparks(Vector3 at, Vector3 direction, Color color, int count, float speed = 9f, float spread = 0.7f)
        {
            if (!Enabled) return;
            NeonVfx fx = Get();
            if (fx == null) return;
            direction.y = 0f;
            bool aimed = direction.sqrMagnitude > 1e-6f;
            if (aimed) direction.Normalize();
            for (int i = Count(count); i > 0; --i)
            {
                float a = fx.Next() * Mathf.PI * 2f;
                var around = new Vector3(Mathf.Cos(a), fx.Range(0.05f, 0.9f), Mathf.Sin(a));
                Vector3 v = aimed ? Vector3.Lerp(direction, around, spread) : around;
                fx.Emit(at, v * (speed * fx.Range(0.45f, 1.15f)), color, fx.Range(0.14f, 0.32f),
                    fx.Range(0.045f, 0.085f), 9f, 4.5f, 0.055f, false);
            }
        }

        /// <summary>Square cells of data coming loose from something that broke.</summary>
        public static void Bits(Vector3 at, Color color, int count, float speed = 5f, float size = 0.13f, float life = 0.7f)
        {
            if (!Enabled) return;
            NeonVfx fx = Get();
            if (fx == null) return;
            for (int i = Count(count); i > 0; --i)
            {
                float a = fx.Next() * Mathf.PI * 2f;
                var v = new Vector3(Mathf.Cos(a) * speed * fx.Range(0.2f, 1f), fx.Range(1.5f, 5.5f),
                    Mathf.Sin(a) * speed * fx.Range(0.2f, 1f));
                fx.Emit(at, v, Color.Lerp(color, Color.white, fx.Next() * 0.3f), life * fx.Range(0.6f, 1.2f),
                    size * fx.Range(0.5f, 1.2f), 12f, 1.6f, 0f, true);
            }
        }

        /// <summary>Cells drifting upward: healing, repair, purification.</summary>
        public static void Rise(Vector3 center, float radius, Color color, int count, float speed = 2.6f)
        {
            if (!Enabled) return;
            NeonVfx fx = Get();
            if (fx == null) return;
            for (int i = Count(count); i > 0; --i)
            {
                float a = fx.Next() * Mathf.PI * 2f, r = Mathf.Sqrt(fx.Next()) * radius;
                var at = new Vector3(center.x + Mathf.Cos(a) * r, _floorY + 0.1f, center.z + Mathf.Sin(a) * r);
                fx.Emit(at, Vector3.up * speed * fx.Range(0.5f, 1.3f), color, fx.Range(0.4f, 0.9f),
                    fx.Range(0.05f, 0.11f), -0.6f, 0.4f, 0f, true);
            }
        }

        public static void Muzzle(Vector3 at, Vector3 direction, Color color)
        {
            if (!Enabled) return;
            NeonVfx fx = Get();
            if (fx == null) return;
            fx.Emit(at, direction * 1.5f, color * 1.3f, 0.07f, 0.34f, 0f, 0f, 0f, false);
            Sparks(at, direction, color, 3, 8f, 0.28f);
        }

        /// <summary>One faint copy of where a dashing body just was.</summary>
        public static void DashWake(Vector3 from, Vector3 to, Color color)
        {
            if (!Enabled) return;
            NeonVfx fx = Get();
            if (fx == null) return;
            Vector3 back = (from - to).normalized;
            for (int i = Count(4); i > 0; --i)
            {
                Vector3 at = Vector3.Lerp(from, to, fx.Next()) + new Vector3(fx.Range(-0.35f, 0.35f), fx.Range(-0.45f, 0.35f), fx.Range(-0.35f, 0.35f));
                fx.Emit(at, back * fx.Range(1f, 3.5f), color, fx.Range(0.16f, 0.34f), fx.Range(0.06f, 0.12f), 0f, 2f, 0.05f, false);
            }
        }

        public static void Defeat(Vector3 at, Color color, float radius, bool major)
        {
            if (!Enabled) return;
            Bits(at, color, major ? 90 : 16, major ? 11f : 5.5f, major ? 0.22f : 0.14f, major ? 1.3f : 0.65f);
            Sparks(at, Vector3.zero, Color.Lerp(color, Color.white, 0.4f), major ? 60 : 10, major ? 18f : 10f);
            Floor(FloorEffect.Shockwave, at, radius * (major ? 3.4f : 1.9f), color, major ? 0.85f : 0.34f);
            Floor(FloorEffect.Glow, at, radius * (major ? 3.0f : 1.7f), color, major ? 0.7f : 0.28f);
            if (major) NeonPostProcessing.Pulse(1f);
        }

        private void OnAnyDamage(CombatActor actor, DamageOutcome outcome)
        {
            if (actor == null || !Enabled || outcome.Nullified) return;
            bool health = outcome.HealthRemoved > 0f;
            if (!health && outcome.ShieldAbsorbed <= 0f) return;
            bool player = actor.GetComponent<VaccineCombatVisual>() != null;
            Vector3 at = actor.transform.position;
            bool critical = outcome.Resolution.IsCritical;
            Color color = !health ? new Color(0.45f, 0.85f, 1f)
                : player ? new Color(1f, 0.25f, 0.35f)
                : critical ? new Color(1f, 0.82f, 0.30f) : new Color(1f, 0.90f, 0.80f);
            Sparks(at, Vector3.zero, color, critical ? 9 : player ? 12 : 4, critical ? 12f : 8f, 1f);
            if (critical) Floor(FloorEffect.Shockwave, at, 1.1f, color, 0.20f);
            if (player && health)
            {
                Floor(FloorEffect.Shockwave, at, 1.7f, color, 0.30f);
                NeonPostProcessing.Pulse(0.30f + 0.5f * Mathf.Clamp01(outcome.HealthRemoved / 20f));
            }
        }

        // --- per frame --------------------------------------------------------------------------

        private void LateUpdate()
        {
            if (_camera == null) _camera = Camera.main;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (!Enabled)
            {
                _particleCount = 0;
                _flashCount = 0;
            }
            StepParticles(dt);
            StepFlashes(dt);
            if (Enabled && _camera != null) Motes(dt);
            Draw();
        }

        private void StepParticles(float dt)
        {
            for (int i = _particleCount - 1; i >= 0; --i)
            {
                ref Particle p = ref _particles[i];
                p.Age += dt;
                if (p.Age >= p.Life)
                {
                    _particles[i] = _particles[--_particleCount];
                    continue;
                }
                p.Velocity.y -= p.Gravity * dt;
                p.Velocity *= Mathf.Exp(-p.Drag * dt);
                p.Position += p.Velocity * dt;
                if (p.Gravity > 0f && p.Position.y < _floorY + 0.05f)
                {
                    p.Position.y = _floorY + 0.05f;
                    p.Velocity = new Vector3(p.Velocity.x * 0.6f, -p.Velocity.y * 0.35f, p.Velocity.z * 0.6f);
                }
            }
        }

        private void StepFlashes(float dt)
        {
            for (int i = _flashCount - 1; i >= 0; --i)
            {
                _flashes[i].Age += dt;
                if (_flashes[i].Age >= _flashes[i].Life)
                    _flashes[i] = _flashes[--_flashCount];
            }
        }

        // A few slow cells in the air around the view, tinted by the place.
        private void Motes(float dt)
        {
            _moteDebt += dt * 11f * PresentationOptions.ParticleDensity;
            Vector3 forward = _camera.transform.forward;
            if (forward.y > -0.1f) return;
            Vector3 focus = _camera.transform.position + forward * ((_floorY - _camera.transform.position.y) / forward.y);
            while (_moteDebt >= 1f)
            {
                _moteDebt -= 1f;
                Color tint = _moteTint * 0.55f;
                Emit(focus + new Vector3(Range(-17f, 17f), Range(0.2f, 2.2f), Range(-11f, 11f)),
                    new Vector3(Range(-0.3f, 0.3f), Range(0.15f, 0.5f), Range(-0.3f, 0.3f)),
                    tint, Range(2f, 4.5f), Range(0.03f, 0.065f), 0f, 0f, 0f, true);
            }
        }

        private void Draw()
        {
            _airV.Clear(); _airC.Clear(); _airU.Clear(); _airI.Clear();
            _floorV.Clear(); _floorC.Clear(); _floorU.Clear(); _floorP.Clear(); _floorI.Clear();
            if (_camera != null)
            {
                Transform view = _camera.transform;
                Vector3 right = view.right, up = view.up, look = view.forward;
                for (int i = 0; i < _particleCount; ++i)
                {
                    ref Particle p = ref _particles[i];
                    float k = p.Age / p.Life;
                    float fade = Mathf.Min(1f, k * 12f) * (1f - k * k);
                    Color c = p.Color * fade;
                    c.a = 1f;
                    float size = p.Size * (p.Square ? 1f - 0.5f * k : 1f);
                    Vector3 along = up * size, across = right * size;
                    if (p.Stretch > 0f && p.Velocity.sqrMagnitude > 0.01f)
                    {
                        Vector3 flat = p.Velocity - look * Vector3.Dot(p.Velocity, look);
                        float speed = flat.magnitude;
                        if (speed > 0.01f)
                        {
                            along = flat / speed * (size + speed * p.Stretch);
                            across = Vector3.Cross(look, flat / speed) * size;
                        }
                    }
                    Billboard(p.Position, across, along, c, p.Square ? 1f : 0f);
                }
                DrawShots(right, up, look);
            }

            bool lights = PresentationOptions.PostProcessing;
            for (int i = _glows.Count - 1; i >= 0; --i)
            {
                Glow g = _glows[i];
                if (g.Anchor == null) { _glows.RemoveAt(i); continue; }
                if (!lights || !g.Anchor.gameObject.activeInHierarchy) continue;
                Vector3 at = g.Anchor.position;
                at.y = _floorY + FloorOffset * 0.6f;
                Decal(at, g.Radius * 1.5f, 0f, g.Color * 0.34f, FloorEffect.Glow, 0f, 0f);
            }
            for (int i = 0; i < _flashCount; ++i)
            {
                ref Flash f = ref _flashes[i];
                Decal(f.Center, f.Radius, f.Turn, f.Color, f.Kind, f.Age / f.Life, f.Shape);
            }
            Upload(_airMesh, _airV, _airC, _airU, null, _airI);
            Upload(_floorMesh, _floorV, _floorC, _floorU, _floorP, _floorI);
        }

        private void DrawShots(Vector3 right, Vector3 up, Vector3 look)
        {
            for (int i = _shots.Count - 1; i >= 0; --i)
            {
                Shot s = _shots[i];
                if (s.Body == null) { _shots.RemoveAt(i); continue; }
                if (!s.Body.gameObject.activeInHierarchy)
                {
                    if (s.Seen) { s.Seen = false; _shots[i] = s; }
                    continue;
                }
                Vector3 at = s.Body.position;
                float glow = s.Radius * 3.4f;
                if (PresentationOptions.PostProcessing)
                    Billboard(at, right * glow, up * glow, s.Color * 0.40f, 0f);
                if (s.Seen && PresentationOptions.Trails)
                {
                    Vector3 step = at - s.Last;
                    float moved = step.magnitude;
                    if (moved > 1e-4f && moved < 4f)
                    {
                        Vector3 flat = step - look * Vector3.Dot(step, look);
                        Vector3 dir = flat.sqrMagnitude > 1e-8f ? flat.normalized : up;
                        float speed = Mathf.Min(24f, moved / Mathf.Max(0.001f, Time.deltaTime));
                        float length = Mathf.Max(s.Radius * 2f, speed * 0.045f);
                        Billboard(at - dir * length * 0.8f, Vector3.Cross(look, dir) * (s.Radius * 1.15f),
                            dir * length, s.Color * 0.85f, 2f);
                    }
                    // Paused frames do not move a shot; keep the last real position then.
                    if (moved > 1e-4f) s.Last = at;
                }
                else s.Last = at;
                s.Seen = true;
                _shots[i] = s;
            }
        }

        private void Billboard(Vector3 at, Vector3 across, Vector3 along, Color color, float shape)
        {
            int n = _airV.Count;
            _airV.Add(at - across - along); _airV.Add(at - across + along);
            _airV.Add(at + across + along); _airV.Add(at + across - along);
            _airU.Add(new Vector4(-1, -1, shape)); _airU.Add(new Vector4(-1, 1, shape));
            _airU.Add(new Vector4(1, 1, shape)); _airU.Add(new Vector4(1, -1, shape));
            for (int i = 0; i < 4; ++i) _airC.Add(color);
            _airI.Add(n); _airI.Add(n + 1); _airI.Add(n + 2); _airI.Add(n); _airI.Add(n + 2); _airI.Add(n + 3);
        }

        private void Decal(Vector3 at, float radius, float turn, Color color, FloorEffect kind, float age, float shape)
        {
            int n = _floorV.Count;
            float s = Mathf.Sin(turn), c = Mathf.Cos(turn);
            Vector3 right = new Vector3(c, 0f, -s) * radius, forward = new Vector3(s, 0f, c) * radius;
            _floorV.Add(at - right - forward); _floorV.Add(at - right + forward);
            _floorV.Add(at + right + forward); _floorV.Add(at + right - forward);
            _floorU.Add(new Vector4(-1, -1)); _floorU.Add(new Vector4(-1, 1));
            _floorU.Add(new Vector4(1, 1)); _floorU.Add(new Vector4(1, -1));
            var data = new Vector4((float)kind, age, shape, radius);
            for (int i = 0; i < 4; ++i) { _floorC.Add(color); _floorP.Add(data); }
            _floorI.Add(n); _floorI.Add(n + 1); _floorI.Add(n + 2); _floorI.Add(n); _floorI.Add(n + 2); _floorI.Add(n + 3);
        }

        private static void Upload(Mesh mesh, List<Vector3> v, List<Color> c, List<Vector4> u, List<Vector4> p, List<int> i)
        {
            if (mesh == null) return;
            mesh.Clear();
            if (v.Count == 0) return;
            mesh.SetVertices(v);
            mesh.SetColors(c);
            mesh.SetUVs(0, u);
            if (p != null) mesh.SetUVs(1, p);
            mesh.SetTriangles(i, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            if (_airMesh != null) Destroy(_airMesh);
            if (_floorMesh != null) Destroy(_floorMesh);
            if (_airMaterial != null) Destroy(_airMaterial);
            if (_floorMaterial != null) Destroy(_floorMaterial);
        }
    }
}
