using NeonVoid.Combat;
using NeonVoid.Combat.AI;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonVoid.Presentation
{
    /// <summary>Directional attack cue and separate confirmed health-loss and shield-absorption cues. Purely presentational.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(EnemyAgent))]
    public sealed class EnemyCombatFeedback : MonoBehaviour
    {
        private const int RingSegments = 32;
        private const int ShieldSegments = 8;
        private const int CriticalSegments = 16;
        public const float CriticalHitSeconds = 0.26f;
        public const float ShieldHitSeconds = 0.22f;
        public const float HitSeconds = 0.18f;
        private EnemyAgent _agent;
        private CombatActor _actor;
        private CharacterController _body;
        private static Material _sharedMaterial;
        private static int _materialUsers;
        private static readonly Vector3[] RingDirections = BuildRingDirections();
        private Material _material;

        private static Vector3[] BuildRingDirections()
        {
            var directions = new Vector3[RingSegments];
            for (int i = 0; i < directions.Length; i++)
            {
                float angle = i * 2f * Mathf.PI / RingSegments;
                directions[i] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            }
            return directions;
        }
        private LineRenderer _warning;
        private LineRenderer _hit;
        private LineRenderer _shieldHit;
        private float _shieldHitUntil = float.NegativeInfinity;
        private float _floorY;
        private float _hitUntil = float.NegativeInfinity;
        private float _criticalHitUntil = float.NegativeInfinity;

        public bool WarningVisible => _warning != null && _warning.enabled;
        public bool HitVisible => _hit != null && _hit.enabled;
        public bool ShieldHitVisible => _shieldHit != null && _shieldHit.enabled;

        public void Configure(float floorY) => _floorY = floorY;

        private void Awake()
        {
            _agent = GetComponent<EnemyAgent>();
            _actor = GetComponent<CombatActor>();
            _body = GetComponent<CharacterController>();
        }

        private void OnEnable()
        {
            if (_actor != null)
                _actor.DamageTaken += OnDamage;
        }

        private void OnDisable()
        {
            if (_actor != null)
                _actor.DamageTaken -= OnDamage;
            ClearHits();
            Hide(_warning);
        }

        private void ClearHits()
        {
            _hitUntil = _shieldHitUntil = _criticalHitUntil = float.NegativeInfinity;
            Hide(_hit);
            Hide(_shieldHit);
        }

        private void OnDamage(CombatActor actor, DamageOutcome outcome)
        {
            // A shield impact is not health damage. Both may occur on the same hit.
            if (outcome.Killed)
            {
                ClearHits();
                return;
            }
            if (outcome.Nullified || !PresentationOptions.HitRings)
                return;
            float now = Time.time;
            if (outcome.HealthRemoved > 0f)
            {
                // Separate windows keep rapid ordinary hits from immediately replacing
                // a confirmed critical. Only actual HP loss may start either window.
                if (outcome.Resolution.IsCritical)
                    _criticalHitUntil = now + CriticalHitSeconds;
                else
                    _hitUntil = now + HitSeconds;
            }
            if (outcome.ShieldAbsorbed > 0f)
                _shieldHitUntil = now + ShieldHitSeconds;
        }

        private void LateUpdate() => Refresh();

        public void Refresh()
        {
            if (!isActiveAndEnabled || _actor == null || !_actor.IsAlive)
            {
                ClearHits();
                Hide(_warning);
                return;
            }

            EnemyIntent intent = _agent.LastIntent;
            bool charging = intent.ChargePhase == EnemyChargePhase.Telegraph;
            bool showWarning = _agent.isActiveAndEnabled && (charging || _agent.AttackWarning);
            float now = Time.time;
            // Do not replay an old impact when optional effects are re-enabled.
            if (!PresentationOptions.HitRings) ClearHits();
            bool showCritical = now < _criticalHitUntil;
            bool showHit = showCritical || now < _hitUntil;
            bool showShield = now < _shieldHitUntil;
            if (!showWarning && !showHit && !showShield)
            {
                Hide(_warning);
                Hide(_hit);
                Hide(_shieldHit);
                return;
            }

            Vector3 scale = transform.lossyScale;
            float radius = _body != null
                ? _body.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z))
                : 0.7f;
            radius = Mathf.Max(0.4f, radius);
            Vector3 position = transform.position;
            Vector3 center = new Vector3(position.x, _floorY, position.z);

            if (showWarning)
            {
                if (EnsureLine(ref _warning, "Charge direction cue", 3, false))
                {
                    // Follow the current emitted facing, which is tracked until the final
                    // wind-up tick. This arrow shows direction, NOT a guaranteed hit volume.
                    Vector2 f = charging ? intent.FaceXZ : _agent.AttackWarningFacing;
                    Vector3 forward = f.sqrMagnitude > 1e-6f
                        ? new Vector3(f.x, 0f, f.y).normalized : transform.forward;
                    forward.y = 0f;
                    forward.Normalize();
                    if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;
                    Vector3 at = center + Vector3.up * 0.085f;
                    float progress = charging ? _agent.ChargeWarningProgress : _agent.AttackWarningProgress;
                    WriteWarning(_warning, at, forward, radius, _agent.Archetype, charging,
                        progress, PresentationOptions.HighContrast);
                    _warning.enabled = true;
                }
            }
            else
                Hide(_warning);

            if (showHit)
            {
                if (EnsureLine(ref _hit, "Confirmed health loss ring", RingSegments, true))
                {
                    float remaining = Mathf.Clamp01(showCritical
                        ? (_criticalHitUntil - now) / CriticalHitSeconds
                        : (_hitUntil - now) / HitSeconds);
                    Vector3 ringCenter = center + Vector3.up * 0.075f;
                    int count = showCritical ? CriticalSegments : RingSegments;
                    if (_hit.positionCount != count) _hit.positionCount = count;
                    if (showCritical)
                    {
                        // Eight-point impact silhouette, not a damage or collision radius.
                        // Its tips remain inside the independent shield octagon.
                        float outer = radius + Mathf.Lerp(0.55f, 0.34f, remaining);
                        float inner = radius + Mathf.Lerp(0.30f, 0.12f, remaining);
                        for (int i = 0; i < count; i++)
                            _hit.SetPosition(i, ringCenter +
                                RingDirections[i * (RingSegments / CriticalSegments)] * ((i & 1) == 0 ? outer : inner));
                        _hit.widthMultiplier = 0.20f;
                        _hit.startColor = _hit.endColor = new Color(1f, 0.80f, 0.30f, remaining);
                    }
                    else
                    {
                        float reach = radius + Mathf.Lerp(0.48f, 0.18f, remaining);
                        for (int i = 0; i < count; i++)
                            _hit.SetPosition(i, ringCenter + RingDirections[i] * reach);
                        _hit.widthMultiplier = 0.13f;
                        _hit.startColor = _hit.endColor = new Color(1f, 0.82f, 0.75f, remaining);
                    }
                    _hit.enabled = true;
                }
            }
            else
                Hide(_hit);

            if (showShield)
            {
                if (EnsureLine(ref _shieldHit, "Confirmed shield absorption ring", ShieldSegments, true))
                {
                    float remaining = Mathf.Clamp01((_shieldHitUntil - now) / ShieldHitSeconds);
                    // An outer octagon is distinguishable from the inner HP circle even
                    // without colour perception. Both can coexist for a mixed hit.
                    float reach = radius + Mathf.Lerp(0.82f, 0.60f, remaining);
                    Vector3 ringCenter = center + Vector3.up * 0.095f;
                    for (int i = 0; i < ShieldSegments; i++)
                        _shieldHit.SetPosition(i, ringCenter + RingDirections[i * (RingSegments / ShieldSegments)] * reach);
                    _shieldHit.widthMultiplier = 0.18f;
                    _shieldHit.startColor = _shieldHit.endColor = new Color(0.42f, 0.89f, 1f, remaining);
                    _shieldHit.enabled = true;
                }
            }
            else
                Hide(_shieldHit);
        }

        /// <summary>Write the mandatory intent cue from the emitted facing and authored attack.
        /// The lines describe aim/range, not a guaranteed hit volume or unobstructed trajectory.
        /// Forward must be a normalized planar direction. No allocation or combat side effects.</summary>
        public static void WriteWarning(LineRenderer line, Vector3 at, Vector3 forward, float radius,
            in EnemyArchetype archetype, bool charging, float progress, bool highContrast)
        {
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            float range = archetype.Brain.AttackRange;
            Color start;
            if (charging)
            {
                // Keep the existing short charge chevron: its length is not the dash distance.
                if (line.positionCount != 3) line.positionCount = 3;
                Vector3 tip = at + forward * (radius + 1.35f);
                Vector3 basePoint = at + forward * (radius + 0.42f);
                line.SetPosition(0, basePoint - side * 0.65f);
                line.SetPosition(1, tip);
                line.SetPosition(2, basePoint + side * 0.65f);
                start = new Color(1f, 0.38f, 0.18f, 0.95f);
            }
            else if (archetype.AttackMode == EnemyAttackMode.Projectile)
            {
                int count = archetype.EffectiveProjectileCount;
                if (count > 1)
                {
                    // Every ray uses the actual Fire offsets. Range is the attack's aim range,
                    // not the maximum projectile travel distance, and cover may block a shot.
                    int vertices = count * 2 + 1;
                    if (line.positionCount != vertices) line.positionCount = vertices;
                    line.SetPosition(0, at);
                    for (int i = 0; i < count; i++)
                    {
                        Vector3 ray = Quaternion.Euler(0f, archetype.ProjectileAngleAt(i), 0f) * forward;
                        line.SetPosition(i * 2 + 1, at + ray * range);
                        line.SetPosition(i * 2 + 2, at);
                    }
                }
                else
                {
                    // Single shots previously used a short charge-like chevron (capped at
                    // 4.5u). Show the complete aimed line with an arrowhead at its endpoint.
                    if (line.positionCount != 5) line.positionCount = 5;
                    Vector3 tip = at + forward * range;
                    float head = Mathf.Min(0.65f, range * 0.30f);
                    Vector3 basePoint = tip - forward * head;
                    line.SetPosition(0, at);
                    line.SetPosition(1, tip);
                    line.SetPosition(2, basePoint - side * (head * 0.65f));
                    line.SetPosition(3, tip);
                    line.SetPosition(4, basePoint + side * (head * 0.65f));
                }
                start = new Color(1f, 0.40f, 0.62f, 0.95f);
            }
            else
            {
                const int segments = 16;
                if (line.positionCount != segments + 3) line.positionCount = segments + 3;
                line.SetPosition(0, at);
                for (int i = 0; i <= segments; i++)
                {
                    float angle = Mathf.Lerp(-archetype.EffectiveContactHalfAngle,
                        archetype.EffectiveContactHalfAngle, i / (float)segments);
                    Vector3 ray = Quaternion.Euler(0f, angle, 0f) * forward;
                    line.SetPosition(i + 1, at + ray * range);
                }
                line.SetPosition(segments + 2, at);
                start = new Color(1f, 0.54f, 0.10f, 0.95f);
            }

            // High contrast preserves the directional geometry and timing, increasing
            // minimum width and opacity even at the start of a warning.
            float ready = Mathf.Clamp01(progress);
            line.widthMultiplier = highContrast
                ? Mathf.Lerp(0.20f, 0.32f, ready)
                : Mathf.Lerp(0.12f, 0.25f, ready);
            if (highContrast) start = new Color(1f, 0.78f, 0.12f, 1f);
            line.startColor = line.endColor = Color.Lerp(start,
                highContrast ? Color.white : new Color(1f, 0.95f, 0.65f, 1f), ready);
        }

        private bool EnsureLine(ref LineRenderer line, string label, int count, bool loop)
        {
            if (line != null)
                return true;

            if (_material == null)
            {
                if (_sharedMaterial == null)
                {
                    Shader shader = Resources.Load<Shader>("NeonVoidCombatCue");
                    if (shader == null)
                    {
                        Debug.LogError("Missing enemy combat cue shader.", this);
                        enabled = false;
                        return false;
                    }
                    _sharedMaterial = new Material(shader) { name = "Enemy combat feedback (shared runtime)" };
                    _materialUsers = 0;
                }
                _material = _sharedMaterial;
                _materialUsers++;
            }

            var child = new GameObject(label);
            child.transform.SetParent(transform, false);
            line = child.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = _material;
            line.positionCount = count;
            line.loop = loop;
            line.alignment = LineAlignment.View;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            return true;
        }

        private static void Hide(LineRenderer line)
        {
            if (line != null && line.enabled)
                line.enabled = false;
        }

        private void OnDestroy()
        {
            if (_warning != null) Destroy(_warning.gameObject);
            if (_hit != null) Destroy(_hit.gameObject);
            if (_shieldHit != null) Destroy(_shieldHit.gameObject);
            // A feedback component owns one lease, not one per line. Destroy the
            // shared material only when its final owner goes away.
            if (_material != null && ReferenceEquals(_material, _sharedMaterial))
            {
                if (--_materialUsers == 0)
                {
                    Destroy(_sharedMaterial);
                    _sharedMaterial = null;
                }
            }
            _material = null;
        }
    }
}
