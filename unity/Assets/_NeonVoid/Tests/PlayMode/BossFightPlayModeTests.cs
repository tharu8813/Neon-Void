using System.Collections;
using System.Collections.Generic;
using NeonVoid.Combat.Proc;
using NeonVoid.Combat.Status;
using NeonVoid.Combat.Stats;
using NeonVoid.Progression;
using NeonVoid.Combat;
using NeonVoid.Combat.AI;
using NeonVoid.Combat.Projectiles;
using NeonVoid.Missions;
using NeonVoid.Plugins;
using NeonVoid.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NeonVoid.Tests.PlayModeTests
{
    /// <summary>
    /// The 코어 워처 fought in a running scene.
    /// <para>
    /// <see cref="BossPatternTests"/> holds docs/01 section 3's contract on the data and the
    /// clock. What only a scene can show is the part the contract is actually for: that the
    /// telegraph is <b>dodgeable</b>, and that what it drew is what took the hit. An attack that
    /// re-aimed on the tick it resolved would pass every pure test and be unavoidable in play.
    /// </para>
    /// </summary>
    public sealed class BossFightPlayModeTests
    {
        private PrototypeArena _arena;
        private GameObject _bossObject;
        private CombatActor _boss;
        private AreaBossBrain _brain;

        [TearDown]
        public void TearDown()
        {
            if (_bossObject != null)
                UnityEngine.Object.Destroy(_bossObject);
            _arena?.Dispose();
            _arena = null;
            _bossObject = null;
            _boss = null;
            _brain = null;
        }

        /// <summary>
        /// A 코어 워처 four units in front of the player, with enough health to outlast the test
        /// and a player who cannot be killed by it - these tests are about where the attacks land,
        /// not about who wins.
        /// </summary>
        private IEnumerator Arena() => Arena(BossCatalog.CoreWatcher(), "코어 워처");

        /// <summary>The same arena with somebody else's boss standing in it.</summary>
        private IEnumerator Arena(BossPatternCycle cycle, string bossName)
        {
            _arena = PrototypeArena.Build();

            CombatStats playerStats = PrototypeArena.PlayerStats();
            playerStats.MaxHealth = 1_000_000f;
            _arena.Player.Configure(PrototypeArena.PlayerTeam, playerStats);

            _bossObject = _arena.Track(GameObject.CreatePrimitive(PrimitiveType.Capsule));
            _bossObject.name = bossName;
            _bossObject.transform.position = _arena.PlayerObject.transform.position + new Vector3(0f, 0f, 4f);

            CombatStats bossStats = CombatStats.StartingVaccine();
            bossStats.MaxHealth = 500_000f;
            _boss = _bossObject.AddComponent<CombatActor>();
            _boss.Configure(PrototypeArena.EnemyTeam, bossStats);

            _brain = _bossObject.AddComponent<AreaBossBrain>();
            _brain.Configure(_boss, _arena.Player);
            _brain.UseCycle(cycle);
            _brain.RefreshHostiles();

            yield return _arena.Tick(1);
        }

        [UnityTest]
        public IEnumerator BossFeedbackTracksOnlyLiveLocalHostilesAndReleasesOnDisableOrDefeat()
        {
            yield return Arena();
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            var host = _arena.Track(new GameObject("Boss feedback lifecycle"));
            host.SetActive(false);
            var feedback = host.AddComponent<ScreenShakeFeedback>();
            feedback.Configure(null, _arena.Player);
            host.SetActive(true);
            var hit = new DamageRequest { Flat = 1f, Type = DamageType.True };

            for (int i = 0; i < 3; i++)
            {
                _boss.ReceiveDamage(hit, _arena.Player.Stats);
                _boss.ReceiveDamage(hit, _arena.Player.Stats);
                Assert.AreEqual(1, feedback.TrackedBossCount, "duplicate hits must not duplicate listeners");
                _brain.enabled = false;
                Assert.AreEqual(0, feedback.TrackedBossCount);
                _boss.ReceiveDamage(hit, _arena.Player.Stats);
                Assert.AreEqual(0, feedback.TrackedBossCount, "disabled brain must not be watched");
                _brain.enabled = true;
            }

            _boss.ReceiveDamage(hit, _arena.Player.Stats);
            Assert.AreEqual(1, feedback.TrackedBossCount);
            feedback.enabled = false;
            Assert.AreEqual(0, feedback.TrackedBossCount);
            feedback.enabled = true;
            _boss.ReceiveDamage(hit, _arena.Player.Stats);
            Assert.AreEqual(1, feedback.TrackedBossCount);

            var ally = _arena.SpawnEnemyNear(_boss, "Friendly brain", 8f);
            ally.Configure(PrototypeArena.PlayerTeam, PrototypeArena.EnemyStats());
            ally.gameObject.AddComponent<AreaBossBrain>();
            ally.ReceiveDamage(hit, _arena.Player.Stats);
            Assert.AreEqual(1, feedback.TrackedBossCount, "allied brain must not subscribe");

            hit.Flat = _boss.Health.Max * 2f;
            _boss.ReceiveDamage(hit, _arena.Player.Stats);
            Assert.IsFalse(_boss.IsAlive);
            Assert.AreEqual(0, feedback.TrackedBossCount, "defeat must release even before map teardown");

            var next = _arena.SpawnEnemyNear(_arena.Player, "Next boss", 12f);
            next.gameObject.AddComponent<AreaBossBrain>();
            hit.Flat = 1f;
            next.ReceiveDamage(hit, _arena.Player.Stats);
            Assert.AreEqual(1, feedback.TrackedBossCount);
            UnityEngine.Object.Destroy(next.gameObject);
            yield return _arena.Tick(2);
            Assert.AreEqual(0, feedback.TrackedBossCount, "destroyed brain must not be retained");
        }

        /// <summary>Ticks until the boss has an attack on screen, or fails.</summary>
        private IEnumerator TickToTelegraph(int limit = 400)
        {
            for (int i = 0; i < limit; ++i)
            {
                if (_brain.TryGetTelegraph(out _))
                    yield break;

                yield return _arena.Tick(1);
            }

            Assert.Fail($"no telegraph in {limit} ticks; the boss is at {_brain.Cycle}");
        }

        /// <summary>Ticks until the attack now showing lands, or fails.</summary>
        private IEnumerator TickToResolve(int limit = 200)
        {
            for (int i = 0; i < limit; ++i)
            {
                yield return _arena.Tick(1);
                if (!_brain.TryGetTelegraph(out _))
                    yield break;
            }

            Assert.Fail($"the telegraph never resolved in {limit} ticks; the boss is at {_brain.Cycle}");
        }

        private Vector2 PlayerXZ
        {
            get
            {
                Vector3 at = _arena.PlayerObject.transform.position;
                return new Vector2(at.x, at.z);
            }
        }

        private void TeleportPlayer(Vector3 to)
        {
            Transform player = _arena.PlayerObject.transform;
            player.position = new Vector3(player.position.x, to.y, player.position.z);
            _arena.Driver.TeleportTo(new Vector2(to.x, to.z));
        }

        // --- P8 / D-008: test-only candidate prototypes, never granted or saved ----------------

        private enum Candidate { Baseline, Parallel, Overclock, Combined }

        private sealed class CandidateResult
        {
            public int Volleys, BranchShots, BranchHits, MainHits, BossResolutions, HazardHits;
            public int AttackInterval, ProcResolutions, ChainResolutions, CooldownBlocks;
            public int MinVolleyGap = int.MaxValue;
            public int CompilerReplays, Reboots;
            public float BossHealthLost, PlayerHealthLost, HazardDamagePerHit;
        }

        // Experimental magnitudes, not catalog entries or approved tuning.
        private const int CandidateTrialTicks = 480;
        private const int ParallelWindowTicks = 120;
        private const float ParallelDamageScale = 0.5f;
        private const float OverclockDamageMultiplier = 1.25f;
        private const float OverclockRateBonus = 1f;
        private const float OverclockHazardMultiplier = 1.5f;

        private static BossPatternCycle CandidateBoss(HardwareId hardware)
        {
            switch (hardware)
            {
                case HardwareId.Cpu: return BossCatalog.CoreWatcher();
                case HardwareId.Gpu: return AreaBossCatalog.RenderObserver();
                case HardwareId.Ram: return AreaBossCatalog.MemoryLich();
                case HardwareId.Ssd: return AreaBossCatalog.StreamInterceptor();
                case HardwareId.Hdd: return AreaBossCatalog.SectorColossus();
                default: throw new System.ArgumentOutOfRangeException(nameof(hardware));
            }
        }

        private IEnumerator CandidateTrial(Candidate candidate, CandidateResult report,
            HardwareId hardware = HardwareId.Cpu, bool stress = false, bool stagedAdapters = false)
        {
            bool parallel = candidate == Candidate.Parallel || candidate == Candidate.Combined;
            bool overclock = candidate == Candidate.Overclock || candidate == Candidate.Combined;
            yield return Arena(CandidateBoss(hardware), hardware.ToString());
            _arena.Procs.Loadout.Clear();
            _arena.Procs.PushPassivesToOwner();
            var stats = CombatStats.StartingVaccine();
            stats.MaxHealth = 100000;
            if (overclock)
            {
                stats.AttackDamage *= OverclockDamageMultiplier;
                stats.AttacksPerSecondBonus += OverclockRateBonus;
            }
            _arena.Player.Configure(PrototypeArena.PlayerTeam, stats);
            _arena.PlayerObject.transform.forward = Vector3.forward;

            // Use the actual regional geometry and cadence; only the trial changes damage.
            // A single station deliberately isolates damage from RAM's movement behaviour.
            var original = AreaHazards.For(hardware);
            float hazardDamage = original.Damage * (overclock ? OverclockHazardMultiplier : 1f);
            var shape = new AreaHazardShape(original.Kind, original.TelegraphTicks,
                original.ActiveTicks, original.RestTicks, original.RadiusUnits, hazardDamage,
                original.MovesBetweenCycles);
            var hazardObject = _arena.Track(new GameObject("P8 candidate hazard"));
            var hazard = hazardObject.AddComponent<AreaHazard>();
            hazard.Configure(shape, new[] { _arena.PlayerObject.transform.position }, 0, 1u);
            report.HazardDamagePerHit = hazardDamage;

            // Both branches share the real player's attribution and existing proc router.
            // There is no second CombatActor, reward source, or recursive ShotFired emission.
            var detonation = PluginCatalog.DetonationGlyph();
            var chain = PluginCatalog.ArcChain();
            var cards = stress
                ? new[] { detonation, chain, PluginCatalog.ThrottleAmplifier(),
                    PluginCatalog.SupportRound(), PluginCatalog.CorrosionMark() }
                : new[] { detonation };
            if (stress)
            {
                // A nearby stationary hostile gives G10 a real target to hop to.
                var neighbour = _arena.SpawnEnemyNear(_boss, "P8 chain target", 1.6f);
                var tough = PrototypeArena.EnemyStats();
                tough.MaxHealth = 500000;
                neighbour.Configure(PrototypeArena.EnemyTeam, tough);
            }
            foreach (var card in cards)
            {
                Assert.AreEqual(PluginGrantVerdict.Granted, _arena.Procs.Grant(card, out string reason), reason);
                if (!stress) continue;
                for (int level = PluginLevels.FirstLevel + 1; level <= PluginLevels.MaxLevelFor(card.ProposalId); level++)
                    Assert.AreEqual(PluginGrantVerdict.LevelledUp, _arena.Procs.Grant(card, out reason), reason);
                Assert.AreEqual(PluginLevels.MaxLevelFor(card.ProposalId),
                    _arena.Procs.Loadout.LevelOf(card.ProposalId));
            }
            int procBefore = _arena.Procs.ResolvedCountOf(detonation.EffectId);
            int chainBefore = _arena.Procs.ResolvedCountOf(chain.EffectId);
            int cooldownBefore = _arena.Procs.BlockedByInternalCooldown;
            long lastVolley = -1;
            long start = _arena.Runner.TickIndex;
            int ownerId = _arena.Player.ActorId;
            report.AttackInterval = _arena.Attacker.IntervalTicks;

            void OnVolley(Vector3 direction)
            {
                report.Volleys++;
                long tick = _arena.Runner.TickIndex;
                if (lastVolley >= 0)
                    report.MinVolleyGap = System.Math.Min(report.MinVolleyGap, (int)(tick - lastVolley));
                lastVolley = tick;
                if (!parallel || tick - start > ParallelWindowTicks) return;

                // Distinct origin, aimed at the same stationary boss, with its own normal
                // projectile ledger. This is a bounded geometry experiment, not an ability UI.
                var shot = _arena.Track(new GameObject("P8 parallel branch"));
                shot.transform.position = _arena.PlayerObject.transform.position +
                    Vector3.right * 1.2f + direction * 0.5f;
                Vector3 aim = _boss.transform.position - shot.transform.position;
                aim.y = 0;
                shot.AddComponent<CombatProjectile>().Launch(_arena.Player,
                    new DamageRequest { AdRatio = ParallelDamageScale, Type = DamageType.Physical },
                    aim.normalized, 15f, 60, 1, ParallelDamageScale);
                report.BranchShots++;
            }

            void OnHit(HitReport hit)
            {
                if (!hit.Landed) return;
                Assert.AreEqual(ownerId, hit.SourceActorId);
                if (hit.Origin != HitOrigin.Projectile || hit.TargetActorId != _boss.ActorId) return;
                if (Mathf.Approximately(hit.OnHitEffectScale, ParallelDamageScale))
                    report.BranchHits++;
                else
                    report.MainHits++;
            }

            void OnBossDamage(CombatActor actor, DamageOutcome outcome) => report.BossHealthLost += outcome.HealthRemoved;
            void OnPlayerDamage(CombatActor actor, DamageOutcome outcome) => report.PlayerHealthLost += outcome.HealthRemoved;
            void OnBossResolved(BossTelegraph attack) => report.BossResolutions++;
            _arena.Attacker.ShotFired += OnVolley;
            _arena.Player.HitLanded += OnHit;
            _boss.DamageTaken += OnBossDamage;
            _arena.Player.DamageTaken += OnPlayerDamage;
            _brain.AttackResolved += OnBossResolved;
            Physics.SyncTransforms();
            _arena.Attacker.enabled = true;
            try
            {
                if (stress)
                {
                    for (int frame = 0; frame < CandidateTrialTicks; frame++)
                    {
                        yield return _arena.Tick(1);
                        Assert.IsTrue(_arena.Player.IsAlive && _boss.IsAlive);
                        Assert.IsFalse(float.IsNaN(_arena.Player.Health.Current) ||
                            float.IsInfinity(_arena.Player.Health.Current));
                        Assert.LessOrEqual(_arena.Player.Health.Current, _arena.Player.Health.Max);
                        if (_arena.Procs.LastDrain != null)
                            Assert.IsTrue(_arena.Procs.LastDrain.CompletedWithinBudget);
                    }
                }
                else yield return _arena.Tick(CandidateTrialTicks);
                report.HazardHits = hazard.HitsDealt;
                report.ProcResolutions = _arena.Procs.ResolvedCountOf(detonation.EffectId) - procBefore;
                Assert.IsTrue(_boss.IsAlive);
                Assert.IsTrue(_arena.Player.IsAlive);
                Assert.Greater(report.BossResolutions, 0);
                Assert.Greater(report.HazardHits, 0);
                Assert.Greater(report.MainHits, 0);
                Assert.Greater(report.ProcResolutions, 0);
                Assert.Greater(report.BossHealthLost, 0);
                Assert.Greater(report.PlayerHealthLost, 0);
                Assert.IsFalse(float.IsNaN(report.BossHealthLost) || float.IsInfinity(report.BossHealthLost));
                Assert.IsFalse(float.IsNaN(report.PlayerHealthLost) || float.IsInfinity(report.PlayerHealthLost));
                Assert.AreEqual(cards.Length, _arena.Procs.Loadout.OwnedCount);
                report.ChainResolutions = _arena.Procs.ResolvedCountOf(chain.EffectId) - chainBefore;
                report.CooldownBlocks = _arena.Procs.BlockedByInternalCooldown - cooldownBefore;
                if (stress)
                {
                    Assert.Greater(report.ChainResolutions, 0);
                    Assert.Greater(report.CooldownBlocks, 0);
                    Assert.GreaterOrEqual(report.AttackInterval,
                        AttackRateMath.IntervalTicks(StatCaps.Draft().MaxAttacksPerSecond));
                    // This card subset has no burst or legendary conversion: ShotFired is
                    // one event per ordinary volley, even with the support round.
                    Assert.AreEqual(report.AttackInterval, report.MinVolleyGap);
                }
                if (parallel)
                {
                    Assert.Greater(report.BranchShots, 0);
                    Assert.Greater(report.BranchHits, 0);
                    Assert.LessOrEqual(report.BranchHits, report.BranchShots);
                    Assert.LessOrEqual(report.BranchShots, 1 + ParallelWindowTicks / report.AttackInterval);
                    Assert.Less(report.BranchShots, report.Volleys);
                }
            }
            finally
            {
                _arena.Attacker.enabled = false;
                _arena.Attacker.ShotFired -= OnVolley;
                _arena.Player.HitLanded -= OnHit;
                _boss.DamageTaken -= OnBossDamage;
                _arena.Player.DamageTaken -= OnPlayerDamage;
                _brain.AttackResolved -= OnBossResolved;
            }
            if (stagedAdapters)
            {
                // The remaining prototypes use independent adapters, not the live router.
                // End ordinary combat first, so no environmental hit can consume a one-HP fixture.
                hazard.enabled = false;
                _brain.enabled = false;
                yield return _arena.Tick(61); // settle branch projectiles (60-tick lifetime)
                RunStagedCandidates(report, chain, detonation);
            }
            Debug.Log($"P8 {hardware}/{candidate}: volleys={report.Volleys}, branch={report.BranchShots}/{report.BranchHits}, " +
                $"bossLoss={report.BossHealthLost}, playerLoss={report.PlayerHealthLost}, " +
                $"hazardHits={report.HazardHits}, bossResolutions={report.BossResolutions}, " +
                $"procs={report.ProcResolutions}/{report.ChainResolutions}, cooldownBlocks={report.CooldownBlocks}, " +
                $"compiler={report.CompilerReplays}, reboot={report.Reboots}");
        }

        [UnityTest]
        public IEnumerator ParallelCandidateAddsBoundedSecondOriginAgainstCpuBoss()
        {
            var baseline = new CandidateResult();
            yield return CandidateTrial(Candidate.Baseline, baseline);
            TearDown();
            yield return null;

            var parallel = new CandidateResult();
            yield return CandidateTrial(Candidate.Parallel, parallel);
            Assert.AreEqual(baseline.AttackInterval, parallel.AttackInterval);
            Assert.AreEqual(baseline.Volleys, parallel.Volleys);
            Assert.AreEqual(0, baseline.BranchShots);
            Assert.Greater(parallel.BranchShots, 0);
            Assert.Greater(parallel.BranchHits, 0);
            Assert.LessOrEqual(parallel.BranchHits, parallel.BranchShots);
            Assert.LessOrEqual(parallel.BranchShots, 1 + ParallelWindowTicks / parallel.AttackInterval);
            Assert.Less(parallel.BranchShots, parallel.Volleys, "the trial window must expire");
            Assert.Greater(parallel.BossHealthLost, baseline.BossHealthLost);
        }

        [UnityTest]
        public IEnumerator OverclockCandidateTradesBossDamageForActualHazardDamage()
        {
            var baseline = new CandidateResult();
            yield return CandidateTrial(Candidate.Baseline, baseline);
            TearDown();
            yield return null;

            var overclock = new CandidateResult();
            yield return CandidateTrial(Candidate.Overclock, overclock);
            Assert.Less(overclock.AttackInterval, baseline.AttackInterval);
            Assert.GreaterOrEqual(overclock.AttackInterval, 6); // Current draft 10 volleys/s cap.
            Assert.Greater(overclock.Volleys, baseline.Volleys);
            Assert.Greater(overclock.BossHealthLost, baseline.BossHealthLost);
            Assert.AreEqual(baseline.HazardHits, overclock.HazardHits);
            Assert.AreEqual(baseline.BossResolutions, overclock.BossResolutions);
            Assert.AreEqual(baseline.HazardDamagePerHit * OverclockHazardMultiplier,
                overclock.HazardDamagePerHit, 0.001f);
            Assert.Greater(overclock.PlayerHealthLost, baseline.PlayerHealthLost);
            Assert.AreEqual(0, overclock.BranchShots);
        }

        [UnityTest]
        public IEnumerator CombinedCandidatesWithMaxLevelCardsAcrossFiveRegionalBosses()
        {
            foreach (var hardware in new[] { HardwareId.Cpu, HardwareId.Gpu, HardwareId.Ram,
                         HardwareId.Ssd, HardwareId.Hdd })
            {
                var report = new CandidateResult();
                yield return CandidateTrial(Candidate.Combined, report, hardware, stress: true);
                Assert.Greater(report.BossResolutions, 0, hardware.ToString());
                Assert.Greater(report.HazardHits, 0, hardware.ToString());
                TearDown();
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator AllFourCandidateAdaptersCanBeExercisedInOneGpuArena()
        {
            var report = new CandidateResult();
            yield return CandidateTrial(Candidate.Combined, report, HardwareId.Gpu,
                stress: true, stagedAdapters: true);
            Assert.AreEqual(2, report.CompilerReplays);
            Assert.AreEqual(1, report.Reboots);
            Assert.IsTrue(_arena.Player.IsAlive);
            Assert.IsFalse(_arena.DeathDirector.Ledger.HasRegisteredDeath);
        }

        private void RunStagedCandidates(CandidateResult report, PluginDefinition chain,
            PluginDefinition explosion)
        {
            // In this fixture the observed production counters prove both cards resolved,
            // not their order. The following queue deliberately supplies its own order and
            // cooldowns; do not claim a live four-way proc/reboot implementation.
            Assert.Greater(report.ChainResolutions, 0);
            Assert.Greater(report.ProcResolutions, 0);
            var compiler = new CompilerPrototype();
            var guard = new ProcChainGuard();
            guard.Register(chain.Rule);
            guard.Register(explosion.Rule);
            guard.Register(ProcEffectRule.SingleUse(CompilerEffectId));
            var queue = new ProcQueue(guard);
            var definitions = new Dictionary<int, PluginDefinition>
            {
                { chain.EffectId, chain }, { explosion.EffectId, explosion }
            };
            int owner = _arena.Player.ActorId, target = _boss.ActorId;
            Assert.IsTrue(queue.TryEnqueue(chain.EffectId, owner, target, ProcChainPath.Root, 0).IsAllowed);
            Assert.IsTrue(queue.TryEnqueue(explosion.EffectId, owner, target, ProcChainPath.Root, 0).IsAllowed);
            var original = queue.Drain((evt, q) =>
            {
                _boss.ReceiveDamage(definitions[evt.EffectId].Damage, _arena.Player.Stats);
                compiler.ObserveResolved(evt.EffectId, replay: false);
            });
            Assert.AreEqual(2, original.Resolved);
            var order = new List<int>();
            var replay = ReplayPair(compiler, queue, definitions,
                System.Math.Max(chain.Rule.InternalCooldownTicks, explosion.Rule.InternalCooldownTicks), order);
            CollectionAssert.AreEqual(new[] { chain.EffectId, explosion.EffectId }, order);
            Assert.AreEqual(1, replay.BlockedByCycle);
            Assert.IsTrue(replay.CompletedWithinBudget);
            Assert.IsFalse(compiler.Ready);
            report.CompilerReplays = order.Count;

            Assert.IsFalse(_arena.DeathDirector.HasCommitService);
            _arena.Player.Shields.Clear();
            var reboot = new RebootPrototype();
            var saved = reboot.ReceiveFixtureHit(_arena.Player, _arena.Player.Health.Current + 100f,
                _arena.Runner.TickIndex);
            Assert.IsFalse(saved.Killed);
            Assert.AreEqual(1f, _arena.Player.Health.Current, 0.01f);
            Assert.IsFalse(reboot.Available);
            Assert.IsTrue(_arena.Player.Status.Has(StatusEffectId.AttackSpeedDown));
            Assert.AreEqual(RunDeathPhase.Alive, _arena.DeathDirector.Ledger.Phase);
            report.Reboots = 1;
        }

        // --- P8 / D-008: remaining candidates, isolated from production -------------------

        private sealed class CompilerPrototype
        {
            private int _first = -1, _second = -1;
            public bool Ready => _first >= 0 && _second >= 0;

            public void ObserveResolved(int effectId, bool replay)
            {
                if (replay || effectId < 0 || effectId == _second) return;
                if (_second >= 0) _first = _second;
                _second = effectId;
            }

            public bool TryConsume(out int first, out int second)
            {
                first = _first;
                second = _second;
                if (!Ready) return false;
                _first = _second = -1;
                return true;
            }
        }

        // Synthetic dispatcher using real queue and authored damage, not the spatial
        // chain/explosion handlers of PluginProcDirector.
        private const int CompilerEffectId = 900008;
        private const float ReplayScale = 0.5f;

        private ProcDrainReport ReplayPair(CompilerPrototype compiler, ProcQueue queue,
            Dictionary<int, PluginDefinition> definitions, long tick, List<int> order)
        {
            Assert.IsTrue(compiler.TryConsume(out int first, out int second));
            int owner = _arena.Player.ActorId, target = _boss.ActorId;
            Assert.IsTrue(queue.TryEnqueue(CompilerEffectId, owner, target,
                ProcChainPath.Root, tick).IsAllowed);
            return queue.Drain((evt, q) =>
            {
                if (evt.EffectId == CompilerEffectId)
                {
                    q.TryEnqueue(first, owner, target, evt.ChildPath, tick,
                        onHitEffectScale: ReplayScale);
                    return;
                }

                order.Add(evt.EffectId);
                compiler.ObserveResolved(evt.EffectId, replay: true);
                _boss.ReceiveDamage(definitions[evt.EffectId].Damage.Scaled(evt.OnHitEffectScale),
                    _arena.Player.Stats, critRolled: false);
                if (evt.EffectId == first)
                    q.TryEnqueue(second, owner, target, evt.ChildPath, tick,
                        onHitEffectScale: ReplayScale);
                else
                    Assert.AreEqual(ProcVerdict.BlockedByCycle,
                        q.TryEnqueue(CompilerEffectId, owner, target, evt.ChildPath, tick).Verdict);
            });
        }

        [UnityTest]
        public IEnumerator CompilerCandidateReplaysDistinctEffectsInOrderWithoutRearming()
        {
            yield return Arena();
            _arena.WithoutPlugins();
            _brain.enabled = false;
            var chain = PluginCatalog.ArcChain();
            var explosion = PluginCatalog.DetonationGlyph();
            var definitions = new Dictionary<int, PluginDefinition>
            {
                { chain.EffectId, chain }, { explosion.EffectId, explosion }
            };
            var guard = new ProcChainGuard();
            guard.Register(chain.Rule);
            guard.Register(explosion.Rule);
            guard.Register(ProcEffectRule.SingleUse(CompilerEffectId));
            var queue = new ProcQueue(guard);
            var compiler = new CompilerPrototype();
            int owner = _arena.Player.ActorId, target = _boss.ActorId;

            void ResolveOriginal(long tick)
            {
                Assert.IsTrue(queue.TryEnqueue(chain.EffectId, owner, target, ProcChainPath.Root, tick).IsAllowed);
                Assert.IsTrue(queue.TryEnqueue(explosion.EffectId, owner, target, ProcChainPath.Root, tick).IsAllowed);
                var original = queue.Drain((evt, q) =>
                {
                    _boss.ReceiveDamage(definitions[evt.EffectId].Damage, _arena.Player.Stats);
                    compiler.ObserveResolved(evt.EffectId, replay: false);
                });
                Assert.AreEqual(2, original.Resolved);
                Assert.IsTrue(compiler.Ready);
            }

            ResolveOriginal(0);
            float before = _boss.Health.Current;
            var order = new List<int>();
            var refused = ReplayPair(compiler, queue, definitions, 1, order);
            Assert.AreEqual(1, refused.BlockedByInternalCooldown);
            Assert.IsEmpty(order);
            Assert.AreEqual(before, _boss.Health.Current);
            Assert.IsFalse(compiler.Ready);

            int readyTick = System.Math.Max(chain.Rule.InternalCooldownTicks, explosion.Rule.InternalCooldownTicks);
            Assert.Greater(readyTick, 1);
            ResolveOriginal(readyTick);
            before = _boss.Health.Current;
            var replayed = ReplayPair(compiler, queue, definitions, 2L * readyTick, order);
            CollectionAssert.AreEqual(new[] { chain.EffectId, explosion.EffectId }, order);
            Assert.AreEqual(3, replayed.Resolved);
            Assert.AreEqual(1, replayed.BlockedByCycle);
            Assert.IsTrue(replayed.CompletedWithinBudget);
            Assert.AreEqual(0, queue.PendingCount);
            Assert.IsFalse(compiler.TryConsume(out _, out _));
            Assert.Greater(before - _boss.Health.Current, 0f);
            Debug.Log($"P8 compiler replay: damage={before - _boss.Health.Current}, {replayed}");
        }

        [UnityTest]
        public IEnumerator CompilerCandidateNeedsTwoDistinctOrdinaryResolutions()
        {
            var compiler = new CompilerPrototype();
            compiler.ObserveResolved(10, false);
            compiler.ObserveResolved(10, false);
            compiler.ObserveResolved(17, true);
            Assert.IsFalse(compiler.Ready);
            compiler.ObserveResolved(17, false);
            compiler.ObserveResolved(12, false);
            Assert.IsTrue(compiler.TryConsume(out int first, out int second));
            Assert.AreEqual(17, first);
            Assert.AreEqual(12, second);
            Assert.IsFalse(compiler.TryConsume(out _, out _));
            yield return null;
        }

        // Controlled flat true damage only. Never installed in the real damage pipeline.
        private sealed class RebootPrototype
        {
            public bool Available { get; private set; } = true;
            public const int PenaltyTicks = 120;
            public const float PenaltyFraction = 0.5f;

            public DamageOutcome ReceiveFixtureHit(CombatActor actor, float flat, long tick)
            {
                Assert.IsTrue(flat > 0 && !float.IsInfinity(flat) && !float.IsNaN(flat));
                var attacker = CombatStats.StartingVaccine();
                var request = new DamageRequest { Flat = flat, Type = DamageType.True };
                Assert.AreEqual(0f, attacker.LowHealthDamageBonusPercent);
                for (int i = 0; i < actor.Shields.LayerCount; i++)
                    Assert.AreEqual(ShieldLayer.Never, actor.Shields.LayerAt(i).ExpiresAtTick);
                float remaining = System.Math.Max(0f, flat - actor.Shields.Total);
                bool prevent = Available && actor.IsAlive &&
                    !actor.Status.Has(StatusEffectId.Invulnerable) && remaining >= actor.Health.Current;
                if (prevent)
                {
                    Available = false;
                    float keptHealth = System.Math.Min(1f, actor.Health.Current);
                    actor.Shields.Grant("test-only.reboot", remaining - actor.Health.Current + keptHealth, tick, 1);
                }
                DamageOutcome result = actor.ReceiveDamage(request, attacker, isOnHitEvent: false);
                if (prevent)
                    actor.ApplyStatus(StatusEffectId.AttackSpeedDown, PenaltyFraction,
                        durationTicksOverride: PenaltyTicks);
                return result;
            }
        }

        [UnityTest]
        public IEnumerator RebootCandidateProtectsOneLethalHitBeforeDeathRegistration()
        {
            _arena = PrototypeArena.Build();
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            Assert.IsFalse(_arena.DeathDirector.HasCommitService, "test must not access permanent data");
            var actor = _arena.Player;
            actor.Configure(PrototypeArena.PlayerTeam, CombatStats.StartingVaccine());
            actor.Shields.Clear();
            var reboot = new RebootPrototype();
            int deathEvents = 0, revivals = 0;
            actor.Died += _ => deathEvents++;
            actor.Revived += _ => revivals++;
            int interval = _arena.Attacker.IntervalTicks;
            long tick = _arena.Runner.TickIndex;

            actor.Shields.Grant("fixture", 20f, tick, 0);
            Assert.AreEqual(0f, reboot.ReceiveFixtureHit(actor, 10f, tick).HealthRemoved);
            Assert.IsTrue(reboot.Available);
            actor.Shields.Clear();
            actor.ApplyStatus(StatusEffectId.Invulnerable, 1f, durationTicksOverride: 60);
            Assert.IsTrue(reboot.ReceiveFixtureHit(actor, 200f, tick).Nullified);
            Assert.IsTrue(reboot.Available);
            actor.Status.Remove(StatusEffectId.Invulnerable);
            Assert.IsFalse(reboot.ReceiveFixtureHit(actor, 10f, tick).Killed);
            Assert.IsTrue(reboot.Available);

            DamageOutcome saved = reboot.ReceiveFixtureHit(actor, 200f, tick);
            Assert.IsFalse(saved.Killed);
            Assert.IsTrue(actor.IsAlive);
            Assert.AreEqual(1f, actor.Health.Current, 0.001f);
            Assert.IsFalse(reboot.Available);
            Assert.AreEqual(0, deathEvents);
            Assert.AreEqual(0, revivals);
            Assert.AreEqual(RunDeathPhase.Alive, _arena.DeathDirector.Ledger.Phase);
            Assert.IsFalse(_arena.DeathDirector.Ledger.HasRegisteredDeath);
            Assert.IsTrue(actor.Status.Has(StatusEffectId.AttackSpeedDown));
            Assert.Greater(_arena.Attacker.IntervalTicks, interval);
            Assert.AreEqual(0f, actor.Shields.Total, 0.001f);
            yield return _arena.Tick(RebootPrototype.PenaltyTicks + 1);
            Assert.IsFalse(actor.Status.Has(StatusEffectId.AttackSpeedDown));
            Assert.AreEqual(interval, _arena.Attacker.IntervalTicks);

            Assert.IsTrue(reboot.ReceiveFixtureHit(actor, 200f, _arena.Runner.TickIndex).Killed);
            Assert.IsFalse(actor.IsAlive);
            Assert.AreEqual(1, deathEvents);
            Assert.AreEqual(0, revivals);
            Assert.IsTrue(_arena.DeathDirector.Ledger.HasRegisteredDeath);
            Assert.AreEqual(RunDeathPhase.AwaitingCommit, _arena.DeathDirector.Ledger.Phase);
            Assert.IsFalse(_arena.DeathDirector.Ledger.MayReleaseResults);
            Assert.IsFalse(_arena.DeathDirector.HasCommitService);
        }

        // --- the telegraph ----------------------------------------------------------------

        [UnityTest]
        public IEnumerator FloorWarningUsesCapturedAttackAndHidesWhenBrainStops()
        {
            yield return Arena();
            var visual = _bossObject.AddComponent<BossTelegraphVisual>();
            visual.Configure(0f);
            yield return TickToTelegraph();
            visual.Refresh();
            Assert.IsTrue(_brain.TryGetTelegraph(out BossTelegraph warning));
            var marker = GameObject.Find("Boss attack warning");
            Assert.IsNotNull(marker);
            var renderer = marker.GetComponent<MeshRenderer>();
            Assert.IsTrue(renderer.enabled);
            Assert.AreEqual("NeonVoid/BossTelegraph", renderer.sharedMaterial.shader.name);
            Assert.IsEmpty(marker.GetComponentsInChildren<Collider>());
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            Assert.AreEqual(new Vector4(warning.OriginXZ.x, warning.OriginXZ.y,
                warning.FacingXZ.x, warning.FacingXZ.y), block.GetVector("_OriginFacing"));
            Assert.AreEqual(warning.Pattern.RangeUnits, block.GetVector("_ShapeData").y);

            _bossObject.transform.position += Vector3.right * 2f;
            TeleportPlayer(_arena.PlayerObject.transform.position + Vector3.left * 3f);
            yield return _arena.Tick(2);
            visual.Refresh();
            Assert.AreEqual(warning.OriginXZ.x, marker.transform.position.x, 0.001f);
            Assert.AreEqual(warning.OriginXZ.y, marker.transform.position.z, 0.001f);
            renderer.GetPropertyBlock(block);
            Assert.Greater(block.GetVector("_WarningData").z, 0f);
            Assert.AreEqual(warning.FacingXZ.x, block.GetVector("_OriginFacing").z, 0.001f);

            _brain.enabled = false;
            visual.Refresh();
            Assert.IsFalse(renderer.enabled);
            _brain.enabled = true;
            visual.Refresh();
            Assert.IsTrue(renderer.enabled);
            yield return TickToResolve();
            visual.Refresh();
            Assert.IsFalse(renderer.enabled);
        }

        [UnityTest]
        public IEnumerator RegionalWarningHasItsOwnProgressAndMarker()
        {
            yield return Arena();
            var visual = _bossObject.AddComponent<BossTelegraphVisual>();
            for (int i = 0; i < BossCatalog.DraftCoreWatcherOverheatIntervalTicks + 200; ++i)
            {
                if (_brain.TryGetGimmickTelegraph(out _))
                    break;
                yield return _arena.Tick(1);
            }
            Assert.IsTrue(_brain.TryGetGimmickTelegraph(out BossTelegraph first));
            visual.Refresh();
            var marker = GameObject.Find("Boss regional warning");
            Assert.IsNotNull(marker);
            var renderer = marker.GetComponent<MeshRenderer>();
            Assert.IsTrue(renderer.enabled);
            yield return _arena.Tick(2);
            visual.Refresh();
            Assert.IsTrue(_brain.TryGetGimmickTelegraph(out BossTelegraph next));
            Assert.Greater(next.Progress, first.Progress);
            Assert.AreEqual(first.OriginXZ, next.OriginXZ);
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            Assert.AreEqual(1f, block.GetVector("_WarningData").w);
            Assert.AreEqual(next.Progress, block.GetVector("_WarningData").z, 0.001f);
            PrototypeArena.Kill(_boss);
            visual.Refresh();
            Assert.IsFalse(renderer.enabled);
        }

        [UnityTest]
        public IEnumerator NothingLandsBeforeTheWarningIsUp()
        {
            // docs/01's 입장 예고: the boss is announced before it can hurt anybody.
            yield return Arena();
            float full = _arena.Player.Health.Current;

            yield return _arena.Tick(BossPatternCycle.DraftEntranceTicks - 2);

            Assert.AreEqual(full, _arena.Player.Health.Current, "the boss hit during its own entrance");
            Assert.AreEqual(BossPhase.Entering, _brain.Cycle.Phase);
        }

        [UnityTest]
        public IEnumerator TheAttackLandsOnThePlayerWhoStoodStill()
        {
            yield return Arena();
            yield return TickToTelegraph();

            Assert.IsTrue(_brain.TryGetTelegraph(out BossTelegraph telegraph));
            Assert.IsTrue(telegraph.Covers(PlayerXZ), "the first pattern was not aimed at the player");

            float before = _arena.Player.Health.Current;
            yield return TickToResolve();

            Assert.Less(_arena.Player.Health.Current, before, "the telegraphed attack never landed");
        }

        [UnityTest]
        public IEnumerator CapturedBossAttackUsesCurrentActiveHostilesWithoutReaiming()
        {
            yield return Arena();
            yield return TickToTelegraph();
            Assert.IsTrue(_brain.TryGetTelegraph(out BossTelegraph warning));
            Assert.IsTrue(warning.Covers(PlayerXZ));
            Vector3 at = _arena.Player.transform.position;

            CombatActor MakeVictim(string label)
            {
                var go = _arena.Track(new GameObject(label));
                go.transform.position = at;
                var actor = go.AddComponent<CombatActor>();
                actor.Configure(PrototypeArena.PlayerTeam, CombatStats.StartingVaccine());
                return actor;
            }
            var late = MakeVictim("late hostile");
            var disabled = MakeVictim("disabled hostile");
            var changed = MakeVictim("changed team");
            disabled.gameObject.SetActive(false);
            changed.Configure(PrototypeArena.EnemyTeam, CombatStats.StartingVaccine());
            float lateBefore = late.Health.Current, disabledBefore = disabled.Health.Current,
                changedBefore = changed.Health.Current;
            yield return TickToResolve();

            Assert.Less(late.Health.Current, lateBefore);
            Assert.AreEqual(disabledBefore, disabled.Health.Current);
            Assert.AreEqual(changedBefore, changed.Health.Current);
        }

        [UnityTest]
        public IEnumerator SteppingOutOfTheTelegraphDodgesIt()
        {
            // The point of the whole contract. If this fails, every telegraph in the game is
            // decoration.
            yield return Arena();
            yield return TickToTelegraph();

            Assert.IsTrue(_brain.TryGetTelegraph(out BossTelegraph telegraph));
            Assert.IsTrue(telegraph.Covers(PlayerXZ), "the attack was not aimed at the player to begin with");

            // Well outside the fan's 9 units, which is what 0.8~1.5초 is for.
            TeleportPlayer(_bossObject.transform.position + new Vector3(40f, 1.1f, 0f));
            yield return _arena.Tick(1);

            Assert.IsFalse(telegraph.Covers(PlayerXZ), "the player did not actually leave the shape");

            float before = _arena.Player.Health.Current;
            yield return TickToResolve();

            Assert.AreEqual(
                before, _arena.Player.Health.Current,
                "the attack followed the player, so its warning meant nothing");
        }

        [UnityTest]
        public IEnumerator WhatTheTelegraphDrewIsWhatTookTheHit()
        {
            // docs/01: 전조 시각 표시와 실제 충돌 볼륨이 일치. Asserted as an agreement between the
            // stored telegraph and the health bar, over several patterns - a single pattern could
            // agree by luck.
            yield return Arena();

            for (int attack = 0; attack < 4; ++attack)
            {
                yield return TickToTelegraph();
                Assert.IsTrue(_brain.TryGetTelegraph(out BossTelegraph telegraph));

                // Alternate standing in it and stepping out of it, so both answers are exercised.
                if (attack % 2 == 1)
                    TeleportPlayer(_bossObject.transform.position + new Vector3(40f, 1.1f, 0f));
                else
                    TeleportPlayer(_bossObject.transform.position + new Vector3(0f, 1.1f, 2f));

                yield return _arena.Tick(1);
                bool covered = telegraph.Covers(PlayerXZ);

                float before = _arena.Player.Health.Current;
                yield return TickToResolve();
                bool hurt = _arena.Player.Health.Current < before;

                Assert.AreEqual(
                    covered, hurt,
                    $"{telegraph.Pattern.Name}: the telegraph said {covered} and the health bar said {hurt}");
            }
        }

        [UnityTest]
        public IEnumerator GpuPrecisionZoneCapturesGroundAndHitsOnlyThoseWhoStay()
        {
            yield return Arena(AreaBossCatalog.RenderObserver(), "렌더 옵저버");
            _arena.WithoutPlugins();
            for (int i = 0; i < 3; ++i)
            {
                yield return TickToTelegraph();
                if (_brain.TryGetTelegraph(out BossTelegraph next) && next.Pattern.TargetGround)
                    break;
                yield return TickToResolve();
            }
            Assert.IsTrue(_brain.TryGetTelegraph(out BossTelegraph warning));
            Assert.IsTrue(warning.Pattern.TargetGround);
            Assert.AreEqual("정밀 장판", warning.Pattern.Name);
            Assert.AreEqual(PlayerXZ, warning.OriginXZ);
            Assert.AreEqual(Vector2.zero, warning.FacingXZ);
            Vector3 captured = _arena.Player.transform.position;
            var dummyObject = _arena.Track(new GameObject("stayed in precision zone"));
            dummyObject.transform.position = captured;
            var dummy = dummyObject.AddComponent<CombatActor>();
            dummy.Configure(PrototypeArena.PlayerTeam, CombatStats.StartingVaccine());

            TeleportPlayer(captured + Vector3.right * (warning.Pattern.RangeUnits + 2f));
            yield return _arena.Tick(1);
            Assert.IsTrue(_brain.TryGetTelegraph(out BossTelegraph afterMove));
            Assert.AreEqual(warning.OriginXZ, afterMove.OriginXZ);
            Assert.IsFalse(afterMove.Covers(PlayerXZ));
            float playerBefore = _arena.Player.Health.Current;
            float dummyBefore = dummy.Health.Current;
            yield return TickToResolve();
            Assert.AreEqual(playerBefore, _arena.Player.Health.Current);
            Assert.Less(dummy.Health.Current, dummyBefore);
        }

        [UnityTest]
        public IEnumerator ARingIsAimedAtTheBossAndNotAtThePlayer()
        {
            // A ring has no facing, and the brain gives it none. If it were aimed, a bug in the
            // aiming could move a ring's coverage with nothing looking wrong.
            yield return Arena();

            for (int i = 0; i < 1200; ++i)
            {
                if (_brain.TryGetTelegraph(out BossTelegraph telegraph)
                    && telegraph.Pattern.Shape == BossPatternShape.Ring)
                {
                    Vector3 at = _bossObject.transform.position;
                    Assert.AreEqual(at.x, telegraph.OriginXZ.x, 0.01f, "the ring is not centred on the boss");
                    Assert.AreEqual(at.z, telegraph.OriginXZ.y, 0.01f);
                    Assert.AreEqual(Vector2.zero, telegraph.FacingXZ, "a ring was given a facing");
                    yield break;
                }

                yield return _arena.Tick(1);
            }

            Assert.Fail($"no ring pattern in 1200 ticks; the boss is at {_brain.Cycle}");
        }

        // --- 지역 기믹 --------------------------------------------------------------------

        [UnityTest]
        public IEnumerator TheOverheatAnnouncesItselfAndSparesTheMiddleOfTheRoom()
        {
            // 주기적 과열, from the boss's own position, with its safe spot beside it - so the
            // arena's hazard pushes the player toward the thing trying to kill them.
            yield return Arena();

            BossTelegraph gimmick = default;
            bool found = false;
            for (int i = 0; i < BossCatalog.DraftCoreWatcherOverheatIntervalTicks + 200 && !found; ++i)
            {
                if (_brain.TryGetGimmickTelegraph(out gimmick))
                    found = true;
                else
                    yield return _arena.Tick(1);
            }

            Assert.IsTrue(found, $"the 기믹 never announced itself; the boss is at {_brain.Cycle}");
            Assert.IsTrue(gimmick.IsGimmick);
            Assert.AreEqual("주기적 과열", gimmick.Pattern.Name);

            Vector3 bossAt = _bossObject.transform.position;
            Assert.AreEqual(bossAt.x, gimmick.OriginXZ.x, 0.01f);
            Assert.IsFalse(
                gimmick.Covers(new Vector2(bossAt.x + 2f, bossAt.z)), "the safe middle is not safe");
            Assert.IsTrue(
                gimmick.Covers(new Vector2(bossAt.x + 15f, bossAt.z)), "out in the room is not dangerous");
        }

        // --- the end ----------------------------------------------------------------------

        [UnityTest]
        public IEnumerator ADeadBossStopsFighting()
        {
            yield return Arena();
            yield return TickToTelegraph();

            PrototypeArena.Kill(_boss);
            yield return _arena.Tick(2);

            Assert.IsFalse(_boss.IsAlive);
            Assert.AreEqual(BossActivity.Finished, _brain.Cycle.Activity);
            Assert.IsFalse(_brain.TryGetTelegraph(out _), "a dead boss still has an attack on screen");

            float after = _arena.Player.Health.Current;
            yield return _arena.Tick(240);

            Assert.AreEqual(after, _arena.Player.Health.Current, "a dead boss kept attacking");
        }
    
        // --- the other four areas' bosses --------------------------------------------------

        /// <summary>Ticks until the named pattern is the one on screen, or fails.</summary>
        private IEnumerator TickToTelegraphOf(string patternName, int limit = 1200)
        {
            for (int i = 0; i < limit; ++i)
            {
                if (_brain.TryGetTelegraph(out BossTelegraph showing)
                    && showing.Pattern.Name == patternName)
                {
                    yield break;
                }

                yield return _arena.Tick(1);
            }

            Assert.Fail($"'{patternName}' never came up in {limit} ticks; the boss is at {_brain.Cycle}");
        }

        [UnityTest]
        public IEnumerator TheSafeWedgeIsSafeInARunningScene()
        {
            // docs/01 gives the GPU a 회전 팬형 안전 영역, and the sign on that is the one thing
            // about it that can be wrong in a way no pure test would notice: an inverted shape
            // that is drawn as a safe place and resolves as a dangerous one would kill the
            // player for doing exactly what the telegraph asked.
            yield return Arena(AreaBossCatalog.RenderObserver(), "렌더 옵저버");
            yield return TickToTelegraphOf(AreaBossCatalog.RotatingSafeFan().Name);

            Assert.IsTrue(_brain.TryGetTelegraph(out BossTelegraph wedge));
            Vector3 bossAt = _bossObject.transform.position;

            // Three units along the wedge's own facing, which the telegraph captured when it
            // went up - not wherever the player happens to be now.
            var inside = new Vector3(
                wedge.OriginXZ.x + (wedge.FacingXZ.x * 3f), _arena.PlayerObject.transform.position.y,
                wedge.OriginXZ.y + (wedge.FacingXZ.y * 3f));

            // Two points that bracket the shape: just outside the wedge but inside the disc is
            // the attack, and far enough away is not. An inverted shape with no outer edge
            // would make the second one dangerous, and there would be nowhere to run to.
            Assert.IsTrue(
                wedge.Covers(wedge.OriginXZ - (wedge.FacingXZ * 3f)),
                "inside the disc and outside the wedge is supposed to be the attack");
            Assert.IsFalse(
                wedge.Covers(new Vector2(bossAt.x, bossAt.z + 100f)),
                "the attack reaches the far side of the room, so running does not work");

            TeleportPlayer(inside);
            yield return _arena.Tick(1);
            Assert.IsFalse(wedge.Covers(PlayerXZ), "the player is not standing in the safe wedge");

            float before = _arena.Player.Health.Current;
            yield return TickToResolve();

            Assert.AreEqual(before, _arena.Player.Health.Current, 0.01f, "standing in the safe wedge was punished");
        }

        [UnityTest]
        public IEnumerator StandingOutsideTheSafeWedgeIsNot()
        {
            yield return Arena(AreaBossCatalog.RenderObserver(), "렌더 옵저버");
            yield return TickToTelegraphOf(AreaBossCatalog.RotatingSafeFan().Name);

            Assert.IsTrue(_brain.TryGetTelegraph(out BossTelegraph wedge));

            // Directly behind the wedge's facing, which is inside the dangerous disc and
            // outside the safe cut-out.
            var outside = new Vector3(
                wedge.OriginXZ.x - (wedge.FacingXZ.x * 3f), _arena.PlayerObject.transform.position.y,
                wedge.OriginXZ.y - (wedge.FacingXZ.y * 3f));

            TeleportPlayer(outside);
            yield return _arena.Tick(1);
            Assert.IsTrue(wedge.Covers(PlayerXZ), "the test is not standing where it thinks");

            float before = _arena.Player.Health.Current;
            yield return TickToResolve();

            Assert.Less(_arena.Player.Health.Current, before, "the safe-inside attack hit nobody");
        }

        [UnityTest]
        public IEnumerator EveryAreaBossOpensAndAttacksInAScene()
        {
            // Each of the five is built from its own row of docs/01 and none is another's in a
            // different colour. What a scene adds is that each one actually runs: a cycle that
            // validated and then never telegraphed would pass every pure test.
            foreach (NeonVoid.Missions.HardwareId hardware in NeonVoid.Missions.HardwareIds.All)
            {
                BossPatternCycle cycle = NeonVoid.Missions.AreaWorldBuilder.CycleFor(hardware);
                string who = NeonVoid.Missions.AreaWorldBuilder.BossNameFor(hardware);

                yield return Arena(cycle, who);
                yield return TickToTelegraph();

                Assert.IsTrue(_brain.TryGetTelegraph(out BossTelegraph showing), who);
                Assert.IsNotEmpty(showing.Pattern.Name, who);

                TearDown();
            }
        }
    }
}
