using NeonVoid.Presentation;
using System.Collections.Generic;
using NeonVoid.Core;
using UnityEngine;

namespace NeonVoid.Combat.Skills
{
    /// <summary>
    /// A field that sits in the world and damages hostile actors inside it on a schedule.
    /// <para>
    /// This is the only effect in the project that is both area and periodic, which makes it
    /// the only place the omnivamp efficiency rule from docs/02 is observable: 0.33 applied
    /// <b>once</b>, chosen by branch rather than multiplied per property. Until this existed
    /// the rule was covered by tests and reachable by nothing.
    /// </para>
    /// <para>
    /// The owner's stats are copied when the field begins, the same convention
    /// <see cref="Projectiles.CombatProjectile"/> uses: the field outlives the cast, and an
    /// effect already in the world resolving with stats it was not created with is the kind of
    /// difference nobody can see and nobody can reproduce.
    /// </para>
    /// </summary>
    public sealed class PersistentDamageField : MonoBehaviour, ISimulationTickReceiver
    {
        private CombatActor _owner;
        private CombatStats _ownerStats;
        private DamageRequest _damage;
        private SkillStatusEffect _status;
        private float _radiusUnits;
        private FieldSchedule _schedule;
        private int _elapsedTicks;
        private bool _active;
        private long _castVersion;
        private bool IsCurrentCast(long version) => _active && _castVersion == version;
        private SimulationRunner _runner;
        private CombatSurfaceVisual _visual;
        private NeonVoid.Combat.Projectiles.CombatEffectPool _pool;
        internal void BindPool(NeonVoid.Combat.Projectiles.CombatEffectPool pool,SimulationRunner runner)
        {
            _pool=pool; _runner=runner;
        }

        // Reused so a damage event allocates nothing, and so one actor with several colliders
        // inside the field is still damaged once.
        private readonly HashSet<int> _damagedThisEvent = new HashSet<int>();

        int ISimulationTickReceiver.TickOrder => SimulationRunner.Order.Effects;

        /// <summary>Arms the field. Called by the caster right after the cast is allowed.</summary>
        public void Begin(
            CombatActor owner,
            in DamageRequest damage,
            in SkillStatusEffect status,
            float radiusUnits,
            FieldSchedule schedule)
        {
            _castVersion++;
            _owner = owner;
            _ownerStats = owner != null ? owner.Stats : CombatStats.StartingVaccine();
            _damage = damage;
            _status = status;
            _radiusUnits = Mathf.Max(0.01f, radiusUnits);
            _schedule = schedule;
            _elapsedTicks = 0;
            _active = true;
            _damagedThisEvent.Clear();
            if(_visual==null) _visual=CombatSurfaceVisual.Bind(gameObject,CombatSurfaceKind.Field,_radiusUnits);
            else _visual.Reset(CombatSurfaceKind.Field,_radiusUnits);

            if(_runner==null) _runner=FindFirstObjectByType<SimulationRunner>();
            if (_runner != null)
                _runner.Register(this);
            else
            {
                Debug.LogError($"{name}: no SimulationRunner; this field will never burn.", this);
                Despawn();
            }
        }

        private void OnDisable()
        {
            _active=false;
            _owner=null;
            _damagedThisEvent.Clear();
            if (_runner != null)
                _runner.Unregister(this);
        }

        void ISimulationTickReceiver.OnSimulationTick(long tickIndex)
        {
            if (!_active)
                return;
            long version = _castVersion;

            // Expiry is checked before damage, so the tick a field dies on does not also hurt.
            if (_schedule.IsExpired(_elapsedTicks))
            {
                Despawn();
                return;
            }

            if (_schedule.DamagesOnTick(_elapsedTicks))
                Burn(version);
            if (!IsCurrentCast(version)) return;

            // Presentation reads the very same elapsed tick as Burn, not a separate clock.
            float pulse = _schedule.TickIntervalTicks > 0
                ? 1f - Mathf.Clamp01((_elapsedTicks % _schedule.TickIntervalTicks) / 6f)
                : 0f;
            _visual?.SetPhase(pulse);
            _elapsedTicks++;
        }

        private void Burn(long version)
        {
            _damagedThisEvent.Clear();
            using var inside = CombatPhysicsQuery.Overlap(
                transform.position, _radiusUnits);

            for (int i = 0; i < inside.Count; ++i)
            {
                var hitCollider = inside.ColliderAt(i);
                if (hitCollider == null) continue;
                var actor = hitCollider.GetComponentInParent<CombatActor>();
                if (actor == null || !actor.IsAlive)
                    continue;
                if (_owner == null || !_owner.IsHostileTo(actor))
                    continue;
                if (!_damagedThisEvent.Add(actor.ActorId))
                    continue;

                // isOnHitEvent: false - a field tick is not a hit. On-hit lifesteal is paid per
                // attack that lands, and letting a damage-over-time tick count as one would
                // turn a five second field into five seconds of on-hit sustain.
                DamageOutcome outcome = actor.ReceiveDamage(
                    _damage,
                    _ownerStats,
                    _owner != null && _owner.RollCrit(_damage),
                    isOnHitEvent: false);
                if (!IsCurrentCast(version)) return;

                if (_owner != null && outcome.Lifesteal.Total > 0f)
                    _owner.Heal(outcome.Lifesteal.Total);
                if (!IsCurrentCast(version)) return;

                if (_owner != null)
                    _owner.NotifyHitLanded(actor, _damage, outcome, HitOrigin.Skill);
                if (!IsCurrentCast(version)) return;

                if (_status.Applies)
                    actor.ApplyStatus(_status.Id, _status.Magnitude, 0f, _status.DurationTicksOverride);
            }
        }

        internal void CancelForTransition() => Despawn();

        private void Despawn()
        {
            _active = false;
            if (_runner != null)
                _runner.Unregister(this);
            _owner=null;
            _damagedThisEvent.Clear();
            if(_pool!=null) _pool.Return(this);
            else Destroy(gameObject);
        }
    }
}
