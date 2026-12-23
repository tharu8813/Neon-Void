using System;
using NeonVoid.Combat;
using NeonVoid.Combat.AI;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonVoid.Presentation
{
    /// <summary>
    /// Draws a <see cref="ModelSpec"/> on a body and gives it life: arrival, lean, recoil from a
    /// hit, wind-up before an attack, and breaking apart on death. It reads the actor and never
    /// writes to it; the collider, the position and every tick are someone else's.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NeonModelAnimator : MonoBehaviour
    {
        public const float ArrivalSeconds = 0.38f;
        public const float DefeatSeconds = 0.42f;
        private const float FlashSeconds = 0.11f;

        private static readonly int FlashId = Shader.PropertyToID("_Flash");
        private static readonly int ChargeId = Shader.PropertyToID("_Charge");
        private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
        private static readonly int GlowTintId = Shader.PropertyToID("_GlowTint");
        private static readonly int HologramId = Shader.PropertyToID("_Hologram");

        private ModelSpec _spec;
        private Transform _model;
        private Transform[] _parts = Array.Empty<Transform>();
        private MeshRenderer[] _renderers = Array.Empty<MeshRenderer>();
        private MaterialPropertyBlock _block;
        private CombatActor _actor;
        private EnemyAgent _agent;
        private AreaBossBrain _boss;
        private bool _bound;
        private Renderer _replaced;

        private Vector3 _lastPosition;
        private Vector3 _velocity;
        private float _walk;
        private float _age;
        private float _flash;
        private float _punch;
        private float _defeat = -1f;
        private float _scale = 1f;
        private float _lift;
        private bool _hologram;
        private Color _glow = Color.white;
        private Vector4 _written = new Vector4(-1f, -1f, -1f, -1f);
        private float _clock;
        private float _aliveY;

        /// <summary>0..1 while an attack is being wound up. Read by tests.</summary>
        public float Charge { get; private set; }
        public bool ModelVisible => _model != null && _model.gameObject.activeSelf;
        public ModelSpec Spec => _spec;

        /// <param name="scale">World size of the model. Independent of the body's own scale.</param>
        /// <param name="lift">Where the model's floor is relative to the body's centre.</param>
        public static NeonModelAnimator Attach(GameObject body, ModelSpec spec, float scale = 1f,
            float lift = 0f, bool hologram = false)
        {
            if (body == null || spec == null) return null;
            Material material = NeonModelMaterial.Shared;
            if (material == null) return null;
            var animator = body.GetComponent<NeonModelAnimator>();
            if (animator == null) animator = body.AddComponent<NeonModelAnimator>();
            animator.Build(spec, material, scale, lift, hologram);
            return animator;
        }

        private void Build(ModelSpec spec, Material material, float scale, float lift, bool hologram)
        {
            if (_model != null) Destroy(_model.gameObject);
            _spec = spec;
            _scale = scale;
            _lift = lift;
            _hologram = hologram;
            _glow = Color.white;
            _block = new MaterialPropertyBlock();
            _model = new GameObject("Model").transform;
            _model.SetParent(transform, false);

            int count = spec.Parts.Count;
            _parts = new Transform[count];
            _renderers = new MeshRenderer[count];
            for (int i = 0; i < count; ++i)
            {
                ModelPart part = spec.Parts[i];
                var host = new GameObject(part.Mesh.name);
                host.transform.SetParent(_model, false);
                host.transform.localPosition = part.Offset;
                host.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
                var renderer = host.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = hologram ? ShadowCastingMode.Off : ShadowCastingMode.On;
                renderer.receiveShadows = !hologram;
                _parts[i] = host.transform;
                _renderers[i] = renderer;
            }

            // A primitive stand-in underneath keeps its collider and stops being drawn.
            _replaced = GetComponent<MeshRenderer>();
            if (_replaced != null) _replaced.enabled = false;
            _lastPosition = transform.position;
            _written = new Vector4(-1f, -1f, -1f, -1f);
            _age = PresentationOptions.ReducedMotion || hologram ? ArrivalSeconds : 0f;
            Pose(0f);
        }

        /// <summary>Tints everything that glows: phase changes, locked and finished stations.</summary>
        public void SetGlow(Color tint)
        {
            if (_glow == tint) return;
            _glow = tint;
            _written.x = -1f;
        }

        private void OnEnable()
        {
            _bound = false;
            _lastPosition = transform.position;
            // A boss waits switched off behind its gate, so its arrival starts when it is let out.
            _age = _hologram || PresentationOptions.ReducedMotion ? ArrivalSeconds : 0f;
        }

        private void OnDisable() => Unbind();

        private void Bind()
        {
            _bound = true;
            _actor = GetComponent<CombatActor>();
            _agent = GetComponent<EnemyAgent>();
            _boss = GetComponent<AreaBossBrain>();
            if (_actor == null) return;
            _actor.DamageTaken += OnDamage;
            _actor.Died += OnDied;
            _actor.Revived += OnRevived;
        }

        private void Unbind()
        {
            if (_actor != null)
            {
                _actor.DamageTaken -= OnDamage;
                _actor.Died -= OnDied;
                _actor.Revived -= OnRevived;
            }
            _actor = null;
            _bound = false;
        }

        private void OnDamage(CombatActor actor, DamageOutcome outcome)
        {
            if (outcome.Nullified) return;
            if (outcome.HealthRemoved <= 0f && outcome.ShieldAbsorbed <= 0f) return;
            _flash = 1f;
            _punch = outcome.Resolution.IsCritical ? 1f : 0.6f;
        }

        private void OnDied(CombatActor actor)
        {
            // The death reaction sinks the body; the picture breaks apart where it stood.
            if (!actor.IsAlive) _defeat = 0f;
        }

        private void OnRevived(CombatActor actor)
        {
            _defeat = -1f;
            _age = 0f;
            if (_model != null) _model.gameObject.SetActive(true);
        }

        private void LateUpdate()
        {
            if (_model == null) return;
            // Bound late: the builder adds the actor and the agent after the picture.
            if (!_bound) Bind();
            Pose(Time.deltaTime);
        }

        private void Pose(float dt)
        {
            bool still = PresentationOptions.ReducedMotion;
            _clock += still ? 0f : dt;
            _age += dt;

            if (dt > 0.0001f)
            {
                Vector3 moved = transform.position - _lastPosition;
                moved.y = 0f;
                // A teleport is not a sprint.
                Vector3 velocity = moved.sqrMagnitude > 9f ? Vector3.zero : moved / dt;
                _velocity = Vector3.Lerp(_velocity, velocity, 1f - Mathf.Exp(-14f * dt));
                _lastPosition = transform.position;
            }
            float speed = _velocity.magnitude;
            _walk += speed * dt * 1.6f;
            _flash = Mathf.Max(0f, _flash - dt / FlashSeconds);
            _punch = Mathf.Max(0f, _punch - dt / 0.16f);

            float dissolve = 0f, defeatSpread = 1f;
            if (_defeat >= 0f)
            {
                _defeat += dt / DefeatSeconds;
                if (_defeat >= 1f)
                {
                    if (_model.gameObject.activeSelf) _model.gameObject.SetActive(false);
                    return;
                }
                dissolve = Mathf.Max(0.05f, _defeat);
                defeatSpread = still ? 1f : 1f + 0.22f * _defeat;
            }
            else if (_age < ArrivalSeconds)
                dissolve = 1f - _age / ArrivalSeconds;

            Charge = ReadCharge();

            // The body may be squashed or scaled by its own rules; the picture is sized in world units.
            Vector3 parent = transform.lossyScale;
            float squashY = 1f, squashXZ = 1f;
            if (!still)
            {
                squashY = 1f - 0.16f * Charge - 0.14f * _punch;
                squashXZ = 1f + 0.10f * Charge + 0.10f * _punch;
            }
            float size = _scale * defeatSpread;
            _model.localScale = new Vector3(
                size * squashXZ / Mathf.Max(0.001f, Mathf.Abs(parent.x)),
                size * squashY / Mathf.Max(0.001f, Mathf.Abs(parent.y)),
                size * squashXZ / Mathf.Max(0.001f, Mathf.Abs(parent.z)));

            float hover = still ? 0f : Mathf.Sin(_clock * 2.6f + transform.position.x) * _spec.HoverUnits;
            float shake = still || Charge < 0.55f ? 0f : (Charge - 0.55f) * 0.10f * Mathf.Sin(_clock * 70f);
            Vector3 at = new Vector3(0f, _lift + hover, 0f);
            Vector3 stand = transform.position;
            if (_defeat < 0f) _aliveY = stand.y; else stand.y = _aliveY;
            _model.position = stand + at + transform.right * shake;

            if (!still && speed > 0.05f)
            {
                Vector3 axis = Vector3.Cross(Vector3.up, _velocity / speed);
                float lean = Mathf.Min(1f, speed / 5f) * _spec.LeanDegrees;
                _model.rotation = Quaternion.AngleAxis(lean, axis) * transform.rotation;
            }
            else
                _model.localRotation = Quaternion.identity;

            AnimateParts(still, speed);
            Write(_flash * (still ? 0.4f : 1f), Charge, dissolve);
        }

        private float ReadCharge()
        {
            if (_actor != null && !_actor.IsAlive) return 0f;
            if (_agent != null)
                return _agent.AttackWarning ? _agent.AttackWarningProgress : _agent.ChargeWarningProgress;
            if (_boss != null && _boss.TryGetTelegraph(out BossTelegraph telegraph))
                return Mathf.Clamp01(telegraph.Progress);
            return 0f;
        }

        private void AnimateParts(bool still, float speed)
        {
            float moving = Mathf.Clamp01(speed / 1.2f);
            for (int i = 0; i < _parts.Length; ++i)
            {
                ModelPart part = _spec.Parts[i];
                Transform t = _parts[i];
                switch (part.Motion)
                {
                    case ModelMotion.Spin:
                        // Winding up spins harder, so a turning part is also a warning.
                        t.localRotation = Quaternion.AngleAxis(
                            Mathf.Repeat(_clock * part.Amount + part.Phase * 360f, 360f), part.Axis);
                        break;
                    case ModelMotion.Swing:
                    {
                        float wave = part.WhenMoving
                            ? Mathf.Sin((_walk * part.Hertz + part.Phase) * Mathf.PI * 2f) * moving
                            : Mathf.Sin((_clock * part.Hertz + part.Phase) * Mathf.PI * 2f);
                        t.localRotation = Quaternion.AngleAxis(still ? 0f : wave * part.Amount, part.Axis);
                        break;
                    }
                    case ModelMotion.Bob:
                        t.localPosition = part.Offset + part.Axis *
                            (still ? 0f : Mathf.Sin((_clock * part.Hertz + part.Phase) * Mathf.PI * 2f) * part.Amount);
                        break;
                    case ModelMotion.Orbit:
                    {
                        Quaternion turn = Quaternion.AngleAxis(
                            Mathf.Repeat(_clock * part.Amount + part.Phase * 360f, 360f), part.Axis);
                        t.localPosition = turn * part.Offset;
                        t.localRotation = turn;
                        break;
                    }
                }
            }
        }

        private void Write(float flash, float charge, float dissolve)
        {
            var next = new Vector4(1f, flash, charge, dissolve);
            if ((next - _written).sqrMagnitude < 1e-6f) return;
            _written = next;
            _block.SetFloat(FlashId, flash);
            _block.SetFloat(ChargeId, charge);
            _block.SetFloat(DissolveId, dissolve);
            _block.SetColor(GlowTintId, _glow);
            _block.SetFloat(HologramId, _hologram ? 1f : 0f);
            foreach (MeshRenderer renderer in _renderers) renderer.SetPropertyBlock(_block);
        }

        private void OnDestroy()
        {
            Unbind();
            if (_model != null) Destroy(_model.gameObject);
        }
    }
}
