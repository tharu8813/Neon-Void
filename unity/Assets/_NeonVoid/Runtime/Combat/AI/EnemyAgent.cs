using NeonVoid.Presentation;
using System.Collections.Generic;
using NeonVoid.Combat.Projectiles;
using NeonVoid.Combat.Status;
using NeonVoid.Core;
using NeonVoid.Missions.Generation;
using UnityEngine;

namespace NeonVoid.Combat.AI
{
    /// <summary>
    /// Puts <see cref="EnemyBrain"/> in the scene: gathers perception, applies the movement the
    /// brain asked for, and turns an attack intent into a real hit.
    /// <para>
    /// [확정] docs/02 section 8: the attack goes through <c>CombatActor.ReceiveDamage</c>, the
    /// same entry point the player's own shots use - directly for a contact attacker, and
    /// through a projectile for a firing one. That is what makes an enemy hit respect the
    /// player's armour, invulnerability and status exactly as a player hit respects an enemy's.
    /// </para>
    /// <para>
    /// Everything that differs between archetypes is data: <see cref="EnemyArchetype"/> says how
    /// it thinks, how fast it moves and how it attacks. CLAUDE.md forbids treating the five
    /// hardware zones as one copy-pasted map, and that starts with the enemies not all being
    /// the same enemy.
    /// </para>
    /// <para>
    /// Movement runs on the logic tick through <see cref="SimulationRunner"/>, so enemies close
    /// distance at the same speed on every machine.
    /// </para>
    /// </summary>
    [RequireComponent(typeof(CombatActor))]
    [RequireComponent(typeof(CharacterController))]
    public sealed class EnemyAgent : MonoBehaviour, ISimulationTickReceiver
    {
        [Header("Archetype")]
        [Tooltip("Which of docs/01's archetypes this is. All values are [초안].")]
        [SerializeField] private EnemyArchetypeId archetypeId = EnemyArchetypeId.Chaser;

        [Tooltip("Apply the archetype's stat block to this actor on spawn.")]
        [SerializeField] private bool applyArchetypeStats = true;

        [Header("Presentation")]
        [Tooltip("Material for this enemy's projectiles, where it fires any.")]
        [SerializeField] private Material projectileMaterial;

        private CombatActor _self;
        private CharacterController _character;
        private SimulationRunner _runner;
        private EnemyBrainState _state;
        private EnemyArchetype _archetype;
        private bool _statsApplied;
        private AreaNavigation _navigation;
        private EnemyAttackPressure _attackPressure;
        private EnemyArchetypeId _tacticalRole;
        private int _tacticalOrdinal = -1;

        /// <summary>Stable generated spawn index, or -1 for legacy standalone enemies.</summary>
        public int TacticalOrdinal => _tacticalOrdinal;

        /// <summary>The shared encounter coordinator; null for standalone enemies.</summary>
        public EnemyAttackPressure AttackPressure => _attackPressure;
        private int _windupRemaining;
        private int _windupTarget;
        private Vector2 _windupFacing;

        public bool AttackWarning => _windupRemaining > 0;
        public float AttackWarningProgress => AttackWarning
            ? 1f - _windupRemaining / (float)_archetype.WindupTicks : 0f;
        public Vector2 AttackWarningFacing => _windupFacing;
        private IReadOnlyList<CombatActor> _knownActors = System.Array.Empty<CombatActor>();
        private long _knownRevision = -1;
        private int _knownTeam;
        private bool _idleWhileDead;
        private PerceivedActor[] _perceptionBuffer = System.Array.Empty<PerceivedActor>();
        private readonly HashSet<int> _supportedThisRound = new HashSet<int>();

        /// <summary>Last decision, for inspection and debugging.</summary>
        public EnemyIntent LastIntent { get; private set; }

        /// <summary>Read-only progress of the emitted charge warning, including its final tick.</summary>
        public float ChargeWarningProgress => LastIntent.ChargePhase == EnemyChargePhase.Telegraph &&
            _archetype.Brain.ChargeTelegraphTicks > 0
            ? (_state.ChargePhase == EnemyChargePhase.Telegraph
                ? Mathf.Clamp01(1f - _state.ChargePhaseTicksRemaining /
                    (float)_archetype.Brain.ChargeTelegraphTicks)
                : 1f)
            : 0f;

        /// <summary>What this enemy is, for tests and for the debug overlay.</summary>
        public EnemyArchetype Archetype => _archetype;

        int ISimulationTickReceiver.TickOrder => SimulationRunner.Order.Actors + 1;

        private void Awake()
        {
            _self = GetComponent<CombatActor>();
            _character = GetComponent<CharacterController>();
            _state = EnemyBrainState.Fresh();

            // Resolved here so the brain config exists before the first tick, but the stats
            // are NOT written yet: Awake order between components on one GameObject is not
            // guaranteed, so CombatActor.Awake could run afterwards and overwrite them from
            // the serialized fields - silently discarding the archetype.
            _archetype = Validated(EnemyArchetypeCatalog.Of(archetypeId));
        }

        /// <summary>Stats are applied here, where every Awake in the scene has already run.</summary>
        private void Start()
        {
            // A spawner may explicitly configure the agent and land a hit before Unity
            // invokes Start. Configure fills HP; applying it a second time erases that hit
            // (and can even make a dead actor appear alive without reviving its collider).
            if (applyArchetypeStats && !_statsApplied && _self != null)
            {
                _self.Configure(_self.TeamId, _archetype.Stats());
                _statsApplied = true;
            }
        }

        /// <summary>
        /// Becomes an archetype, stats included. Public because a spawner picks the archetype
        /// per mission, and the scene's own enemies are only the prototype's stand-ins. Safe to
        /// call at any point after construction, unlike the serialized path above.
        /// </summary>
        public void ApplyArchetype(in EnemyArchetype archetype)
        {
            _archetype = Validated(archetype);
            ResetAttackState();

            if (_self != null)
            {
                _self.Configure(_self.TeamId, _archetype.Stats());
                _statsApplied = true;
            }
        }

        public void UseAreaNavigation(AreaNavigation navigation)
        {
            _navigation = navigation;
            // The builder configured the actor before this room woke.
            applyArchetypeStats = false;
        }

        public void UseTacticalSteering(EnemyArchetypeId role, int spawnOrdinal)
        {
            _tacticalRole = role;
            _tacticalOrdinal = spawnOrdinal;
        }

        public void UseAttackPressure(EnemyAttackPressure pressure)
        {
            if (ReferenceEquals(_attackPressure, pressure)) return;
            ResetAttackState();
            _attackPressure = pressure;
        }

        private void ReleaseAttackPressure()
        {
            if (_self != null) _attackPressure?.Release(_self.ActorId);
        }

        private EnemyArchetype Validated(in EnemyArchetype archetype)
        {
            try
            {
                archetype.Validate();
                return archetype;
            }
            catch (System.InvalidOperationException error)
            {
                Debug.LogError(
                    $"{name}: archetype rejected ({error.Message}). Falling back to the chaser.", this);
                return EnemyArchetypeCatalog.Chaser();
            }
        }

        private void OnEnable()
        {
            _knownRevision = -1;
            _idleWhileDead = false;
            if (_self != null) _self.Died += OnActorDied;

            _runner = _runner != null ? _runner : FindFirstObjectByType<SimulationRunner>();
            if (_runner == null)
            {
                Debug.LogError($"{name}: no SimulationRunner in the scene; this enemy will never act.", this);
                return;
            }
            _runner.Register(this);
        }

        private void ResetAttackState()
        {
            ReleaseAttackPressure();
            _windupRemaining = 0;
            _windupTarget = 0;
            _windupFacing = Vector2.zero;
            _state = EnemyBrainState.Fresh();
            LastIntent = EnemyIntent.Idle;
        }

        private void OnActorDied(CombatActor actor)
        {
            // Release immediately, even if the actor dies and is revived before its next
            // scheduled tick. An old warning must not survive that boundary.
            ResetAttackState();
        }

        private void OnDisable()
        {
            if (_self != null) _self.Died -= OnActorDied;
            ResetAttackState();
            _knownActors = System.Array.Empty<CombatActor>();
            _knownRevision = -1;
            _idleWhileDead = false;
            if (_runner != null)
                _runner.Unregister(this);
        }

        /// <summary>Compatibility hook for spawners: mark stale without a scene scan.
        /// The next decision uses the shared registry, including later spawns/team changes.</summary>
        public void RefreshKnownActors() => _knownRevision = -1;

        private void EnsureKnownActors()
        {
            if (_knownRevision == CombatActor.ActiveRosterRevision && _knownTeam == _self.TeamId) return;
            _knownTeam = _self.TeamId;
            _knownActors = CombatActor.ActiveHostileSnapshot(_knownTeam);
            _knownRevision = CombatActor.ActiveRosterRevision;
            if (_perceptionBuffer.Length < _knownActors.Count)
                _perceptionBuffer = new PerceivedActor[_knownActors.Count];
        }

        void ISimulationTickReceiver.OnSimulationTick(long tickIndex)
        {
            if (_self == null || !_self.IsAlive)
            {
                if (!_idleWhileDead)
                {
                    ResetAttackState();
                    _knownActors = System.Array.Empty<CombatActor>();
                    _knownRevision = -1;
                    _supportedThisRound.Clear();
                    _idleWhileDead = true;
                }
                return;
            }
            _idleWhileDead = false;

            EnemyBrainConfig brain = _archetype.Brain.ForScene(_navigation != null);
            EnemyPerception perception = BuildPerception(brain);
            bool winding = _windupRemaining > 0;
            EnemyBrainState before = _state;
            EnemyIntent intent = EnemyBrain.Decide(ref _state, perception, brain, winding);
            bool startsAttack = !winding && (!brain.UsesCharge && intent.WantsAttack ||
                brain.UsesCharge && before.ChargePhase == EnemyChargePhase.None &&
                intent.ChargePhase == EnemyChargePhase.Telegraph);
            bool waiting = false;
            if (startsAttack && _attackPressure != null &&
                !_attackPressure.TryBegin(_self.ActorId, tickIndex))
            {
                // Recompute from the original state: denied attacks must not consume
                // their cooldown or advance a charge. Movement and support still run once.
                _state = before;
                intent = EnemyBrain.Decide(ref _state, perception, brain, winding, allowNewAttack: false);
                waiting = true;
            }
            LastIntent = intent;

            if (winding)
            {
                if (perception.Stunned || !perception.TryGet(_windupTarget, out PerceivedActor warned) ||
                    !warned.IsAlive || intent.TargetActorId != _windupTarget ||
                    (brain.RequiresLineOfSight && !warned.HasLineOfSight))
                {
                    _windupRemaining = 0;
                    _windupTarget = 0;
                }
                else if (--_windupRemaining == 0)
                {
                    ExecuteAttack(_windupTarget);
                    _windupTarget = 0;
                }
                if (_windupRemaining == 0) ReleaseAttackPressure();
                if (intent.WantsSupport) SupportAllies();
                return;
            }

            Vector2 face = intent.FaceXZ;
            if (face.sqrMagnitude > 1e-6f)
                transform.rotation = Quaternion.LookRotation(new Vector3(face.x, 0f, face.y), Vector3.up);

            if (intent.WantsAttack && _navigation != null && _archetype.WindupTicks > 0)
            {
                _windupRemaining = _archetype.WindupTicks;
                _windupTarget = intent.TargetActorId;
                _windupFacing = face;
                if (intent.WantsSupport) SupportAllies();
                return;
            }

            // Charge intent measures contact at the current position. Resolve it before
            // movement, not at a later position that may already have passed the target.
            if (intent.IsCharging && intent.WantsAttack)
                ExecuteAttack(intent.TargetActorId);

            Move(intent, perception);

            if (!intent.IsCharging && intent.WantsAttack)
                ExecuteAttack(intent.TargetActorId);

            if (intent.WantsSupport)
                SupportAllies();

            if (!waiting && _state.ChargePhase != EnemyChargePhase.Telegraph &&
                _state.ChargePhase != EnemyChargePhase.Dashing)
                ReleaseAttackPressure();
        }

        /// <summary>
        /// Hands the archetype's buff to every living ally in reach, itself excluded.
        /// <para>
        /// Excluded on purpose. A support that buffed itself would just be a tougher enemy,
        /// while one whose entire contribution is other people's damage makes killing it first
        /// a real decision - which is the 우선 처치 docs/01 asks this archetype to teach.
        /// </para>
        /// <para>
        /// The buff goes through <c>CombatActor.ApplyStatus</c>, the same entry point the
        /// player's skills use, so an ally's own tenacity and the catalogue's stacking policy
        /// apply exactly as they would to anything else.
        /// </para>
        /// </summary>
        private void Move(EnemyIntent intent, EnemyPerception perception)
        {
            if (!_character.enabled || perception.Rooted || perception.Stunned)
                return;

            Vector2 direction = intent.MoveXZ;
            Vector3 from = transform.position;
            if (_navigation != null && _tacticalOrdinal >= 0)
            {
                Vector2 suggested = EnemyTacticalSteering.Direction(intent, perception,
                    _archetype.Brain, _tacticalRole, _tacticalOrdinal);
                if ((suggested - direction).sqrMagnitude > 1e-6f)
                {
                    float clearance = Mathf.Max(0.08f, _character.radius * 0.9f);
                    Vector3 probe = new Vector3(suggested.x, 0f, suggested.y) *
                        (_character.radius + 0.45f);
                    // Do not turn a blocked flank into a path to the target. Fall back to
                    // the original brain direction (including hold), then normal navigation.
                    if (_navigation.CanTraverse(from, probe, clearance))
                        direction = suggested;
                }
            }

            if (direction.sqrMagnitude <= 1e-6f) return;
            if (_navigation != null && intent.ChargePhase == EnemyChargePhase.None &&
                perception.TryGet(intent.TargetActorId, out PerceivedActor target))
            {
                var destination = new Vector3(target.PositionXZ.x, from.y, target.PositionXZ.y);
                float clearance = Mathf.Max(_character.radius * 0.9f, 0.08f);
                Vector3 probe = direction.x * Vector3.right + direction.y * Vector3.forward;
                bool approaching = Vector2.Dot(direction, intent.FaceXZ) > 0f;
                if (approaching && (!target.HasLineOfSight ||
                    !_navigation.CanTraverse(from, probe * (_character.radius + 0.45f), clearance)))
                {
                    direction = _navigation.Approach(from, destination, clearance);
                }
                // A blocked retreat is not permission to path towards the player. The
                // movement guard below will stop it or slide it along the open axis.
            }

            Vector2 step = direction.normalized *
                (_archetype.MoveSpeedUnitsPerSecond * intent.SpeedMultiplier * (float)SimulationClock.TickDeltaSeconds);
            if (step.sqrMagnitude <= 1e-8f) return;
            Vector3 movement = new Vector3(step.x, 0f, step.y);
            if (_navigation == null)
            {
                _character.Move(movement);
                return;
            }

            // Leave a small skin tolerance for the CharacterController, which performs the
            // final physical collision. This grid check also applies to committed charges.
            float bodyRadius = Mathf.Max(0.08f, _character.radius * 0.9f);
            if (_navigation.CanTraverse(from, movement, bodyRadius))
            {
                _character.Move(movement);
                return;
            }

            if (intent.IsCharging) return; // never redirect a telegraphed charge around a wall
            Vector3 x = new Vector3(movement.x, 0f, 0f);
            Vector3 z = new Vector3(0f, 0f, movement.z);
            Vector3 first = Mathf.Abs(x.x) >= Mathf.Abs(z.z) ? x : z;
            Vector3 second = first == x ? z : x;
            if (first.sqrMagnitude > 1e-8f && _navigation.CanTraverse(from, first, bodyRadius))
                _character.Move(first);
            else if (second.sqrMagnitude > 1e-8f && _navigation.CanTraverse(from, second, bodyRadius))
                _character.Move(second);
        }

        private void SupportAllies()
        {
            if (_archetype.SupportStatus == StatusEffectId.None || _archetype.SupportRadiusUnits <= 0f)
                return;

            _supportedThisRound.Clear();
            using var nearby = CombatPhysicsQuery.Overlap(transform.position, _archetype.SupportRadiusUnits);

            for (int i = 0; i < nearby.Count; ++i)
            {
                var collider = nearby.ColliderAt(i);
                if (collider == null) continue;
                var ally = collider.GetComponentInParent<CombatActor>();
                if (ally == null || ally == _self || !ally.IsAlive)
                    continue;
                if (_self.IsHostileTo(ally))
                    continue;
                if (!_supportedThisRound.Add(ally.ActorId) ||
                    (_navigation != null && !HasLineOfSight(ally)))
                    continue;

                ally.ApplyStatus(_archetype.SupportStatus, _archetype.SupportMagnitude);
                if (_archetype.AllyRegenerationMagnitude > 0f)
                    ally.ApplyStatus(StatusEffectId.Regeneration, _archetype.AllyRegenerationMagnitude,
                        durationTicksOverride: _archetype.AllyRegenerationTicks);
            }
        }

        private EnemyPerception BuildPerception(in EnemyBrainConfig brain)
        {
            EnsureKnownActors();
            int written=0;
            // Do not mutate shared membership. Keep reading live positions in actor-id order.
            for (int i=0;i<_knownActors.Count;i++)
            {
                var actor=_knownActors[i];
                if (actor==null) continue;
                Vector3 p=actor.transform.position;
                _perceptionBuffer[written++]=new PerceivedActor(actor.ActorId,new Vector2(p.x,p.z),actor.IsAlive);
            }
            StatusContainer status=_self.Status;
            Vector3 self=transform.position;
            var perception=new EnemyPerception(new Vector2(self.x,self.z),_perceptionBuffer,
                stunned:status.Has(StatusEffectId.Stun),rooted:status.Has(StatusEffectId.Root),
                speedMultiplier:_self.MoveSpeedMultiplier,candidateCount:written);
            // Target selection does not depend on LOS. Only the selected living target needs a ray.
            if(brain.RequiresLineOfSight && !perception.Stunned)
            {
                int id=EnemyBrain.ResolveTarget(_state,perception,brain);
                for(int i=0;i<written;i++)
                {
                    var candidate=_perceptionBuffer[i];
                    if(candidate.ActorId!=id) continue;
                    bool visible = CombatActor.TryFindActive(id, out var selected) &&
                        HasLineOfSight(selected) && CanReachWithTheAttack(brain, selected);
                    _perceptionBuffer[i]=new PerceivedActor(id,candidate.PositionXZ,candidate.IsAlive,visible);
                    break;
                }
            }
            return perception;
        }

        /// <summary>
        /// Seeing past the corner of a block is not being able to attack past it. A charger that
        /// only asked for sight wound up, had no room to take the first step, and did that for
        /// as long as its target stood still. Asked before a charge starts, never during one.
        /// </summary>
        private bool CanReachWithTheAttack(in EnemyBrainConfig brain, CombatActor target)
        {
            if (_navigation == null) return true;
            Vector3 from = transform.position, delta = target.transform.position - from;
            if (_archetype.AttackMode == EnemyAttackMode.Projectile)
                return CombatPhysicsQuery.HasClearPath(from, target.transform.position, CombatProjectile.BaseRadiusUnits);
            if (!brain.UsesCharge || _state.ChargePhase != EnemyChargePhase.None) return true;

            // Up to contact, not up to the target: someone with their back to a wall stands
            // closer to it than a wider body can.
            delta.y = 0f;
            float distance = delta.magnitude, run = distance - brain.AttackRange;
            return run <= 0f || _navigation.CanTraverse(from, delta * (run / distance),
                Mathf.Max(0.08f, _character.radius * 0.9f));
        }

        private bool HasLineOfSight(CombatActor target) =>
            CombatPhysicsQuery.HasClearPath(transform.position, target.transform.position);

        /// <summary>
        /// Turns the intent into a hit. The brain decided to attack; it did not decide how much
        /// that costs the target, and nothing here touches health directly either.
        /// </summary>
        private void ExecuteAttack(int targetActorId)
        {
            if (!CombatActor.TryFindActive(targetActorId, out CombatActor target) ||
                !target.IsAlive || !_self.IsHostileTo(target))
                return;

            if (_navigation != null || _archetype.Brain.RequiresLineOfSight || _archetype.Brain.UsesCharge)
            {
                Vector3 delta = target.transform.position - transform.position;
                var planar = new Vector2(delta.x, delta.z);
                if (planar.sqrMagnitude > _archetype.Brain.AttackRange * _archetype.Brain.AttackRange ||
                    !HasLineOfSight(target))
                    return;
                if (_navigation != null && _archetype.WindupTicks > 0 &&
                    _archetype.AttackMode == EnemyAttackMode.Contact &&
                    planar.sqrMagnitude > 0.01f &&
                    Vector2.Dot(planar.normalized, _windupFacing) < _archetype.ContactFacingDot)
                    return;
            }

            var request = new DamageRequest
            {
                AdRatio = _archetype.AdRatio,
                Type = DamageType.Physical,
                CanCrit = false,
            };

            if (_archetype.AttackMode == EnemyAttackMode.Projectile)
                Fire(target, request);
            else
                Strike(target, request);
        }

        private void Strike(CombatActor target, in DamageRequest request)
        {
            DamageOutcome outcome = target.ReceiveDamage(request, _self.Stats, _self.RollCrit(request));
            if (outcome.Lifesteal.Total > 0f)
                _self.Heal(outcome.Lifesteal.Total);

            // A dodged, shielded, or lethal hit cannot apply a new movement penalty.
            if (!outcome.Nullified && outcome.HealthRemoved > 0f && target.IsAlive &&
                _archetype.ContactSlowMagnitude > 0f)
                target.ApplyStatus(StatusEffectId.Slow, _archetype.ContactSlowMagnitude,
                    durationTicksOverride: _archetype.ContactSlowTicks);

            // Enemies report their hits too. Nothing listens yet, but an enemy that could
            // never trigger an effect would be a rule that applies to one side only.
            _self.NotifyHitLanded(target, request, outcome, HitOrigin.Contact);
        }

        /// <summary>
        /// Fires a shot, through the same <see cref="CombatProjectile"/> the player uses - so it
        /// sweeps rather than tunnelling, stops on walls, and cannot hit the same target twice.
        /// <para>
        /// Uses the same runner-owned projectile pool as the player's ordinary shots.
        /// </para>
        /// </summary>
        private void Fire(CombatActor target, in DamageRequest request)
        {
            Vector3 direction = _navigation != null && _archetype.WindupTicks > 0
                ? new Vector3(_windupFacing.x, 0f, _windupFacing.y)
                : target.transform.position - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-4f)
                return;

            direction.Normalize();

            int count = _archetype.EffectiveProjectileCount;
            // A wider fan is area denial, not an unannounced 3x/5x damage multiplier.
            DamageRequest perShot = request.Scaled(1f / count);
            for (int i = 0; i < count; i++)
            {
                Vector3 aim = Quaternion.Euler(0f, _archetype.ProjectileAngleAt(i), 0f) * direction;
                var shot = ProjectilePool.Rent(_runner, $"NV Shot ({_archetype.DocumentId})",
                    transform.position, 0.3f, projectileMaterial);
                shot.Launch(_self, perShot, aim, _archetype.ProjectileSpeedUnitsPerSecond,
                    _archetype.ProjectileLifetimeTicks, maxTargets: 1);
            }
        }
    }
}
