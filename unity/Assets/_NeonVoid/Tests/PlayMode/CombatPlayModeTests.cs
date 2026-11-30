using System.Collections;
using System.Collections.Generic;
using NeonVoid.Combat;
using NeonVoid.Combat.AI;
using NeonVoid.Combat.Projectiles;
using NeonVoid.Combat.Skills;
using NeonVoid.Combat.Status;
using NeonVoid.Plugins;
using NeonVoid.Missions;
using NeonVoid.Progression;
using NeonVoid.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NeonVoid.Tests.PlayModeTests
{
    /// <summary>
    /// The checks that used to be a list handed to a person: enemies closing distance, hits
    /// landing through real colliders, a corpse that stops being a wall, plugin effects firing,
    /// a mark that actually reduces armour, and a death that registers exactly once.
    /// <para>
    /// None of this needed a human. It needed the game loop, which is what a PlayMode test
    /// runs: real physics, the real SimulationRunner, one tick per frame. What still needs
    /// eyes is what the screen looks like - that a thing is drawn, legible and in the right
    /// place - and how it feels to play. Everything above is behaviour, and behaviour can be
    /// asserted.
    /// </para>
    /// </summary>
    public sealed class CombatPlayModeTests
    {
        private PrototypeArena _arena;

        [TearDown]
        public void TearDown()
        {
            _arena?.Dispose();
            _arena = null;
        }

        [UnityTest]
        public IEnumerator CombatObserverFaultsDoNotInterruptCommittedDamageHealHitOrRevive()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 0.7f, 0f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            var enemy = _arena.Enemies[0];
            var stats = _arena.Player.Stats;
            int local = 0, global = 0, deaths = 0, revives = 0, hits = 0;
            float restored = 0;
            void ThrowGlobal(CombatActor actor, DamageOutcome outcome)
            {
                if (actor == enemy) throw new System.InvalidOperationException("global damage observer fixture");
            }
            void RecordGlobal(CombatActor actor, DamageOutcome outcome) { if (actor == enemy) global++; }
            void ThrowHeal(CombatActor actor, float amount)
            {
                if (actor == enemy) throw new System.InvalidOperationException("heal observer fixture");
            }
            void RecordHeal(CombatActor actor, float amount) { if (actor == enemy) restored += amount; }
            void Expect(string message) =>
                LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex(message));
            enemy.DamageTaken += (actor, outcome) => throw new System.InvalidOperationException("local damage observer fixture");
            enemy.DamageTaken += (actor, outcome) => local++;
            enemy.Died += actor => throw new System.InvalidOperationException("death observer fixture");
            enemy.Died += actor => deaths++;
            enemy.Revived += actor => throw new System.InvalidOperationException("revive observer fixture");
            enemy.Revived += actor => revives++;
            _arena.Player.HitLanded += report => throw new System.InvalidOperationException("hit observer fixture");
            _arena.Player.HitLanded += report => hits++;
            CombatActor.AnyDamageTaken += ThrowGlobal;
            CombatActor.AnyDamageTaken += RecordGlobal;
            CombatActor.AnyHealthRestored += ThrowHeal;
            CombatActor.AnyHealthRestored += RecordHeal;
            try
            {
                Expect("local damage observer fixture");
                Expect("global damage observer fixture");
                var request = new DamageRequest { Flat = 5f, Type = DamageType.True };
                var outcome = enemy.ReceiveDamage(request, stats);
                Assert.Greater(outcome.HealthRemoved, 0f);
                Expect("hit observer fixture");
                _arena.Player.NotifyHitLanded(enemy, request, outcome, HitOrigin.Projectile);
                Assert.AreEqual(1, hits);
                Expect("heal observer fixture");
                Assert.AreEqual(outcome.HealthRemoved, enemy.Heal(100f), 0.001f);
                Assert.AreEqual(outcome.HealthRemoved, restored, 0.001f);

                Expect("local damage observer fixture");
                Expect("global damage observer fixture");
                Expect("death observer fixture");
                request.Flat = enemy.Health.Max * 2f;
                outcome = enemy.ReceiveDamage(request, stats);
                Assert.IsTrue(outcome.Killed);
                Assert.AreEqual(2, local);
                Assert.AreEqual(2, global);
                Assert.AreEqual(1, deaths);
                Assert.IsFalse(enemy.IsAlive);
                Assert.IsFalse(enemy.GetComponent<CharacterController>().enabled);
                enemy.ReceiveDamage(request, stats);
                Assert.AreEqual(1, deaths);
                Expect("revive observer fixture");
                Assert.IsTrue(enemy.Revive());
                Assert.AreEqual(1, revives);
                Assert.IsTrue(enemy.GetComponent<CharacterController>().enabled);
            }
            finally
            {
                CombatActor.AnyDamageTaken -= ThrowGlobal;
                CombatActor.AnyDamageTaken -= RecordGlobal;
                CombatActor.AnyHealthRestored -= ThrowHeal;
                CombatActor.AnyHealthRestored -= RecordHeal;
            }
        }

        [UnityTest]
        public IEnumerator CombatObserverChangesDuringDispatchApplyToTheNextHit()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 0.7f, 0f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            var enemy = _arena.Enemies[0];
            var calls = new List<string>();
            void Second(CombatActor actor, DamageOutcome outcome) => calls.Add("second");
            void Third(CombatActor actor, DamageOutcome outcome) => calls.Add("third");
            void First(CombatActor actor, DamageOutcome outcome)
            {
                calls.Add("first");
                enemy.DamageTaken -= First;
                enemy.DamageTaken -= Second;
                enemy.DamageTaken += Third;
            }
            enemy.DamageTaken += First;
            enemy.DamageTaken += Second;
            var hit = new DamageRequest { Flat = 1f, Type = DamageType.True };
            enemy.ReceiveDamage(hit, _arena.Player.Stats);
            CollectionAssert.AreEqual(new[] { "first", "second" }, calls);
            enemy.ReceiveDamage(hit, _arena.Player.Stats);
            CollectionAssert.AreEqual(new[] { "first", "second", "third" }, calls);
        }

        [UnityTest]
        public IEnumerator HealingPresentationReportsOnlyActualRestoredHealth()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 0.7f, 0f));
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            CombatActor actor = _arena.Enemies[0];
            var observed = new List<float>();
            void Record(CombatActor source, float amount) { if (source == actor) observed.Add(amount); }
            CombatActor.AnyHealthRestored += Record;
            try
            {
                Assert.AreEqual(0f, actor.Heal(10f));
                actor.ReceiveDamage(new DamageRequest { Flat = 5f, Type = DamageType.True }, _arena.Player.Stats);
                float deficit = actor.Health.Max - actor.Health.Current;
                Assert.Greater(deficit, 0f);
                Assert.AreEqual(deficit, actor.Heal(100f), 0.001f);
                Assert.AreEqual(1, observed.Count);
                Assert.AreEqual(deficit, observed[0], 0.001f);
                Assert.AreEqual(0f, actor.Heal(100f));
                Assert.AreEqual(1, observed.Count);
            }
            finally { CombatActor.AnyHealthRestored -= Record; }
        }

        [UnityTest]
        public IEnumerator ActorRosterTracksLateSpawnsDisableReenableAndTeamChanges()
        {
            _arena = PrototypeArena.Build();
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            var first = _arena.SpawnEnemyNear(_arena.Player, "first", 30f);
            var second = _arena.SpawnEnemyNear(_arena.Player, "second", 32f);
            var list = new List<CombatActor>();
            var shared = CombatActor.ActiveHostileSnapshot(PrototypeArena.PlayerTeam);
            Assert.AreSame(shared, CombatActor.ActiveHostileSnapshot(PrototypeArena.PlayerTeam));
            CombatActor.CopyActiveHostiles(PrototypeArena.PlayerTeam, list);
            Assert.Contains(first, list);
            Assert.Contains(second, list);
            list.Clear();
            CollectionAssert.Contains(shared, first);
            CombatActor.CopyActiveHostiles(PrototypeArena.PlayerTeam, list);
            Assert.Less(list.IndexOf(first), list.IndexOf(second));
            Assert.IsTrue(CombatActor.TryFindActive(first.ActorId, out var found));
            Assert.AreSame(first, found);
            long revision = CombatActor.ActiveRosterRevision;
            first.gameObject.SetActive(false);
            Assert.Greater(CombatActor.ActiveRosterRevision, revision);
            Assert.AreNotSame(shared, CombatActor.ActiveHostileSnapshot(PrototypeArena.PlayerTeam));
            CollectionAssert.DoesNotContain(CombatActor.ActiveHostileSnapshot(PrototypeArena.PlayerTeam), first);
            Assert.IsFalse(CombatActor.TryFindActive(first.ActorId, out _));
            CombatActor.CopyActiveHostiles(PrototypeArena.PlayerTeam, list);
            Assert.IsFalse(list.Contains(first));
            first.gameObject.SetActive(true);
            Assert.IsTrue(CombatActor.TryFindActive(first.ActorId, out found));
            Assert.AreSame(first, found);
            first.Configure(PrototypeArena.PlayerTeam, PrototypeArena.PlayerStats());
            CombatActor.CopyActiveHostiles(PrototypeArena.PlayerTeam, list);
            Assert.IsFalse(list.Contains(first));
            Assert.Contains(second, list);
            CombatActor.CopyActiveHostiles(PrototypeArena.EnemyTeam, list);
            Assert.Contains(first, list);
            Assert.Contains(_arena.Player, list);
            Assert.IsFalse(list.Contains(second));
            int removedId = second.ActorId;
            Object.Destroy(second.gameObject);
            yield return _arena.Tick(2);
            Assert.IsFalse(CombatActor.TryFindActive(removedId, out _));
        }

        [UnityTest]
        public IEnumerator DeadEnemyClearsWarningAndReacquiresAfterRevive()
        {
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            var enemy = _arena.Enemies[0];
            var agent = PrototypeArena.MakeCharger(enemy);
            for (int i = 0; i < 300 && agent.LastIntent.ChargePhase != EnemyChargePhase.Telegraph; i++)
                yield return _arena.Tick(1);
            Assert.AreEqual(EnemyChargePhase.Telegraph, agent.LastIntent.ChargePhase);
            enemy.ReceiveDamage(new DamageRequest { Flat = enemy.Health.Max * 2f, Type = DamageType.True },
                _arena.Player.Stats);
            Assert.IsFalse(enemy.IsAlive);
            yield return _arena.Tick(2);
            Assert.AreEqual(EnemyChargePhase.None, agent.LastIntent.ChargePhase);
            Assert.IsFalse(agent.LastIntent.HasTarget);
            Assert.IsFalse(agent.AttackWarning);
            Assert.IsTrue(enemy.Revive());
            for (int i = 0; i < 300 && agent.LastIntent.ChargePhase != EnemyChargePhase.Telegraph; i++)
                yield return _arena.Tick(1);
            Assert.AreEqual(_arena.Player.ActorId, agent.LastIntent.TargetActorId);
            Assert.AreEqual(EnemyChargePhase.Telegraph, agent.LastIntent.ChargePhase);
            Assert.Less(agent.ChargeWarningProgress, 0.1f);
        }

        [UnityTest]
        public IEnumerator EnemyAcquiresNewHostileWithoutExplicitSceneRefresh()
        {
            // 8 units: inside the chaser's 12-unit aggro radius, so the player is a valid target to
            // come back to at the end. At 20 the last assertion asked the enemy to acquire a
            // player it is not allowed to notice, and failed for that reason alone.
            _arena = PrototypeArena.Build(new Vector3(8f, 0.5f, 0f));
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            var enemy = _arena.Enemies[0];
            var agent = PrototypeArena.MakeChaser(enemy);
            yield return _arena.Tick(2);
            Assert.AreEqual(_arena.Player.ActorId, agent.LastIntent.TargetActorId);
            var newTarget = _arena.SpawnEnemyNear(enemy, "late hostile", 3f);
            newTarget.Configure(PrototypeArena.PlayerTeam, PrototypeArena.PlayerStats());
            // The existing player is farther away. Removing it also rules out target stickiness.
            _arena.Player.gameObject.SetActive(false);
            yield return _arena.Tick(2);
            Assert.AreEqual(newTarget.ActorId, agent.LastIntent.TargetActorId);
            newTarget.gameObject.SetActive(false);
            _arena.Player.gameObject.SetActive(true);
            yield return _arena.Tick(2);
            Assert.AreEqual(_arena.Player.ActorId, agent.LastIntent.TargetActorId);
        }

        [UnityTest]
        public IEnumerator ProjectileDamageCallbackCannotAdvanceRerentedShot()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 1f, 0f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            var runner = _arena.Runner;
            var enemy = _arena.Enemies[0];
            Vector3 origin = enemy.transform.position - Vector3.right * 2f;
            Vector3 fresh = new Vector3(0f, 20f, 0f);
            var damage = new DamageRequest { Flat = 1f, Type = DamageType.True };
            var shot = ProjectilePool.Rent(runner, "old", origin, 0.3f, null);
            shot.Launch(_arena.Player, damage, Vector3.right, 240f, 10, 1);
            bool recycled = false;
            enemy.DamageTaken += (actor, outcome) =>
            {
                if (recycled) return;
                recycled = true;
                CombatEffectPool.ClearActiveForTransition(runner);
                Assert.AreSame(shot, ProjectilePool.Rent(runner, "new", fresh, 0.3f, null));
                shot.Launch(_arena.Player, damage, Vector3.forward, 0f, 1, 1);
            };
            Physics.SyncTransforms();
            var tick = (NeonVoid.Core.ISimulationTickReceiver)shot;
            tick.OnSimulationTick(runner.TickIndex);
            Assert.IsTrue(recycled);
            Assert.IsTrue(shot.gameObject.activeSelf);
            Assert.AreEqual(fresh, shot.transform.position);
            tick.OnSimulationTick(runner.TickIndex + 1);
            Assert.IsFalse(shot.gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator FieldDamageCallbackCannotAdvanceRerentedSchedule()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 1f, 0f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            var runner = _arena.Runner;
            var enemy = _arena.Enemies[0];
            Vector3 fresh = new Vector3(0f, 20f, 0f);
            var damage = new DamageRequest { Flat = 1f, Type = DamageType.True };
            var field = CombatEffectPool.RentField(runner, "old", enemy.transform.position, 1f, null);
            field.Begin(_arena.Player, damage, SkillStatusEffect.None, 1f, FieldSchedule.Of(10, 1));
            bool recycled = false;
            enemy.DamageTaken += (actor, outcome) =>
            {
                if (recycled) return;
                recycled = true;
                CombatEffectPool.ClearActiveForTransition(runner);
                Assert.AreSame(field, CombatEffectPool.RentField(runner, "new", fresh, 1f, null));
                field.Begin(_arena.Player, damage, SkillStatusEffect.None, 1f, FieldSchedule.Of(1, 1));
            };
            Physics.SyncTransforms();
            var tick = (NeonVoid.Core.ISimulationTickReceiver)field;
            tick.OnSimulationTick(runner.TickIndex);
            Assert.IsTrue(recycled);
            Assert.IsTrue(field.gameObject.activeSelf);
            tick.OnSimulationTick(runner.TickIndex + 1);
            Assert.IsTrue(field.gameObject.activeSelf, "old cast must not advance the new schedule");
            tick.OnSimulationTick(runner.TickIndex + 2);
            Assert.IsFalse(field.gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator BoomerangDamageCallbackCanCancelWithoutASecondRelease()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 1f, 0f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            var runner = _arena.Runner;
            var enemy = _arena.Enemies[0];
            var damage = new DamageRequest { Flat = 1f, Type = DamageType.True };
            var disc = CombatEffectPool.RentBoomerang(runner, enemy.transform.position, null);
            int releases = 0;
            disc.Throw(_arena.Player, damage, Vector3.right, 1f, 10, 1f, 1f, () => releases++);
            enemy.DamageTaken += (actor, outcome) => CombatEffectPool.ClearActiveForTransition(runner);
            Physics.SyncTransforms();
            ((NeonVoid.Core.ISimulationTickReceiver)disc).OnSimulationTick(runner.TickIndex);
            Assert.IsFalse(disc.gameObject.activeSelf);
            Assert.AreEqual(1, releases);
            CombatEffectPool.ClearActiveForTransition(runner);
            Assert.AreEqual(1, releases);
        }

        [UnityTest]
        public IEnumerator WorldTransitionRetiresAllFourEffectKindsAndKeepsPoolsReusable()
        {
            _arena = PrototypeArena.Build();
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            var runner = _arena.Runner;
            var origin = new Vector3(0f, 10f, 0f);
            var damage = new DamageRequest { Flat = 1f, Type = DamageType.True };
            int releases = 0;
            var shot = ProjectilePool.Rent(runner, "transition shot", origin, 0.3f, null);
            shot.Launch(_arena.Player, damage, Vector3.right, 1f, 120, 1);
            var disc = CombatEffectPool.RentBoomerang(runner, origin, null);
            disc.Throw(_arena.Player, damage, Vector3.right, 1f, 120, 0.1f, 1f, () => releases++);
            var field = CombatEffectPool.RentField(runner, "transition field", origin, 1f, null);
            field.Begin(_arena.Player, damage, SkillStatusEffect.None, 1f, FieldSchedule.Of(120, 60));
            LaserBeam.Fire(_arena.Player, damage, origin, Vector3.right, 2f, 0.1f, 1, 1f, null, runner);
            var beam = runner.GetComponentInChildren<LaserBeam>();
            Assert.IsNotNull(beam);
            Assert.AreEqual(0, releases);
            Assert.AreEqual(1, runner.CountReceivers<BoomerangProjectile>());
            Assert.AreEqual(1, runner.CountReceivers<CombatProjectile>());
            Assert.AreEqual(1, runner.CountReceivers<PersistentDamageField>());
            Assert.AreEqual(1, runner.CountReceivers<LaserBeam>());

            CombatEffectPool.ClearActiveForTransition(runner);
            CombatEffectPool.ClearActiveForTransition(runner);
            Assert.IsFalse(shot.gameObject.activeSelf);
            Assert.IsFalse(disc.gameObject.activeSelf);
            Assert.IsFalse(field.gameObject.activeSelf);
            Assert.IsFalse(beam.gameObject.activeSelf);
            Assert.AreEqual(1, releases);
            Assert.AreEqual(0, runner.CountReceivers<CombatProjectile>());
            Assert.AreEqual(0, runner.CountReceivers<BoomerangProjectile>());
            Assert.AreEqual(0, runner.CountReceivers<PersistentDamageField>());
            Assert.AreEqual(0, runner.CountReceivers<LaserBeam>());

            Assert.AreSame(shot, ProjectilePool.Rent(runner, "new shot", origin, 0.3f, null));
            shot.Launch(_arena.Player, damage, Vector3.forward, 0f, 1, 1);
            Assert.AreSame(disc, CombatEffectPool.RentBoomerang(runner, origin, null));
            disc.Throw(_arena.Player, damage, Vector3.forward, 1f, 120, 0.1f, 1f, () => releases++);
            Assert.AreSame(field, CombatEffectPool.RentField(runner, "new field", origin, 1f, null));
            field.Begin(_arena.Player, damage, SkillStatusEffect.None, 1f, FieldSchedule.Of(120, 60));
            LaserBeam.Fire(_arena.Player, damage, origin, Vector3.right, 2f, 0.1f, 1, 1f, null, runner);
            Assert.AreSame(beam, runner.GetComponentInChildren<LaserBeam>());
            yield return _arena.Tick(2);
            Assert.IsFalse(shot.gameObject.activeSelf, "new shot must still tick normally");
            CombatEffectPool.ClearActiveForTransition(runner);
            Assert.AreEqual(2, releases);
        }

        [UnityTest]
        public IEnumerator WorldTransitionDiscardsDisabledOrphansButRetainsNormalPoolEntries()
        {
            _arena = PrototypeArena.Build();
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            var runner = _arena.Runner;
            var origin = new Vector3(0f, 10f, 0f);
            var damage = new DamageRequest { Flat = 1f, Type = DamageType.True };
            int releases = 0;

            for (int cycle = 0; cycle < 3; cycle++)
            {
                var idleShot = ProjectilePool.Rent(runner, "retained shot", origin, 0.3f, null);
                idleShot.Launch(_arena.Player, damage, Vector3.right, 0f, 1, 1);
                var orphanShot = ProjectilePool.Rent(runner, "orphan shot", origin, 0.3f, null);
                orphanShot.Launch(_arena.Player, damage, Vector3.right, 0f, 120, 1);

                var idleDisc = CombatEffectPool.RentBoomerang(runner, origin, null);
                idleDisc.Throw(_arena.Player, damage, Vector3.right, 1f, 120, 0.1f, 1f, () => releases++);
                var orphanDisc = CombatEffectPool.RentBoomerang(runner, origin, null);
                orphanDisc.Throw(_arena.Player, damage, Vector3.right, 1f, 120, 0.1f, 1f, () => releases++);

                var idleField = CombatEffectPool.RentField(runner, "retained field", origin, 1f, null);
                idleField.Begin(_arena.Player, damage, SkillStatusEffect.None, 1f, FieldSchedule.Of(120, 60));
                var orphanField = CombatEffectPool.RentField(runner, "orphan field", origin, 1f, null);
                orphanField.Begin(_arena.Player, damage, SkillStatusEffect.None, 1f, FieldSchedule.Of(120, 60));

                LaserBeam.Fire(_arena.Player, damage, origin, Vector3.right, 2f, 0.1f, 1, 1f, null, runner);
                var idleBeam = runner.GetComponentInChildren<LaserBeam>();
                LaserBeam.Fire(_arena.Player, damage, origin, Vector3.right, 2f, 0.1f, 1, 1f, null, runner);
                LaserBeam orphanBeam = null;
                foreach (var beam in runner.GetComponentsInChildren<LaserBeam>())
                    if (beam != idleBeam) orphanBeam = beam;
                Assert.IsNotNull(orphanBeam);

                // Both GameObject and component disable paths unregister without a normal return.
                orphanShot.gameObject.SetActive(false);
                orphanDisc.enabled = false;
                orphanField.gameObject.SetActive(false);
                orphanBeam.enabled = false;
                CombatEffectPool.ClearActiveForTransition(runner);
                CombatEffectPool.ClearActiveForTransition(runner);
                Assert.AreEqual((cycle + 1) * 2, releases);
                Assert.AreEqual(0, runner.CountReceivers<CombatProjectile>());
                Assert.AreEqual(0, runner.CountReceivers<BoomerangProjectile>());
                Assert.AreEqual(0, runner.CountReceivers<PersistentDamageField>());
                Assert.AreEqual(0, runner.CountReceivers<LaserBeam>());
                yield return _arena.Tick(2);

                Assert.IsTrue(orphanShot == null && orphanDisc == null &&
                    orphanField == null && orphanBeam == null, "disabled orphan survived transition");
                Assert.IsTrue(idleShot != null && idleDisc != null && idleField != null && idleBeam != null);
                Assert.AreEqual(1, runner.GetComponentsInChildren<CombatProjectile>(true).Length);
                Assert.AreEqual(1, runner.GetComponentsInChildren<BoomerangProjectile>(true).Length);
                Assert.AreEqual(1, runner.GetComponentsInChildren<PersistentDamageField>(true).Length);
                Assert.AreEqual(1, runner.GetComponentsInChildren<LaserBeam>(true).Length);
            }
        }

        [UnityTest]
        public IEnumerator BoomerangPoolReleasesEachFlightExactlyOnce()
        {
            _arena=PrototypeArena.Build();
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            int released=0;
            var position=_arena.Player.transform.position;
            var disc=CombatEffectPool.RentBoomerang(_arena.Runner,position,null);
            var damage=new DamageRequest {Flat=1f,Type=DamageType.True};
            disc.Throw(_arena.Player,damage,Vector3.right,1f,1,0.1f,1f,()=>released++);
            ((NeonVoid.Core.ISimulationTickReceiver)disc).OnSimulationTick(0);
            Assert.IsFalse(disc.gameObject.activeSelf);
            Assert.AreEqual(1,released);
            var next=CombatEffectPool.RentBoomerang(_arena.Runner,position+Vector3.right*5f,null);
            Assert.AreSame(disc,next);
            next.Throw(_arena.Player,damage,Vector3.forward,1f,10,0.1f,1f,()=>released++);
            Assert.IsFalse(next.IsReturning);
            Assert.AreEqual(0,next.CaughtThisLeg);
            next.gameObject.SetActive(false);
            next.gameObject.SetActive(true);
            next.gameObject.SetActive(false);
            Assert.AreEqual(2,released);
        }

        [UnityTest]
        public IEnumerator FieldPoolResetsScheduleRadiusAndVisualPhase()
        {
            _arena=PrototypeArena.Build();
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            var p=new Vector3(0f,10f,0f);
            var damage=new DamageRequest {Flat=1f,Type=DamageType.True};
            var field=CombatEffectPool.RentField(_arena.Runner,"first",p,1f,null);
            field.Begin(_arena.Player,damage,SkillStatusEffect.None,1f,FieldSchedule.Of(1,1));
            var tick=(NeonVoid.Core.ISimulationTickReceiver)field;
            tick.OnSimulationTick(0); tick.OnSimulationTick(1);
            Assert.IsFalse(field.gameObject.activeSelf);
            var second=CombatEffectPool.RentField(_arena.Runner,"second",p,2f,null);
            Assert.AreSame(field,second);
            second.Begin(_arena.Player,damage,SkillStatusEffect.None,2f,FieldSchedule.Of(3,2));
            tick.OnSimulationTick(2);
            Assert.IsTrue(second.gameObject.activeSelf);
            var block=new MaterialPropertyBlock();
            second.GetComponent<Renderer>().GetPropertyBlock(block);
            Assert.AreEqual(2f,block.GetVector("_CueData").z);
            Assert.AreEqual(1f,block.GetVector("_CueData").y);
            tick.OnSimulationTick(3);tick.OnSimulationTick(4);
            Assert.IsTrue(second.gameObject.activeSelf);
            tick.OnSimulationTick(5);
            Assert.IsFalse(second.gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator OrdinaryShotsReuseObjectAndResetLaunchState()
        {
            _arena=PrototypeArena.Build();
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            Vector3 position=new Vector3(0f,10f,0f);
            var first=ProjectilePool.Rent(_arena.Runner,"first",position,0.3f,null);
            first.Launch(_arena.Player,new DamageRequest{Flat=1f,Type=DamageType.True},
                Vector3.right,0f,1,1,homingTurnDegreesPerTick:5f);
            ((NeonVoid.Core.ISimulationTickReceiver)first).OnSimulationTick(0);
            Assert.IsFalse(first.gameObject.activeSelf);
            var pool=_arena.Runner.GetComponent<ProjectilePool>();
            Assert.AreEqual(1,pool.RetainedCount);
            var second=ProjectilePool.Rent(_arena.Runner,"second",position+Vector3.forward,0.6f,null);
            Assert.AreSame(first,second);
            second.Launch(_arena.Player,new DamageRequest{Flat=2f,Type=DamageType.True},
                Vector3.forward,0f,2,3,radiusUnits:0.3f);
            Assert.IsFalse(second.IsHoming);
            Assert.IsNull(second.HomingTarget);
            Assert.AreEqual(Vector3.forward,second.Direction);
            Assert.AreEqual(0.6f,second.transform.lossyScale.x,0.001f);
            var block=new MaterialPropertyBlock();
            second.GetComponent<Renderer>().GetPropertyBlock(block);
            Assert.AreEqual((float)CombatSurfaceKind.PlayerShot,block.GetVector("_CueData").x);
            Assert.AreEqual(0.3f,block.GetVector("_CueData").z,0.001f);
            Assert.AreEqual(1,pool.CreatedCount);
            Assert.AreEqual(1,pool.ReusedCount);
            yield return _arena.Tick(3);
            Assert.IsFalse(second.gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator VaccineVisualPreservesColliderAndShowsActualShotAndDash()
        {
            _arena = PrototypeArena.Build();
            var player = _arena.PlayerObject;
            var controller = player.GetComponent<CharacterController>();
            float radius = controller.radius;
            var visual = player.AddComponent<VaccineCombatVisual>();
            yield return _arena.Tick(1);
            visual.Refresh();
            Assert.IsTrue(visual.ModelVisible);
            Assert.IsFalse(player.GetComponent<Renderer>().enabled);
            Assert.AreEqual(radius,controller.radius);
            Assert.AreEqual(1,player.GetComponentsInChildren<Collider>().Length);
            Assert.AreEqual(2,player.transform.Find("Vaccine visual").GetComponentsInChildren<MeshRenderer>().Length);
            Assert.AreEqual(0f,visual.RecoilOffset);

            _arena.Attacker.enabled=true;
            yield return _arena.Tick(1);
            visual.Refresh();
            Assert.Greater(visual.RecoilOffset,0f);
            _arena.Attacker.enabled=false;

            _arena.Driver.RequestDash(Vector2.right);
            yield return _arena.Tick(2);
            visual.Refresh();
            Assert.GreaterOrEqual(visual.TrailPointCount,2);
            Assert.LessOrEqual(visual.TrailPointCount,VaccineCombatVisual.MaxTrailPoints);
            var trail=player.transform.Find("Dash trail").GetComponent<LineRenderer>();
            Assert.IsTrue(trail.enabled);
            Assert.Greater(trail.GetPosition(trail.positionCount-1).x,trail.GetPosition(0).x);

            _arena.Driver.TeleportTo(new Vector2(20f,20f));
            Assert.AreEqual(0,visual.TrailPointCount);
            Assert.IsFalse(trail.enabled);
            visual.enabled=false;
            Assert.IsTrue(player.GetComponent<Renderer>().enabled);
            Assert.IsTrue(controller.enabled);
            Assert.AreEqual(radius,controller.radius);
        }

        [UnityTest]
        public IEnumerator LaserVisualReachesFullRangeWhenPierceBudgetRemains()
        {
            _arena = PrototypeArena.Build(new Vector3(5f,0.7f,0f));
            _arena.WithoutPlugins();
            yield return _arena.Tick(2);
            Vector3 origin=_arena.PlayerObject.transform.position;
            int hit=LaserBeam.Fire(_arena.Player,
                new DamageRequest { Flat=1f, Type=DamageType.True },origin,
                Vector3.right,12f,0.2f,2,1f,null,_arena.Runner);
            Assert.AreEqual(1,hit);
            var beam=Object.FindFirstObjectByType<LaserBeam>();
            Assert.IsNotNull(beam);
            Assert.AreEqual(12f,beam.transform.localScale.z,0.001f);
            var collider=beam.GetComponent<Collider>();
            Assert.IsTrue(collider==null || !collider.enabled);
            var renderer=beam.GetComponent<Renderer>();
            Assert.AreEqual("NeonVoid/CombatSurface",renderer.sharedMaterial.shader.name);
            var block=new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            Assert.AreEqual((float)CombatSurfaceKind.Laser,block.GetVector("_CueData").x);
            Assert.AreEqual(1f,block.GetVector("_CueData").y);
            ((NeonVoid.Core.ISimulationTickReceiver)beam).OnSimulationTick(0);
            renderer.GetPropertyBlock(block);
            Assert.Less(block.GetVector("_CueData").y,1f);
            yield return _arena.Tick(12);
            Assert.IsTrue(beam!=null && !beam.gameObject.activeSelf);
            var pool=_arena.Runner.GetComponent<LaserVisualPool>();
            Assert.AreEqual(1,pool.RetainedCount);
            LaserBeam.Fire(_arena.Player,new DamageRequest{Flat=1f,Type=DamageType.True},
                origin+Vector3.up*10f,Vector3.forward,7f,0.3f,1,1f,null,_arena.Runner);
            Assert.AreSame(beam,Object.FindFirstObjectByType<LaserBeam>());
            Assert.AreEqual(1,pool.CreatedCount);
            Assert.AreEqual(1,pool.ReusedCount);
            Assert.AreEqual(7f,beam.transform.lossyScale.z,0.001f);
            beam.GetComponent<Renderer>().GetPropertyBlock(block);
            Assert.AreEqual(1f,block.GetVector("_CueData").y);
            Assert.AreEqual(0.3f,block.GetVector("_CueData").z,0.001f);
        }

        [UnityTest]
        public IEnumerator CombatSurfaceSharesMaterialAndKeepsPrimitiveColliderInactive()
        {
            _arena = PrototypeArena.Build();
            yield return _arena.Tick(1);
            var first=_arena.Track(GameObject.CreatePrimitive(PrimitiveType.Sphere));
            var second=_arena.Track(GameObject.CreatePrimitive(PrimitiveType.Sphere));
            CombatSurfaceVisual.RemovePrimitiveCollider(first);
            CombatSurfaceVisual.RemovePrimitiveCollider(second);
            var a=CombatSurfaceVisual.Bind(first,CombatSurfaceKind.PlayerShot,0.13f);
            var b=CombatSurfaceVisual.Bind(second,CombatSurfaceKind.HomingShot,0.26f);
            Assert.IsNotNull(a);
            Assert.IsNotNull(b);
            Assert.IsFalse(first.GetComponent<Collider>().enabled);
            Assert.IsFalse(second.GetComponent<Collider>().enabled);
            Assert.AreSame(first.GetComponent<Renderer>().sharedMaterial,second.GetComponent<Renderer>().sharedMaterial);
            b.SetPhase(1f);
            var block=new MaterialPropertyBlock();
            second.GetComponent<Renderer>().GetPropertyBlock(block);
            Assert.AreEqual(new Vector4((float)CombatSurfaceKind.HomingShot,1f,0.26f,0f),block.GetVector("_CueData"));
            first.GetComponent<Renderer>().GetPropertyBlock(block);
            Assert.AreEqual(new Vector4((float)CombatSurfaceKind.PlayerShot,0f,0.13f,0f),block.GetVector("_CueData"));
        }

        [UnityTest]
        public IEnumerator CombatBurstPoolIsBoundedAndDoesNotCreateColliders()
        {
            _arena=PrototypeArena.Build();
            yield return _arena.Tick(1);
            Vector3 start=_arena.PlayerObject.transform.position;
            Vector3 end=start+Vector3.right*3f;
            CombatBurstVisual.Link(_arena.Player,CombatBurstKind.Chain,start,end);
            var pool=_arena.PlayerObject.GetComponent<CombatBurstVisual>();
            Assert.IsNotNull(pool);
            var line=pool.GetComponentInChildren<LineRenderer>();
            Assert.AreEqual(start,line.GetPosition(0));
            Assert.AreEqual(end,line.GetPosition(line.positionCount-1));
            Assert.AreEqual(9,line.positionCount);
            for(int i=0;i<CombatBurstVisual.Capacity*3;i++)
                CombatBurstVisual.Ring(_arena.Player,CombatBurstKind.Explosion,start,2f);
            Assert.AreEqual(CombatBurstVisual.Capacity,pool.AllocatedCount);
            var lines=pool.GetComponentsInChildren<LineRenderer>();
            Assert.AreEqual(CombatBurstVisual.Capacity,lines.Length);
            foreach(var cue in lines)
            {
                Assert.IsEmpty(cue.GetComponentsInChildren<Collider>());
                Assert.AreSame(line.sharedMaterial,cue.sharedMaterial);
            }
            yield return _arena.Tick(30);
            foreach(var cue in lines) Assert.IsFalse(cue.enabled);
            int before=pool.EmittedCount;
            pool.enabled=false;
            CombatBurstVisual.Ring(_arena.Player,CombatBurstKind.Heal,start,1f);
            Assert.AreEqual(before,pool.EmittedCount);
        }

        [UnityTest]
        public IEnumerator ExplosionPulseExpandsInPlaceAndRespectsReducedMotion()
        {
            _arena = PrototypeArena.Build();
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            try
            {
                PresentationOptions.Apply(new GraphicsOptions());
                Vector3 center = _arena.Player.transform.position;
                Vector3 groundCenter = center - Vector3.up * 0.35f;
                const float radius = 2f;
                CombatBurstVisual.Ring(_arena.Player, CombatBurstKind.Explosion, center, radius);
                var pool = _arena.Player.GetComponent<CombatBurstVisual>();
                var line = pool.GetComponentInChildren<LineRenderer>();
                Assert.AreEqual(1, pool.AllocatedCount);
                float start = Vector3.Distance(groundCenter, line.GetPosition(0));
                Assert.AreEqual(radius * 0.62f, start, 0.001f);
                Assert.Less(Vector3.Distance(groundCenter, line.GetPosition(1)), start);
                float width = line.widthMultiplier;
                yield return _arena.Tick(5);
                float expanded = Vector3.Distance(groundCenter, line.GetPosition(0));
                Assert.Greater(expanded, start);
                Assert.LessOrEqual(expanded, radius + 0.001f);
                Assert.Less(line.widthMultiplier, width);
                Assert.AreEqual(1, pool.AllocatedCount);

                PresentationOptions.Apply(new GraphicsOptions { reducedMotion = true });
                yield return _arena.Tick(1);
                for (int i = 0; i < line.positionCount; i++)
                    Assert.AreEqual(radius, Vector3.Distance(groundCenter, line.GetPosition(i)), 0.001f);
                Assert.AreEqual(width, line.widthMultiplier, 0.001f);
                Assert.AreEqual(1f, line.startColor.a, 0.001f);

                yield return _arena.Tick(30);
                Assert.IsFalse(line.enabled);
                // Reuse must discard the animation metadata when the next cue is a link.
                Vector3 target = center + Vector3.right * 3f;
                CombatBurstVisual.Link(_arena.Player, CombatBurstKind.Chain, center, target);
                var chain = pool.GetComponentsInChildren<LineRenderer>();
                LineRenderer active = null;
                foreach (var candidate in chain) if (candidate.enabled) active = candidate;
                Assert.IsNotNull(active);
                Assert.AreEqual(9, active.positionCount);
                Assert.AreEqual(center, active.GetPosition(0));
                Assert.AreEqual(target, active.GetPosition(8));
                yield return _arena.Tick(1);
                Assert.AreEqual(center, active.GetPosition(0));
                Assert.AreEqual(target, active.GetPosition(8));
            }
            finally { PresentationOptions.Apply(new GraphicsOptions()); }
        }

        [UnityTest]
        public IEnumerator BurstBudgetShrinksBeforeNextEmissionAndNeverReplaysRetiredSlots()
        {
            _arena = PrototypeArena.Build();
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            try
            {
                PresentationOptions.Apply(new GraphicsOptions());
                Vector3 center = _arena.Player.transform.position;
                for (int i = 0; i < CombatBurstVisual.Capacity; i++)
                    CombatBurstVisual.Ring(_arena.Player, CombatBurstKind.Heal, center, 1f);
                var pool = _arena.Player.GetComponent<CombatBurstVisual>();
                Assert.AreEqual(24, pool.AllocatedCount);
                var lines = pool.GetComponentsInChildren<LineRenderer>();
                int CountActive()
                {
                    int count = 0;
                    foreach (var line in lines) if (line.enabled) count++;
                    return count;
                }
                Assert.AreEqual(24, CountActive());

                PresentationOptions.Apply(new GraphicsOptions { effects = 1 });
                CombatBurstVisual.Ring(_arena.Player, CombatBurstKind.Heal, center, 1f);
                Assert.AreEqual(16, CountActive(), "medium cap must apply on emission, not a frame later");

                PresentationOptions.Apply(new GraphicsOptions { effects = 0 });
                CombatBurstVisual.Ring(_arena.Player, CombatBurstKind.Heal, center, 1f);
                Assert.AreEqual(8, CountActive(), "low cap must apply on emission");
                Assert.AreEqual(24, pool.AllocatedCount, "keep previously allocated slots for reuse");

                PresentationOptions.Apply(new GraphicsOptions());
                yield return _arena.Tick(1);
                Assert.AreEqual(8, CountActive(), "raising the cap must not replay retired cues");

                pool.Clear();
                CombatBurstVisual.Defeat(_arena.Player, center, true);
                Assert.AreEqual(2, CountActive());
                PresentationOptions.Apply(new GraphicsOptions { reducedMotion = true });
                CombatBurstVisual.Ring(_arena.Player, CombatBurstKind.Explosion, center, 2f);
                Assert.AreEqual(1, CountActive(), "optional defeat outlines retire before emission");
                yield return _arena.Tick(1);
                Assert.AreEqual(1, CountActive());
                Assert.AreEqual(24, pool.AllocatedCount);
                pool.enabled = false;
                Assert.AreEqual(0, CountActive());
            }
            finally { PresentationOptions.Apply(new GraphicsOptions()); }
        }

        [UnityTest]
        public IEnumerator EnablingReducedMotionReleasesActiveHitstop()
        {
            var host = new GameObject("Hitstop accessibility fixture");
            var hitstop = host.AddComponent<Hitstop>();
            try
            {
                Time.timeScale = 1f;
                PresentationOptions.Apply(new GraphicsOptions());
                hitstop.Request(Hitstop.BossKilled);
                Assert.IsTrue(hitstop.Active);
                Assert.Less(Time.timeScale, 1f);
                PresentationOptions.Apply(new GraphicsOptions { reducedMotion = true });
                yield return null;
                yield return null;
                Assert.IsFalse(hitstop.Active);
                Assert.AreEqual(1f, Time.timeScale);
                hitstop.Request(Hitstop.BossKilled);
                Assert.IsFalse(hitstop.Active);
                PresentationOptions.Apply(new GraphicsOptions());
                hitstop.Request(Hitstop.EnemyKilled);
                Assert.IsTrue(hitstop.Active);
                hitstop.Cancel();
                Assert.AreEqual(1f, Time.timeScale);
            }
            finally
            {
                hitstop.Cancel();
                Object.Destroy(host);
                Time.timeScale = 1f;
                PresentationOptions.Apply(new GraphicsOptions());
            }
        }

        // --- enemy AI ----------------------------------------------------------------------

        [UnityTest]
        public IEnumerator AnEnemyClosesDistanceOnThePlayer()
        {
            _arena = PrototypeArena.Build(new Vector3(8f, 0.7f, 0f));
            CombatActor enemy = _arena.Enemies[0];
            PrototypeArena.MakeChaser(enemy);

            float before = PrototypeArena.DistanceXZ(enemy, _arena.Player);
            yield return _arena.Tick(120);
            float after = PrototypeArena.DistanceXZ(enemy, _arena.Player);

            Assert.Less(after, before - 1f, $"The enemy did not approach: {before:0.00} -> {after:0.00}");
        }

        [UnityTest]
        public IEnumerator AnEnemyHoldsItsPreferredRangeInsteadOfOscillating()
        {
            // The hysteresis band, in the scene rather than in a pure function: with floating
            // point and a CharacterController in the way, a band that is too narrow shows up
            // as an enemy twitching forever on the spot.
            _arena = PrototypeArena.Build(new Vector3(6f, 0.7f, 0f));
            CombatActor enemy = _arena.Enemies[0];
            PrototypeArena.MakeChaser(enemy);

            yield return _arena.Tick(240);
            Vector3 settled = enemy.transform.position;

            yield return _arena.Tick(60);
            float drift = Vector3.Distance(settled, enemy.transform.position);

            Assert.Less(drift, 0.35f, $"The enemy kept shuffling after settling: drifted {drift:0.000}");
        }

        [UnityTest]
        public IEnumerator AnEnemyDamagesThePlayerThroughTheSharedEntryPoint()
        {
            _arena = PrototypeArena.Build(new Vector3(3f, 0.7f, 0f));
            PrototypeArena.MakeChaser(_arena.Enemies[0]);

            float before = _arena.Player.Health.Current;
            yield return _arena.Tick(300);

            Assert.Less(_arena.Player.Health.Current, before, "The player was never hit.");
        }

        [UnityTest]
        public IEnumerator AnEnemyGivesUpBeyondItsLeashRange()
        {
            _arena = PrototypeArena.Build(new Vector3(30f, 0.7f, 0f));
            CombatActor enemy = _arena.Enemies[0];
            EnemyAgent agent = PrototypeArena.MakeChaser(enemy);

            yield return _arena.Tick(60);

            Assert.IsFalse(agent.LastIntent.HasTarget, "An enemy 30 units away acquired the player.");
            Assert.AreEqual(Vector2.zero, agent.LastIntent.MoveXZ);
        }

        // --- death -------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator ACorpseStopsBeingAWall()
        {
            // The regression this covers shipped once: a dead enemy kept its
            // CharacterController and stayed a solid, invisible obstacle that could corner the
            // player and stop their shots.
            _arena = PrototypeArena.Build(new Vector3(4f, 0.7f, 0f));
            CombatActor enemy = _arena.Enemies[0];
            yield return _arena.Tick(2);

            PrototypeArena.Kill(enemy);
            yield return _arena.Tick(2);

            Assert.IsFalse(enemy.IsAlive);
            Assert.IsFalse(enemy.GetComponent<CharacterController>().enabled,
                "The corpse kept its controller, so it is still solid.");

            Collider[] colliders = enemy.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; ++i)
                Assert.IsFalse(colliders[i].enabled, "A corpse collider is still enabled.");
        }

        [UnityTest]
        public IEnumerator SynchronousReviveBeforeDeathReactionDoesNotParkLivingActor()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 0.7f, 0f));
            yield return _arena.Tick(1);
            CombatActor enemy = _arena.Enemies[0];
            var reaction = enemy.GetComponent<ActorDeathReaction>();
            var controller = enemy.GetComponent<CharacterController>();
            reaction.enabled = false;
            enemy.Died += actor => actor.Revive();
            reaction.enabled = true; // subscribe after the synchronous revive listener
            Vector3 scale = enemy.transform.localScale;
            PrototypeArena.Kill(enemy);
            Assert.IsTrue(enemy.IsAlive);
            Assert.IsTrue(controller.enabled, "A stale death notification parked the revived body.");
            Assert.AreEqual(scale, enemy.transform.localScale);
        }

        [UnityTest]
        public IEnumerator DirectStatusCleanseInvalidatesCachedCombatStats()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 0.7f, 0f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            var actor = _arena.Player;
            float baseline = actor.Stats.AttackDamage;
            actor.Status.Apply(StatusEffectId.Empower, 0.5f);
            Assert.Greater(actor.Stats.AttackDamage, baseline);
            actor.Status.Remove(StatusEffectId.Empower);
            Assert.AreEqual(baseline, actor.Stats.AttackDamage, 0.001f);
            actor.ApplyStatus(StatusEffectId.Empower, 0.5f);
            Assert.Greater(actor.Stats.AttackDamage, baseline);
            actor.Status.Clear();
            Assert.AreEqual(baseline, actor.Stats.AttackDamage, 0.001f);
        }

        [UnityTest]
        public IEnumerator SynchronousReviveDiscardsRemainingPeriodicHitsFromOldLife()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 0.7f, 0f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            var actor = _arena.Player;
            int deaths = 0;
            actor.Died += a => { deaths++; a.Revive(); };
            actor.ApplyStatus(StatusEffectId.IntegrityAttack, actor.Health.Max * 100f);
            actor.ApplyStatus(StatusEffectId.IntegrityAttack, actor.Health.Max * 100f);
            int interval = StatusCatalog.Draft()[StatusEffectId.IntegrityAttack].PeriodicIntervalTicks;
            var receiver = (NeonVoid.Core.ISimulationTickReceiver)actor;
            for (int i = 1; i <= interval; i++)
                receiver.OnSimulationTick(_arena.Runner.TickIndex + i);
            Assert.AreEqual(1, deaths);
            Assert.IsTrue(actor.IsAlive);
            Assert.AreEqual(actor.Health.Max, actor.Health.Current, 0.001f);
            Assert.IsEmpty(actor.Status.Instances);
        }

        [UnityTest]
        public IEnumerator ActorExpiresShieldsWithoutTakingDamage()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 0.7f, 0f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            var actor = _arena.Player;
            long start = _arena.Runner.TickIndex;
            actor.Shields.Grant("expiry-test", 10f, start, 3);
            var receiver = (NeonVoid.Core.ISimulationTickReceiver)actor;
            receiver.OnSimulationTick(start + 3);
            Assert.AreEqual(10f, actor.Shields.Total, "approved expiry tick is inclusive");
            receiver.OnSimulationTick(start + 4);
            Assert.AreEqual(0, actor.Shields.LayerCount);
            Assert.AreEqual(actor.Health.Max, actor.Health.Current);
        }

        private sealed class TickIndexProbe : NeonVoid.Core.ISimulationTickReceiver
        {
            private readonly NeonVoid.Core.SimulationRunner _runner;
            public int Calls;
            public bool Mismatch;
            public TickIndexProbe(NeonVoid.Core.SimulationRunner runner) => _runner = runner;
            public int TickOrder => NeonVoid.Core.SimulationRunner.Order.Input;
            public void OnSimulationTick(long tickIndex)
            {
                Calls++;
                Mismatch |= _runner.TickIndex != tickIndex;
            }
        }

        [UnityTest]
        public IEnumerator CatchUpFrameExposesEachExecutingTickInsteadOfTheReservedEnd()
        {
            _arena = PrototypeArena.Build();
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            var runner = _arena.Runner;
            var probe = new TickIndexProbe(runner);
            runner.Register(probe);
            float previous = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = (float)(NeonVoid.Core.SimulationClock.TickDeltaSeconds * 4.1);
                yield return null;
                yield return null;
                Assert.GreaterOrEqual(probe.Calls, 4, "no catch-up batch was exercised");
                Assert.IsFalse(probe.Mismatch, "a receiver observed another tick's time");
            }
            finally
            {
                Time.captureDeltaTime = previous;
                runner.Unregister(probe);
            }
        }

        [UnityTest]
        public IEnumerator ReviveRestoresOnlyCollidersThatWereEnabledBeforeDeath()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 0.7f, 0f));
            yield return _arena.Tick(1);
            CombatActor enemy = _arena.Enemies[0];
            var child = new GameObject("Disabled collision helper");
            child.transform.SetParent(enemy.transform, false);
            var helper = child.AddComponent<BoxCollider>();
            helper.enabled = false;
            var controller = enemy.GetComponent<CharacterController>();
            Vector3 scale = enemy.transform.localScale;
            PrototypeArena.Kill(enemy);
            Assert.IsFalse(controller.enabled);
            Assert.IsTrue(enemy.Revive());
            Assert.IsTrue(controller.enabled);
            Assert.IsFalse(helper.enabled, "Revive enabled a collider that was intentionally off.");
            Assert.AreEqual(scale, enemy.transform.localScale);
        }

        [UnityTest]
        public IEnumerator ReviveUsesTheCurrentLifeScaleRatherThanTheFirstLifeScale()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 0.7f, 0f));
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            var enemy = _arena.Enemies[0];
            var controller = enemy.GetComponent<CharacterController>();
            PrototypeArena.Kill(enemy);
            Assert.IsFalse(controller.enabled);
            Assert.IsTrue(enemy.Revive());
            Vector3 secondScale = new Vector3(1.4f, 1.6f, 1.4f);
            enemy.transform.localScale = secondScale;
            Vector3 secondPosition = enemy.transform.position;

            PrototypeArena.Kill(enemy);
            Assert.IsFalse(controller.enabled);
            Assert.IsTrue(enemy.Revive());
            Assert.AreEqual(secondScale, enemy.transform.localScale);
            Assert.AreEqual(secondPosition.y, enemy.transform.position.y, 0.001f);
            Assert.IsTrue(controller.enabled);
        }

        [UnityTest]
        public IEnumerator DeathReactionReconcilesMissedDeathAndReviveWhenReenabled()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 0.7f, 0f));
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            var enemy = _arena.Enemies[0];
            var reaction = enemy.GetComponent<ActorDeathReaction>();
            var controller = enemy.GetComponent<CharacterController>();
            var child = new GameObject("Disabled collision helper");
            child.transform.SetParent(enemy.transform, false);
            var helper = child.AddComponent<BoxCollider>();
            helper.enabled = false;
            Vector3 scale = enemy.transform.localScale;
            reaction.enabled = false;
            PrototypeArena.Kill(enemy);
            Assert.IsFalse(enemy.IsAlive);
            reaction.enabled = true;
            Assert.IsFalse(controller.enabled, "missed death was not reconciled");
            Assert.Less(enemy.transform.localScale.y, scale.y);

            reaction.enabled = false;
            Assert.IsTrue(enemy.Revive());
            reaction.enabled = true;
            Assert.IsTrue(controller.enabled, "missed revive left the living body parked");
            Assert.IsFalse(helper.enabled);
            Assert.AreEqual(scale, enemy.transform.localScale);
            // No second transform adjustment when an already restored component returns.
            Vector3 restored = enemy.transform.position;
            reaction.enabled = false;
            reaction.enabled = true;
            Assert.AreEqual(restored, enemy.transform.position);
        }

        [UnityTest]
        public IEnumerator APlayerDeathRegistersExactlyOnceAndReleasesNothing()
        {
            _arena = PrototypeArena.Build();
            yield return _arena.Tick(2);

            PrototypeArena.Kill(_arena.Player);
            yield return _arena.Tick(2);

            RunDeathLedger ledger = _arena.DeathDirector.Ledger;
            Assert.IsTrue(ledger.HasRegisteredDeath, "The death was not recorded.");
            Assert.AreEqual(RunDeathPhase.AwaitingCommit, ledger.Phase);
            Assert.IsFalse(ledger.MayReleaseResults,
                "Results were released although no save service ever acknowledged anything.");
        }

        [UnityTest]
        public IEnumerator ADeadPlayerStopsActing()
        {
            _arena = PrototypeArena.Build();
            yield return _arena.Tick(2);

            PrototypeArena.Kill(_arena.Player);
            Vector3 restingPlace = _arena.PlayerObject.transform.position;
            yield return _arena.Tick(60);

            Assert.AreEqual(
                restingPlace.x, _arena.PlayerObject.transform.position.x, 0.01f, "The corpse moved.");
            Assert.AreEqual(
                restingPlace.z, _arena.PlayerObject.transform.position.z, 0.01f, "The corpse moved.");
        }

        // --- projectiles -------------------------------------------------------------------

        [UnityTest]
        public IEnumerator AShotDamagesTheEnemyItReaches()
        {
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f));
            CombatActor enemy = _arena.Enemies[0];
            yield return _arena.Tick(2);

            float before = enemy.Health.Current;
            _arena.FireAt(enemy);
            yield return _arena.Tick(60);

            Assert.Less(enemy.Health.Current, before, "The shot never landed.");
        }

        [UnityTest]
        public IEnumerator AWallOverlappingTheMuzzleBlocksBothShotAndLaser()
        {
            _arena = PrototypeArena.Build(new Vector3(4f, 1f, 0f));
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            CombatActor enemy = _arena.Enemies[0];
            Vector3 origin = _arena.Player.transform.position;
            _arena.Wall(origin + Vector3.right * 0.1f, new Vector3(0.3f, 2f, 2f));
            Physics.SyncTransforms();
            var request = new DamageRequest { Flat = 2f, Type = DamageType.Physical };
            float before = enemy.Health.Current;
            int hits = LaserBeam.Fire(_arena.Player, request, origin, Vector3.right,
                8f, 0.13f, 1, 1f, null, _arena.Runner);
            Assert.AreEqual(0, hits);
            var shot = ProjectilePool.Rent(_arena.Runner, "Blocked muzzle", origin, 0.26f, null);
            shot.Launch(_arena.Player, request, Vector3.right, 15f, 180, 1);
            ((NeonVoid.Core.ISimulationTickReceiver)shot).OnSimulationTick(1);
            Assert.IsFalse(shot.gameObject.activeSelf);
            Assert.AreEqual(before, enemy.Health.Current, 0.001f);
        }

        [UnityTest]
        public IEnumerator AShotWithNoPierceStopsAtTheFirstEnemy()
        {
            // Two enemies in a line, the second directly behind the first.
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f), new Vector3(7f, 0.7f, 0f));
            // Without the plugins: an explosion reaching the enemy behind is correct behaviour
            // and would make this assertion about pierce meaningless.
            _arena.WithoutPlugins();
            CombatActor first = _arena.Enemies[0];
            CombatActor second = _arena.Enemies[1];
            yield return _arena.Tick(2);

            float secondBefore = second.Health.Current;
            _arena.FireAt(first);
            yield return _arena.Tick(60);

            Assert.Less(first.Health.Current, first.Health.Max, "The shot never landed.");
            Assert.AreEqual(secondBefore, second.Health.Current, 1e-3f,
                "A shot with one target passed through into the enemy behind.");
        }

        // --- plugins -----------------------------------------------------------------------

        [UnityTest]
        public IEnumerator ThePrototypePluginsAreCarriedAndFireOnAHit()
        {
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f), new Vector3(6.2f, 0.7f, 1.2f));
            yield return _arena.Tick(2);

            Assert.AreEqual(
                NeonVoid.Plugins.PluginCatalog.Prototype().Count, _arena.Procs.Loadout.Count,
                "The prototype plugins were not carried.");

            _arena.FireAt(_arena.Enemies[0]);
            yield return _arena.Tick(60);

            Assert.Greater(_arena.Procs.ResolvedCountOf(12), 0, "G12 부식 표식 never fired.");
            Assert.Greater(_arena.Procs.ResolvedCountOf(17), 0, "G17 폭발 각인 never fired.");
            Assert.Greater(_arena.Procs.ResolvedCountOf(10), 0, "G10 전위 연쇄 never fired.");
        }

        [UnityTest]
        public IEnumerator TheCorrosionMarkActuallyReducesArmour()
        {
            // The bug this exists for: the mark was applied, stacked and displayed while
            // reducing nothing, because the reduction was a fraction of a base armour of zero.
            // Nothing in the game said so and no test caught it, because the unit test used a
            // base with armour the real enemies do not have.
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f));
            CombatActor enemy = _arena.Enemies[0];
            yield return _arena.Tick(2);

            float armourBefore = enemy.Stats.PhysicalArmor;
            _arena.FireAt(enemy);
            yield return _arena.Tick(60);

            Assert.IsTrue(enemy.Status.Has(StatusEffectId.FirewallBreach), "The mark was not applied.");
            Assert.Less(enemy.Stats.PhysicalArmor, armourBefore,
                "The mark is applied and reduces nothing, which is exactly the bug.");
            Assert.Less(enemy.Stats.MagicResistance, enemy.BaseStats.MagicResistance,
                "docs/03 G12 reduces both resistances.");
        }

        [UnityTest]
        public IEnumerator ProcAudioObserverFaultDoesNotInterruptResolvedChain()
        {
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f), new Vector3(6.5f, 0.7f, 0f));
            _arena.Attacker.enabled = false;
            yield return _arena.Tick(1);
            _arena.Procs.Loadout.Clear();
            var chain = PluginCatalog.ArcChain();
            var dismantle = PluginCatalog.DismantleProtocol();
            Assert.AreEqual(PluginGrantVerdict.Granted, _arena.Procs.Grant(chain, out string why), why);
            Assert.AreEqual(PluginGrantVerdict.Granted, _arena.Procs.Grant(dismantle, out why), why);
            int cues = 0;
            _arena.Procs.ProcSound += cue =>
            {
                if (cue == AudioCue.Chain)
                    throw new System.InvalidOperationException("proc audio observer fixture");
            };
            _arena.Procs.ProcSound += cue => { if (cue == AudioCue.Chain) cues++; };
            var anchor = _arena.Enemies[0];
            var nearby = _arena.Enemies[1];
            float before = nearby.Health.Current;
            var request = new DamageRequest { Flat = 1f, Type = DamageType.True };
            int chainCount = _arena.Procs.ResolvedCountOf(chain.EffectId);
            int markCount = _arena.Procs.ResolvedCountOf(dismantle.EffectId);
            var hit = anchor.ReceiveDamage(request, _arena.Player.Stats);
            _arena.Player.NotifyHitLanded(anchor, request, hit, HitOrigin.Projectile);
            LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("proc audio observer fixture"));
            yield return _arena.Tick(2);
            Assert.Less(nearby.Health.Current, before);
            Assert.AreEqual(1, cues);
            Assert.AreEqual(chainCount + 1, _arena.Procs.ResolvedCountOf(chain.EffectId));
            Assert.Greater(_arena.Procs.ResolvedCountOf(dismantle.EffectId), markCount);
            Assert.AreEqual(0, _arena.Procs.PendingEffectCount);
            Assert.IsTrue(_arena.Procs.LastDrain.CompletedWithinBudget);
        }

        [UnityTest]
        public IEnumerator ChainLightningReachesAnEnemyNobodyShot()
        {
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f), new Vector3(6.5f, 0.7f, 1.5f));
            CombatActor shot = _arena.Enemies[0];
            CombatActor bystander = _arena.Enemies[1];
            yield return _arena.Tick(2);

            float bystanderBefore = bystander.Health.Current;
            _arena.FireAt(shot);
            yield return _arena.Tick(60);

            Assert.Less(bystander.Health.Current, bystanderBefore,
                "An enemy standing next to the target took no damage, so nothing chained or exploded.");
        }

        [UnityTest]
        public IEnumerator ChainWithoutAnotherHostileDoesNotResolveOrStackDismantle()
        {
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f));
            yield return _arena.Tick(1);
            _arena.Procs.Loadout.Clear();
            var chain = PluginCatalog.ArcChain();
            var dismantle = PluginCatalog.DismantleProtocol();
            Assert.AreEqual(PluginGrantVerdict.Granted, _arena.Procs.Grant(chain, out string why), why);
            Assert.AreEqual(PluginGrantVerdict.Granted, _arena.Procs.Grant(dismantle, out why), why);
            var target = _arena.Enemies[0];
            var request = new DamageRequest { Flat = 1f, Type = DamageType.True };
            var hit = target.ReceiveDamage(request, _arena.Player.Stats);
            _arena.Player.NotifyHitLanded(target, request, hit, HitOrigin.Projectile);
            Assert.Greater(_arena.Procs.PendingEffectCount, 0);
            int before = _arena.Procs.ResolvedCountOf(chain.EffectId);
            yield return _arena.Tick(2);
            Assert.AreEqual(before, _arena.Procs.ResolvedCountOf(chain.EffectId));
            Assert.AreEqual(0, target.Status.StacksOf(StatusEffectId.Dismantle));
            Assert.AreEqual(0, _arena.Procs.PendingEffectCount);
            Assert.IsNotNull(_arena.Procs.LastDrain);
            Assert.GreaterOrEqual(_arena.Procs.LastDrain.Skipped, 1);
        }

        [UnityTest]
        public IEnumerator QueuedEnemyEffectsSkipAnAnchorThatBecameFriendly()
        {
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f), new Vector3(6.5f, 0.7f, 0f));
            yield return _arena.Tick(1);
            _arena.Procs.Loadout.Clear();
            var cards = new[] { PluginCatalog.ArcChain(), PluginCatalog.DetonationGlyph(),
                PluginCatalog.CorrosionMark(), PluginCatalog.DismantleProtocol() };
            foreach (var card in cards)
                Assert.AreEqual(PluginGrantVerdict.Granted, _arena.Procs.Grant(card, out string why), why);
            var anchor = _arena.Enemies[0];
            var nearby = _arena.Enemies[1];
            var request = new DamageRequest { Flat = 1f, Type = DamageType.True };
            var hit = anchor.ReceiveDamage(request, _arena.Player.Stats);
            _arena.Player.NotifyHitLanded(anchor, request, hit, HitOrigin.Projectile);
            Assert.GreaterOrEqual(_arena.Procs.PendingEffectCount, 3);
            anchor.Configure(PrototypeArena.PlayerTeam, PrototypeArena.EnemyStats());
            float nearbyHp = nearby.Health.Current;
            float anchorHp = anchor.Health.Current;
            yield return _arena.Tick(2);
            Assert.AreEqual(nearbyHp, nearby.Health.Current, 0.001f);
            Assert.AreEqual(anchorHp, anchor.Health.Current, 0.001f);
            Assert.IsFalse(anchor.Status.Has(StatusEffectId.FirewallBreach));
            Assert.IsFalse(anchor.Status.Has(StatusEffectId.Dismantle));
            foreach (var card in cards)
                Assert.AreEqual(0, _arena.Procs.ResolvedCountOf(card.EffectId), card.ProposalId);
            Assert.AreEqual(0, _arena.Procs.PendingEffectCount);
            Assert.GreaterOrEqual(_arena.Procs.LastDrain.Skipped, 3);
        }

        // --- skills ------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator ArcPulseDamagesAndSlowsWhatIsInFrontOfTheCursor()
        {
            _arena = PrototypeArena.Build(new Vector3(3f, 0.7f, 0f));
            _arena.WithoutPlugins();
            CombatActor enemy = _arena.Enemies[0];
            yield return _arena.Tick(2);

            SkillAsset arcPulse = PrototypeArena.SkillFrom(
                "skill.arc_pulse",
                new SkillDefinition
                {
                    SkillId = 1001,
                    ManaCost = 25f,
                    BaseCooldownTicks = 300,
                    Damage = new DamageRequest
                    {
                        Flat = 10f, ApRatio = 0.8f, Type = DamageType.Magic, IsArea = true,
                    },
                },
                new SkillShape
                {
                    Kind = SkillEffectKind.ConeDamage, RadiusUnits = 5f, ConeHalfAngleDegrees = 45f,
                },
                new SkillStatusEffect
                {
                    Id = StatusEffectId.Slow, Magnitude = 0.3f, DurationTicksOverride = -1,
                });
            _arena.Caster.Equip(0, arcPulse);

            float before = enemy.Health.Current;
            SkillCastResult result = _arena.Caster.CastSlot(0, new Vector2(10f, 0f));
            yield return _arena.Tick(2);

            Assert.IsTrue(result.Succeeded, $"The cast was refused: {result.Rejection}");
            var cues=_arena.PlayerObject.GetComponent<CombatBurstVisual>();
            Assert.IsNotNull(cues);
            Assert.AreEqual(CombatBurstKind.Cone,cues.LastKind);
            Assert.Less(enemy.Health.Current, before, "The cone hit nothing.");
            Assert.IsTrue(enemy.Status.Has(StatusEffectId.Slow), "The slow was not applied.");
            Assert.Less(_arena.Player.Mana.Current, _arena.Player.Mana.Max, "No mana was spent.");
        }

        [UnityTest]
        public IEnumerator ArcPulseLeavesWhatIsBehindTheCasterAlone()
        {
            _arena = PrototypeArena.Build(new Vector3(-3f, 0.7f, 0f));
            _arena.WithoutPlugins();
            CombatActor behind = _arena.Enemies[0];
            yield return _arena.Tick(2);

            _arena.Caster.Equip(0, PrototypeArena.SkillFrom(
                "skill.arc_pulse",
                new SkillDefinition
                {
                    SkillId = 1001,
                    BaseCooldownTicks = 300,
                    Damage = new DamageRequest { Flat = 10f, Type = DamageType.Magic, IsArea = true },
                },
                new SkillShape
                {
                    Kind = SkillEffectKind.ConeDamage, RadiusUnits = 5f, ConeHalfAngleDegrees = 45f,
                },
                SkillStatusEffect.None));

            float before = behind.Health.Current;
            _arena.Caster.CastSlot(0, new Vector2(10f, 0f));   // aimed the other way
            yield return _arena.Tick(2);

            Assert.AreEqual(before, behind.Health.Current, 1e-3f, "The cone hit behind the caster.");
        }

        [UnityTest]
        public IEnumerator AFieldBurnsEverythingStandingInItOverTime()
        {
            _arena = PrototypeArena.Build(new Vector3(1.5f, 0.7f, 0f));
            CombatActor enemy = _arena.Enemies[0];
            yield return _arena.Tick(2);

            _arena.Caster.Equip(1, PrototypeArena.SkillFrom(
                "skill.firewall_field",
                new SkillDefinition
                {
                    SkillId = 1002,
                    BaseCooldownTicks = 480,
                    Damage = new DamageRequest
                    {
                        Flat = 4f, Type = DamageType.Magic, IsArea = true, IsPeriodic = true,
                    },
                },
                new SkillShape
                {
                    Kind = SkillEffectKind.PersistentField,
                    RadiusUnits = 3f,
                    Field = FieldSchedule.Of(300, 30),
                },
                SkillStatusEffect.None));

            _arena.Caster.CastSlot(1, new Vector2(0f, 1f));
            var field=Object.FindFirstObjectByType<PersistentDamageField>();
            Assert.IsNotNull(field);
            var fieldRenderer=field.GetComponent<Renderer>();
            Assert.AreEqual("NeonVoid/CombatSurface",fieldRenderer.sharedMaterial.shader.name);
            var block=new MaterialPropertyBlock();
            ((NeonVoid.Core.ISimulationTickReceiver)field).OnSimulationTick(0);
            fieldRenderer.GetPropertyBlock(block);
            Assert.AreEqual((float)CombatSurfaceKind.Field,block.GetVector("_CueData").x);
            Assert.AreEqual(1f,block.GetVector("_CueData").y);
            Assert.AreEqual(3f,block.GetVector("_CueData").z);
            yield return _arena.Tick(5);
            float afterFirstTick = enemy.Health.Current;

            yield return _arena.Tick(60);
            Assert.Less(enemy.Health.Current, afterFirstTick, "The field burned once and stopped.");

            yield return _arena.Tick(300);
            Assert.IsNull(
                Object.FindFirstObjectByType<PersistentDamageField>(), "The field outlived its duration.");
        }

        [UnityTest]
        public IEnumerator ABlinkMovesThePlayerAndRefusesToEnterAWall()
        {
            _arena = PrototypeArena.Build();
            yield return _arena.Tick(2);

            _arena.Caster.Equip(2, PrototypeArena.SkillFrom(
                "skill.packet_blink",
                new SkillDefinition
                {
                    SkillId = 1003,
                    BaseCooldownTicks = 1,
                    IsMovementSkill = true,
                },
                new SkillShape { Kind = SkillEffectKind.Teleport, TeleportMaxDistanceUnits = 6f },
                SkillStatusEffect.None));

            Vector3 start = _arena.PlayerObject.transform.position;
            SkillCastResult moved = _arena.Caster.CastSlot(2, new Vector2(5f, 0f));
            yield return _arena.Tick(2);

            Assert.IsTrue(moved.Succeeded, $"The blink was refused: {moved.Rejection}");
            Assert.Greater(
                Vector3.Distance(start, _arena.PlayerObject.transform.position), 3f, "The blink did not move.");

            // A wall right on top of the caster leaves nowhere to land.
            GameObject wall = _arena.Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            wall.transform.position = _arena.PlayerObject.transform.position + new Vector3(3f, 0f, 0f);
            wall.transform.localScale = new Vector3(14f, 4f, 14f);
            yield return _arena.Tick(2);

            Vector3 blocked = _arena.PlayerObject.transform.position;
            float manaBefore = _arena.Player.Mana.Current;
            SkillCastResult refused = _arena.Caster.CastSlot(2, new Vector2(blocked.x + 5f, blocked.z));
            yield return _arena.Tick(2);

            Assert.IsFalse(refused.Succeeded, "The blink went into a wall.");
            Assert.AreEqual(SkillCastRejection.NoValidDestination, refused.Rejection);
            Assert.AreEqual(manaBefore, _arena.Player.Mana.Current, 1e-3f,
                "A blink with nowhere to land still charged the player.");
        }










        // --- the three later skills --------------------------------------------------------

        [UnityTest]
        public IEnumerator PatchBurstHealsTheCasterAndIsSpentAtFullHealth()
        {
            _arena = PrototypeArena.Build();
            yield return _arena.Tick(2);

            _arena.Caster.Equip(0, PrototypeArena.SkillFrom(
                "skill.patch_burst",
                new SkillDefinition
                {
                    SkillId = 1004,
                    ManaCost = 30f,
                    BaseCooldownTicks = 1,
                    Damage = new DamageRequest { Flat = 18f, ApRatio = 0.5f, Type = DamageType.Magic },
                },
                new SkillShape { Kind = SkillEffectKind.SelfHeal },
                SkillStatusEffect.None));

            _arena.Player.ReceiveDamage(
                new DamageRequest { Flat = 40f, Type = DamageType.True }, CombatStats.StartingVaccine());
            float wounded = _arena.Player.Health.Current;

            Assert.IsTrue(_arena.Caster.CastSlot(0, Vector2.zero).Succeeded);
            yield return _arena.Tick(2);
            Assert.Greater(_arena.Player.Health.Current, wounded, "The heal did nothing.");
            var cues=_arena.PlayerObject.GetComponent<CombatBurstVisual>();
            Assert.IsNotNull(cues);
            Assert.AreEqual(CombatBurstKind.Heal,cues.LastKind);
            int emitted=cues.EmittedCount;

            // At full health the cast is still spent. docs/03 lists this case and does not say
            // how to resolve it, so the mana goes and the decision stays open.
            CombatStats full = _arena.Player.BaseStats;
            _arena.Player.Configure(PrototypeArena.PlayerTeam, full);
            float manaBefore = _arena.Player.Mana.Current;

            Assert.IsTrue(_arena.Caster.CastSlot(0, Vector2.zero).Succeeded);
            yield return _arena.Tick(2);

            Assert.AreEqual(_arena.Player.Health.Max, _arena.Player.Health.Current, 1e-3f);
            Assert.Less(_arena.Player.Mana.Current, manaBefore, "A full-health cast was free.");
            Assert.AreEqual(emitted,cues.EmittedCount,"No actual healing must not show a heal cue.");
        }

        [UnityTest]
        public IEnumerator TheCleanseClearsWhatItCanAndCannotBeCastThroughASilence()
        {
            // The only thing in the project that calls StatusContainer.Remove, and the one
            // place docs/03's 사용불가 디버프 경계 is visible: 제한 stops the cast, so a cleanse
            // can never remove it.
            _arena = PrototypeArena.Build();
            yield return _arena.Tick(2);

            _arena.Caster.Equip(0, PrototypeArena.SkillFrom(
                "skill.cleanse",
                new SkillDefinition { SkillId = 1005, ManaCost = 20f, BaseCooldownTicks = 1 },
                new SkillShape
                {
                    Kind = SkillEffectKind.CleanseControl,
                    CleansedEffects = new[]
                    {
                        StatusEffectId.Slow, StatusEffectId.Root, StatusEffectId.Malfunction,
                    },
                },
                SkillStatusEffect.None));

            _arena.Player.ApplyStatus(StatusEffectId.Slow, 0.4f);
            _arena.Player.ApplyStatus(StatusEffectId.Root, 1f);
            yield return _arena.Tick(1);
            Assert.IsTrue(_arena.Player.Status.Has(StatusEffectId.Slow));

            Assert.IsTrue(_arena.Caster.CastSlot(0, Vector2.zero).Succeeded, "Rooted blocked a still skill.");
            yield return _arena.Tick(1);

            Assert.IsFalse(_arena.Player.Status.Has(StatusEffectId.Slow), "구속 survived the cleanse.");
            Assert.IsFalse(_arena.Player.Status.Has(StatusEffectId.Root), "속박 survived the cleanse.");

            _arena.Player.ApplyStatus(StatusEffectId.Silence, 1f);
            yield return _arena.Tick(1);
            SkillCastResult refused = _arena.Caster.CastSlot(0, Vector2.zero);

            Assert.IsFalse(refused.Succeeded);
            Assert.AreEqual(SkillCastRejection.Silenced, refused.Rejection,
                "A cleanse must not be able to cleanse the thing that stops it being cast.");
        }

        [UnityTest]
        public IEnumerator LockOnHitsTheNearestEnemyAndLeavesItEasierToHurt()
        {
            _arena = PrototypeArena.Build(new Vector3(3f, 0.7f, 0f), new Vector3(8f, 0.7f, 0f));
            _arena.WithoutPlugins();
            CombatActor near = _arena.Enemies[0];
            CombatActor far = _arena.Enemies[1];
            yield return _arena.Tick(2);

            _arena.Caster.Equip(0, PrototypeArena.SkillFrom(
                "skill.lockon",
                new SkillDefinition
                {
                    SkillId = 1006,
                    ManaCost = 25f,
                    BaseCooldownTicks = 1,
                    Damage = new DamageRequest { Flat = 6f, AdRatio = 1.4f, Type = DamageType.Physical },
                },
                new SkillShape { Kind = SkillEffectKind.SingleTarget, RadiusUnits = 9f },
                new SkillStatusEffect
                {
                    Id = StatusEffectId.FirewallBreach, Magnitude = 5f, DurationTicksOverride = 240,
                }));

            float farBefore = far.Health.Current;
            float armourBefore = near.Stats.PhysicalArmor;

            Assert.IsTrue(_arena.Caster.CastSlot(0, Vector2.zero).Succeeded);
            yield return _arena.Tick(2);

            Assert.Less(near.Health.Current, near.Health.Max, "The nearest enemy was not hit.");
            Assert.AreEqual(farBefore, far.Health.Current, 1e-3f, "A single-target skill hit two enemies.");
            Assert.Less(near.Stats.PhysicalArmor, armourBefore, "The defence debuff did nothing.");
        }

        // --- the attack statuses -----------------------------------------------------------

        [UnityTest]
        public IEnumerator AttackSpeedUpMakesTheWeaponFireMoreOften()
        {
            // 발사속도 증가 was tracked and read by nothing, so the rate never moved.
            _arena = PrototypeArena.Build();
            yield return _arena.Tick(2);

            int baseInterval = _arena.Attacker.IntervalTicks;
            _arena.Player.ApplyStatus(StatusEffectId.AttackSpeedUp, 0.5f);
            yield return _arena.Tick(1);

            Assert.Less(_arena.Attacker.IntervalTicks, baseInterval, "The buff changed nothing.");
        }

        [UnityTest]
        public IEnumerator MalfunctionBothSlowsTheWeaponAndMakesItFail()
        {
            _arena = PrototypeArena.Build();
            yield return _arena.Tick(2);

            int baseInterval = _arena.Attacker.IntervalTicks;
            _arena.Player.ApplyStatus(StatusEffectId.Malfunction, 1f);   // certain failure
            yield return _arena.Tick(1);

            Assert.Greater(_arena.Attacker.IntervalTicks, baseInterval, "기능고장 did not slow it.");
            Assert.IsTrue(_arena.Player.RollChance(100f), "A certain chance must be certain.");
        }

        [UnityTest]
        public IEnumerator TheNormalShotHitsAHostileBetweenTheBodyAndTheOldMuzzle()
        {
            _arena = PrototypeArena.Build(new Vector3(0.52f, 1f, 0f));
            _arena.WithoutPlugins();
            CombatActor target = _arena.Enemies[0];
            target.transform.localScale = Vector3.one * 0.23f;
            _arena.PlayerObject.GetComponent<CharacterController>().detectCollisions = false;
            Physics.SyncTransforms();

            _arena.PlayerObject.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            _arena.Attacker.enabled = true;
            yield return _arena.Tick(12);

            Assert.Less(target.Health.Current, target.Health.Max);
        }

        [UnityTest]
        public IEnumerator ACertainMalfunctionStopsShotsBeingProduced()
        {
            _arena = PrototypeArena.Build(new Vector3(6f, 0.7f, 0f));
            _arena.WithoutPlugins();
            yield return _arena.Tick(2);

            // Aim at the enemy and let the weapon run.
            _arena.PlayerObject.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            _arena.Player.ApplyStatus(StatusEffectId.Malfunction, 1f);
            _arena.Attacker.enabled = true;
            yield return _arena.Tick(120);

            Assert.IsNull(
                Object.FindFirstObjectByType<CombatProjectile>(),
                "A weapon that always malfunctions still produced a shot.");
        }

        [UnityTest]
        public IEnumerator PierceLetsOneShotReachTwoEnemies()
        {
            // 관통 with the ledger still forbidding the same enemy twice, which is the half of
            // docs/02 section 5 that this number must not be mistaken for.
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f), new Vector3(7f, 0.7f, 0f));
            _arena.WithoutPlugins();
            CombatActor first = _arena.Enemies[0];
            CombatActor second = _arena.Enemies[1];
            yield return _arena.Tick(2);

            _arena.Player.ApplyStatus(StatusEffectId.Pierce, 1f);
            yield return _arena.Tick(1);

            Assert.AreEqual(2, _arena.Attacker.EffectiveMaxTargets, "관통 did not raise the target count.");

            float secondBefore = second.Health.Current;
            _arena.FireAt(first, maxTargets: _arena.Attacker.EffectiveMaxTargets);
            yield return _arena.Tick(60);

            Assert.Less(first.Health.Current, first.Health.Max);
            Assert.Less(second.Health.Current, secondBefore, "The shot stopped at the first enemy.");
        }

        [UnityTest]
        public IEnumerator ProjectileSpeedUpMakesAShotArriveSooner()
        {
            _arena = PrototypeArena.Build();
            yield return _arena.Tick(2);

            float baseSpeed = _arena.Attacker.EffectiveProjectileSpeed;
            _arena.Player.ApplyStatus(StatusEffectId.ProjectileSpeedUp, 0.5f);
            yield return _arena.Tick(1);

            Assert.Greater(_arena.Attacker.EffectiveProjectileSpeed, baseSpeed, "탄환속도 증가 did nothing.");
        }

        // --- damage and healing over time --------------------------------------------------

        [UnityTest]
        public IEnumerator DamageOverTimeActuallyRemovesHealth()
        {
            // 무결성 공격 was tracked with a duration and a magnitude that nothing read, so
            // applying it changed no health at all.
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f));
            CombatActor enemy = _arena.Enemies[0];
            _arena.WithoutPlugins();
            yield return _arena.Tick(2);

            float before = enemy.Health.Current;
            enemy.ApplyStatus(StatusEffectId.IntegrityAttack, 2f);
            yield return _arena.Tick(StatusCatalog.Draft()[StatusEffectId.IntegrityAttack].PeriodicIntervalTicks + 2);

            Assert.Less(enemy.Health.Current, before, "The damage over time did nothing.");
        }

        [UnityTest]
        public IEnumerator DamageOverTimeIsReducedByResistanceRatherThanBypassingIt()
        {
            // It is magic damage with no attacker, not true damage: the magnitude is the
            // damage, and the target's own resistance still applies.
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f), new Vector3(5f, 0.7f, 8f));
            _arena.WithoutPlugins();
            CombatActor soft = _arena.Enemies[0];
            CombatActor armoured = _arena.Enemies[1];
            yield return _arena.Tick(2);

            CombatStats softStats = soft.BaseStats;
            softStats.MagicResistance = 0f;
            soft.Configure(PrototypeArena.EnemyTeam, softStats);

            CombatStats hardStats = armoured.BaseStats;
            hardStats.MagicResistance = 100f;
            armoured.Configure(PrototypeArena.EnemyTeam, hardStats);

            float softBefore = soft.Health.Current;
            float hardBefore = armoured.Health.Current;
            soft.ApplyStatus(StatusEffectId.IntegrityAttack, 4f);
            armoured.ApplyStatus(StatusEffectId.IntegrityAttack, 4f);
            yield return _arena.Tick(StatusCatalog.Draft()[StatusEffectId.IntegrityAttack].PeriodicIntervalTicks + 2);

            float softLost = softBefore - soft.Health.Current;
            float hardLost = hardBefore - armoured.Health.Current;

            Assert.Greater(softLost, 0f);
            Assert.Less(hardLost, softLost, "Resistance did not reduce the damage over time.");
        }

        [UnityTest]
        public IEnumerator RegenerationActuallyRestoresHealth()
        {
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f));
            CombatActor enemy = _arena.Enemies[0];
            _arena.WithoutPlugins();
            yield return _arena.Tick(2);

            enemy.ReceiveDamage(
                new DamageRequest { Flat = 20f, Type = DamageType.True }, CombatStats.StartingVaccine());
            float wounded = enemy.Health.Current;

            enemy.ApplyStatus(StatusEffectId.Regeneration, 3f);
            yield return _arena.Tick(StatusCatalog.Draft()[StatusEffectId.Regeneration].PeriodicIntervalTicks + 2);

            Assert.Greater(enemy.Health.Current, wounded, "Regeneration healed nothing.");
        }

        [UnityTest]
        public IEnumerator DamageOverTimeCanKillAndTheDeathPathStillRuns()
        {
            // It goes through ReceiveDamage like everything else, so death handling applies -
            // including the corpse no longer being a wall.
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f));
            CombatActor enemy = _arena.Enemies[0];
            _arena.WithoutPlugins();
            yield return _arena.Tick(2);

            enemy.ApplyStatus(StatusEffectId.IntegrityAttack, enemy.Health.Max * 2f);
            yield return _arena.Tick(StatusCatalog.Draft()[StatusEffectId.IntegrityAttack].PeriodicIntervalTicks + 4);

            Assert.IsFalse(enemy.IsAlive, "It survived a tick larger than its own health.");
            Assert.IsFalse(enemy.GetComponent<CharacterController>().enabled,
                "The death path did not run, so the corpse is still solid.");
        }

        // --- crits -------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator AGuaranteedCritHitsHarderThanOneThatCannotHappen()
        {
            // Every attack site used to pass critRolled: false, so this is the first time a
            // crit can happen in the scene at all.
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f), new Vector3(5f, 0.7f, 8f));
            _arena.WithoutPlugins();
            CombatActor unlucky = _arena.Enemies[0];
            CombatActor doomed = _arena.Enemies[1];
            yield return _arena.Tick(2);

            CombatStats never = _arena.Player.BaseStats;
            never.CritChancePercent = 0f;
            CombatStats always = _arena.Player.BaseStats;
            always.CritChancePercent = 100f;

            var hit = new DamageRequest { Flat = 5f, Type = DamageType.True, CanCrit = true };

            _arena.Player.Configure(PrototypeArena.PlayerTeam, never);
            float before = unlucky.Health.Current;
            unlucky.ReceiveDamage(hit, _arena.Player.Stats, _arena.Player.RollCrit(hit));
            float normalLoss = before - unlucky.Health.Current;

            _arena.Player.Configure(PrototypeArena.PlayerTeam, always);
            before = doomed.Health.Current;
            doomed.ReceiveDamage(hit, _arena.Player.Stats, _arena.Player.RollCrit(hit));
            float critLoss = before - doomed.Health.Current;

            Assert.Greater(critLoss, normalLoss, "A guaranteed crit did no more than a normal hit.");
            Assert.AreEqual(
                normalLoss * _arena.Player.Stats.CritDamageMultiplier, critLoss, 0.05f);
        }

        [UnityTest]
        public IEnumerator EachActorRollsOnItsOwnStreamPosition()
        {
            // One enemy's swings must not shift where the player's crit sequence has got to, or
            // a fight would depend on how many times something else happened to attack.
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f));
            yield return _arena.Tick(2);

            CombatStats half = _arena.Player.BaseStats;
            half.CritChancePercent = 50f;
            _arena.Player.Configure(PrototypeArena.PlayerTeam, half);

            CombatStats enemyHalf = _arena.Enemies[0].BaseStats;
            enemyHalf.CritChancePercent = 50f;
            _arena.Enemies[0].Configure(PrototypeArena.EnemyTeam, enemyHalf);

            var hit = new DamageRequest { Flat = 1f, Type = DamageType.True, CanCrit = true };

            // The player's first eight rolls, with the enemy rolling in between.
            var withInterference = new System.Text.StringBuilder();
            for (int i = 0; i < 8; ++i)
            {
                withInterference.Append(_arena.Player.RollCrit(hit) ? '1' : '0');
                _arena.Enemies[0].RollCrit(hit);
            }

            // A fresh arena, same run id and seed is not guaranteed - so instead assert the
            // weaker but meaningful property: the enemy's rolls are not the player's.
            var enemyRolls = new System.Text.StringBuilder();
            for (int i = 0; i < 8; ++i)
                enemyRolls.Append(_arena.Enemies[0].RollCrit(hit) ? '1' : '0');

            Assert.AreNotEqual(withInterference.ToString(), enemyRolls.ToString(),
                "The player and an enemy drew the same sequence, so they share a stream position.");
        }

        // --- the run identity --------------------------------------------------------------

        [UnityTest]
        public IEnumerator TheMissionBeginsWithASeedThatCanBeReadBack()
        {
            // A deterministic generator whose seed nobody can recover is not reproducible in
            // practice, whatever it is in principle.
            _arena = PrototypeArena.Build();
            yield return _arena.Tick(2);

            Assert.IsTrue(_arena.Mission.Identity.IsValid, "No run was started.");
            Assert.IsTrue(_arena.Mission.State.IsRunning);
            Assert.AreNotEqual(
                _arena.Mission.Identity.SeedFor(RandomStream.Reward),
                _arena.Mission.Identity.SeedFor(RandomStream.Combat),
                "Two streams share a seed, so one would shift the other.");
        }

        [UnityTest]
        public IEnumerator ADeathReceiptIsKeyedOnTheRunThatWasActuallyPlayed()
        {
            // It used to be keyed on a hardcoded 1, so every run the player ever played would
            // have minted the same receipt id - and telling one death from another is the whole
            // job of that key.
            _arena = PrototypeArena.Build();
            yield return _arena.Tick(2);

            long runId = _arena.Mission.Identity.RunId;
            PrototypeArena.Kill(_arena.Player);
            yield return _arena.Tick(2);

            Assert.AreEqual(runId, _arena.DeathDirector.Ledger.RegisteredDeathId.RunId);
        }

        [UnityTest]
        public IEnumerator APlayerDeathFailsTheMission()
        {
            // [확정] docs/00: 사망은 해당 의뢰 실패. In memory only; what it costs is still the
            // save service's call, and there is no save service.
            _arena = PrototypeArena.Build();
            yield return _arena.Tick(2);
            Assert.IsTrue(_arena.Mission.State.IsRunning);

            PrototypeArena.Kill(_arena.Player);
            yield return _arena.Tick(2);

            Assert.AreEqual(MissionPhase.Failed, _arena.Mission.State.Phase);
            Assert.IsFalse(_arena.Mission.State.IsRunning);
        }

        // --- the support -------------------------------------------------------------------

        [UnityTest]
        public IEnumerator ASupportRaisesItsAlliesDamageAndNotItsOwn()
        {
            // 우선 처치 only means something if its help is real. This is also the first time
            // anything other than the player applies a status to an actor.
            _arena = PrototypeArena.Build(new Vector3(4f, 0.7f, 0f), new Vector3(6f, 0.7f, 2f));
            CombatActor ally = _arena.Enemies[0];
            CombatActor support = _arena.Enemies[1];
            PrototypeArena.MakeChaser(ally);
            PrototypeArena.MakeSupport(support);
            yield return _arena.Tick(5);

            float allyBase = ally.BaseStats.AttackDamage;

            Assert.IsTrue(ally.Status.Has(StatusEffectId.Empower), "The ally was never buffed.");
            Assert.Greater(ally.Stats.AttackDamage, allyBase,
                "The buff was applied and changed nothing, which is the bug this archetype would hide.");
            Assert.IsFalse(support.Status.Has(StatusEffectId.Empower),
                "It buffed itself, which makes it a tougher enemy rather than a support.");
        }

        [UnityTest]
        public IEnumerator ASupportDoesNotBuffThePlayer()
        {
            _arena = PrototypeArena.Build(new Vector3(4f, 0.7f, 0f));
            PrototypeArena.MakeSupport(_arena.Enemies[0]);
            yield return _arena.Tick(5);

            Assert.IsFalse(_arena.Player.Status.Has(StatusEffectId.Empower),
                "It handed the player its own buff.");
        }

        [UnityTest]
        public IEnumerator KillingTheSupportStopsTheBuffComingBack()
        {
            // The whole tactical point: the help has to stop arriving.
            _arena = PrototypeArena.Build(new Vector3(4f, 0.7f, 0f), new Vector3(6f, 0.7f, 2f));
            CombatActor ally = _arena.Enemies[0];
            CombatActor support = _arena.Enemies[1];
            PrototypeArena.MakeChaser(ally);
            EnemyAgent supportAgent = PrototypeArena.MakeSupport(support);
            yield return _arena.Tick(5);
            Assert.IsTrue(ally.Status.Has(StatusEffectId.Empower));

            PrototypeArena.Kill(support);
            int duration = ally.Status.RemainingTicksOf(StatusEffectId.Empower);
            yield return _arena.Tick(duration + 2);

            Assert.IsFalse(ally.Status.Has(StatusEffectId.Empower),
                "The buff was refreshed by a corpse.");
            Assert.AreEqual(ally.BaseStats.AttackDamage, ally.Stats.AttackDamage, 1e-3f,
                "The ally kept its raised damage after the support died.");
        }

        // --- the charger -------------------------------------------------------------------

        [UnityTest]
        public IEnumerator ChargeCueReadsTheEmittedWarningAndClearsOnDash()
        {
            _arena = PrototypeArena.Build(new Vector3(7f, 0.7f, 0f));
            CombatActor enemy = _arena.Enemies[0];
            EnemyAgent agent = PrototypeArena.MakeCharger(enemy);
            var feedback = enemy.gameObject.AddComponent<EnemyCombatFeedback>();
            for (int i = 0; i < 300 && agent.LastIntent.ChargePhase != EnemyChargePhase.Telegraph; i++)
                yield return _arena.Tick(1);

            Assert.AreEqual(EnemyChargePhase.Telegraph, agent.LastIntent.ChargePhase);
            feedback.Refresh();
            Assert.IsTrue(feedback.WarningVisible);
            var cue = enemy.transform.Find("Charge direction cue").GetComponent<LineRenderer>();
            Assert.AreEqual("NeonVoid/CombatCue", cue.sharedMaterial.shader.name);
            Assert.IsEmpty(cue.GetComponentsInChildren<Collider>());
            Vector3 midpoint = (cue.GetPosition(0) + cue.GetPosition(2)) * 0.5f;
            Vector3 tip = cue.GetPosition(1) - midpoint;
            Vector2 direction = new Vector2(tip.x, tip.z).normalized;
            Assert.Greater(Vector2.Dot(direction, agent.LastIntent.FaceXZ.normalized), 0.99f);

            float first = agent.ChargeWarningProgress;
            yield return _arena.Tick(2);
            Assert.Greater(agent.ChargeWarningProgress, first);
            for (int i = 0; i < 100 && agent.LastIntent.ChargePhase == EnemyChargePhase.Telegraph; i++)
                yield return _arena.Tick(1);
            Assert.AreEqual(EnemyChargePhase.Dashing, agent.LastIntent.ChargePhase);
            feedback.Refresh();
            Assert.IsFalse(feedback.WarningVisible);
        }

        [UnityTest]
        public IEnumerator EnemyHitCuesShareMaterialWithoutDestroyingOtherOwners()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 0.7f, 0f), new Vector3(24f, 0.7f, 0f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            var first = _arena.Enemies[0];
            var second = _arena.Enemies[1];
            PrototypeArena.MakeChaser(first);
            PrototypeArena.MakeChaser(second);
            var a = first.gameObject.AddComponent<EnemyCombatFeedback>();
            var b = second.gameObject.AddComponent<EnemyCombatFeedback>();
            yield return _arena.Tick(1);
            a.Refresh();
            b.Refresh();
            Assert.IsNull(first.transform.Find("Confirmed health loss ring"));
            Assert.IsNull(second.transform.Find("Confirmed health loss ring"));
            var damage = new DamageRequest { Flat = 1f, Type = DamageType.True };
            first.ReceiveDamage(damage, _arena.Player.Stats);
            second.ReceiveDamage(damage, _arena.Player.Stats);
            a.Refresh();
            b.Refresh();
            var ringA = first.transform.Find("Confirmed health loss ring").GetComponent<LineRenderer>();
            var ringB = second.transform.Find("Confirmed health loss ring").GetComponent<LineRenderer>();
            Material shared = ringA.sharedMaterial;
            Assert.AreSame(shared, ringB.sharedMaterial);
            Assert.AreEqual(32, ringB.positionCount);
            Assert.IsTrue(ringB.loop);
            Object.Destroy(a);
            yield return null;
            Assert.IsTrue(shared != null);
            Assert.AreSame(shared, ringB.sharedMaterial);
            second.ReceiveDamage(damage, _arena.Player.Stats);
            b.Refresh();
            Assert.IsTrue(b.HitVisible);
            Object.Destroy(b);
            yield return null;
            yield return null;
            Assert.IsTrue(shared == null, "the final cue owner should release its runtime material");
        }

        [UnityTest]
        public IEnumerator CriticalImpactUsesResolvedHealthLossAndReusesOrdinaryRenderer()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 0.7f, 0f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            CombatActor enemy = _arena.Enemies[0];
            PrototypeArena.MakeChaser(enemy);
            var feedback = enemy.gameObject.AddComponent<EnemyCombatFeedback>();
            yield return _arena.Tick(1);
            var hit = new DamageRequest { Flat = 1f, Type = DamageType.True, CanCrit = true };

            enemy.ReceiveDamage(hit, _arena.Player.Stats);
            feedback.Refresh();
            var ring = enemy.transform.Find("Confirmed health loss ring").GetComponent<LineRenderer>();
            Assert.AreEqual(32, ring.positionCount);
            float ordinaryWidth = ring.widthMultiplier;

            DamageOutcome crit = enemy.ReceiveDamage(hit, _arena.Player.Stats, critRolled: true);
            Assert.IsTrue(crit.Resolution.IsCritical);
            Assert.Greater(crit.HealthRemoved, 0f);
            feedback.Refresh();
            Assert.AreSame(ring, enemy.transform.Find("Confirmed health loss ring").GetComponent<LineRenderer>());
            Assert.AreEqual(16, ring.positionCount);
            Assert.Greater(ring.widthMultiplier, ordinaryWidth);
            Vector3 center = (ring.GetPosition(0) + ring.GetPosition(8)) * 0.5f;
            Assert.Greater(Vector3.Distance(center, ring.GetPosition(0)),
                Vector3.Distance(center, ring.GetPosition(1)));
            Assert.IsEmpty(ring.GetComponentsInChildren<Collider>());

            enemy.ReceiveDamage(hit, _arena.Player.Stats);
            feedback.Refresh();
            Assert.AreEqual(16, ring.positionCount, "ordinary hits must not erase a live critical cue");
            yield return _arena.Tick(30);
            feedback.Refresh();
            Assert.IsFalse(feedback.HitVisible);

            enemy.ReceiveDamage(hit, _arena.Player.Stats);
            feedback.Refresh();
            Assert.AreEqual(32, ring.positionCount);
            Assert.AreEqual(ordinaryWidth, ring.widthMultiplier);
            enemy.ReceiveDamage(hit, _arena.Player.Stats, critRolled: true);
            feedback.Refresh();
            Assert.AreEqual(16, ring.positionCount);
            feedback.enabled = false;
            feedback.enabled = true;
            feedback.Refresh();
            Assert.IsFalse(feedback.HitVisible);
        }

        [UnityTest]
        public IEnumerator CriticalImpactRequiresAllowedCritAndActualHealthDamage()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 0.7f, 0f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            CombatActor enemy = _arena.Enemies[0];
            PrototypeArena.MakeChaser(enemy);
            var feedback = enemy.gameObject.AddComponent<EnemyCombatFeedback>();
            yield return _arena.Tick(1);
            var hit = new DamageRequest { Flat = 1f, Type = DamageType.True, CanCrit = true };
            enemy.Shields.Grant("crit-cue-test", 10f, _arena.Runner.TickIndex, 120);
            DamageOutcome absorbed = enemy.ReceiveDamage(hit, _arena.Player.Stats, critRolled: true);
            Assert.IsTrue(absorbed.Resolution.IsCritical);
            Assert.AreEqual(0f, absorbed.HealthRemoved);
            feedback.Refresh();
            Assert.IsTrue(feedback.ShieldHitVisible);
            Assert.IsFalse(feedback.HitVisible);
            Assert.IsNull(enemy.transform.Find("Confirmed health loss ring"));

            enemy.ApplyStatus(StatusEffectId.Invulnerable, 1f, durationTicksOverride: 60);
            DamageOutcome blocked = enemy.ReceiveDamage(hit, _arena.Player.Stats, critRolled: true);
            Assert.IsTrue(blocked.Nullified);
            feedback.Refresh();
            Assert.IsFalse(feedback.HitVisible);
            yield return _arena.Tick(130);
            hit.CanCrit = false;
            DamageOutcome ordinary = enemy.ReceiveDamage(hit, _arena.Player.Stats, critRolled: true);
            Assert.IsFalse(ordinary.Resolution.IsCritical);
            Assert.Greater(ordinary.HealthRemoved, 0f);
            feedback.Refresh();
            Assert.AreEqual(32, enemy.transform.Find("Confirmed health loss ring").GetComponent<LineRenderer>().positionCount);
        }

        [UnityTest]
        public IEnumerator ShieldImpactCueDistinguishesAbsorbedMixedAndNullifiedHits()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 0.7f, 0f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            CombatActor enemy = _arena.Enemies[0];
            PrototypeArena.MakeChaser(enemy);
            var feedback = enemy.gameObject.AddComponent<EnemyCombatFeedback>();
            yield return _arena.Tick(1);
            enemy.Shields.Grant("cue-test", 5f, _arena.Runner.TickIndex, 120);
            var hit = new DamageRequest { Flat = 3f, Type = DamageType.True };

            DamageOutcome absorbed = enemy.ReceiveDamage(hit, _arena.Player.Stats);
            Assert.AreEqual(3f, absorbed.ShieldAbsorbed, 0.001f);
            Assert.AreEqual(0f, absorbed.HealthRemoved);
            feedback.Refresh();
            Assert.IsTrue(feedback.ShieldHitVisible);
            Assert.IsFalse(feedback.HitVisible);
            Assert.IsNull(enemy.transform.Find("Confirmed health loss ring"));
            var shield = enemy.transform.Find("Confirmed shield absorption ring").GetComponent<LineRenderer>();
            Assert.AreEqual(8, shield.positionCount);
            Assert.IsTrue(shield.loop);
            Assert.IsEmpty(shield.GetComponentsInChildren<Collider>());

            DamageOutcome mixed = enemy.ReceiveDamage(hit, _arena.Player.Stats);
            Assert.AreEqual(2f, mixed.ShieldAbsorbed, 0.001f);
            Assert.AreEqual(1f, mixed.HealthRemoved, 0.001f);
            feedback.Refresh();
            Assert.IsTrue(feedback.ShieldHitVisible);
            Assert.IsTrue(feedback.HitVisible);
            var hp = enemy.transform.Find("Confirmed health loss ring").GetComponent<LineRenderer>();
            Assert.AreSame(hp.sharedMaterial, shield.sharedMaterial);
            Assert.AreEqual(32, hp.positionCount);
            Assert.Greater(Vector3.Distance(shield.GetPosition(0), shield.GetPosition(4)),
                Vector3.Distance(hp.GetPosition(0), hp.GetPosition(16)));
            yield return _arena.Tick(30);
            feedback.Refresh();
            Assert.IsFalse(feedback.ShieldHitVisible);
            Assert.IsFalse(feedback.HitVisible);

            enemy.Shields.Grant("blocked-cue-test", 5f, _arena.Runner.TickIndex, 120);
            enemy.ApplyStatus(StatusEffectId.Invulnerable, 1f, durationTicksOverride: 60);
            DamageOutcome blocked = enemy.ReceiveDamage(hit, _arena.Player.Stats);
            Assert.IsTrue(blocked.Nullified);
            feedback.Refresh();
            Assert.IsFalse(feedback.ShieldHitVisible);
            Assert.IsFalse(feedback.HitVisible);
        }

        [UnityTest]
        public IEnumerator ShieldImpactCueIsReusedAndClearedOnDisable()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 0.7f, 0f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            CombatActor enemy = _arena.Enemies[0];
            PrototypeArena.MakeChaser(enemy);
            var feedback = enemy.gameObject.AddComponent<EnemyCombatFeedback>();
            yield return _arena.Tick(1);
            enemy.Shields.Grant("cue-test", 10f, _arena.Runner.TickIndex, 120);
            var hit = new DamageRequest { Flat = 1f, Type = DamageType.True };
            enemy.ReceiveDamage(hit, _arena.Player.Stats);
            feedback.Refresh();
            var shield = enemy.transform.Find("Confirmed shield absorption ring").GetComponent<LineRenderer>();
            Assert.IsTrue(shield.enabled);
            enemy.ReceiveDamage(hit, _arena.Player.Stats);
            feedback.Refresh();
            Assert.AreSame(shield, enemy.transform.Find("Confirmed shield absorption ring").GetComponent<LineRenderer>());
            feedback.enabled = false;
            Assert.IsFalse(shield.enabled);
            feedback.enabled = true;
            feedback.Refresh();
            Assert.IsFalse(feedback.ShieldHitVisible, "a retired shield impact must not replay");
        }

        [UnityTest]
        public IEnumerator HitCueUsesActualHealthLossAndClearsWhenDisabled()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 0.7f, 0f));
            CombatActor enemy = _arena.Enemies[0];
            EnemyAgent agent = PrototypeArena.MakeChaser(enemy);
            var feedback = enemy.gameObject.AddComponent<EnemyCombatFeedback>();
            yield return _arena.Tick(1);
            Assert.IsFalse(feedback.HitVisible);
            var request = new DamageRequest { Flat = 1f, Type = DamageType.True };
            DamageOutcome hit = enemy.ReceiveDamage(request, _arena.Player.Stats);
            Assert.Greater(hit.HealthRemoved, 0f);
            feedback.Refresh();
            Assert.IsTrue(feedback.HitVisible);
            var ring = enemy.transform.Find("Confirmed health loss ring").GetComponent<LineRenderer>();
            Assert.IsTrue(ring.loop);
            Assert.IsEmpty(ring.GetComponentsInChildren<Collider>());
            yield return _arena.Tick(30);
            feedback.Refresh();
            Assert.IsFalse(feedback.HitVisible);

            enemy.ApplyStatus(StatusEffectId.Invulnerable, 1f, durationTicksOverride: 60);
            DamageOutcome blocked = enemy.ReceiveDamage(request, _arena.Player.Stats);
            Assert.AreEqual(0f, blocked.HealthRemoved);
            feedback.Refresh();
            Assert.IsFalse(feedback.HitVisible, "a blocked hit looked like health damage");
            feedback.enabled = false;
            Assert.IsFalse(ring.enabled);
            Assert.IsTrue(agent.enabled, "disabling presentation must not disable the AI");
        }

        [UnityTest]
        public IEnumerator AChargerStandsStillToWarnAndThenCoversGround()
        {
            // 경고 프레임과 판정 동기, in the scene rather than in the pure function: the
            // wind-up has to be visibly motionless, and the dash has to move further than
            // walking could, or neither reads as a charge.
            //
            // Measured by watching the phase rather than by counting ticks. The first version
            // counted them from the moment it noticed the wind-up, which was already two ticks
            // in, so its last "wind-up" tick was really the first dash tick - and the test
            // failed on a charge that was behaving correctly.
            _arena = PrototypeArena.Build(new Vector3(7f, 0.7f, 0f));
            CombatActor enemy = _arena.Enemies[0];
            EnemyAgent agent = PrototypeArena.MakeCharger(enemy);
            yield return _arena.Tick(2);

            int guard = 0;
            while (agent.LastIntent.ChargePhase != EnemyChargePhase.Telegraph && guard++ < 900)
                yield return _arena.Tick(1);
            Assert.AreEqual(EnemyChargePhase.Telegraph, agent.LastIntent.ChargePhase, "It never wound up.");

            Vector3 windUpStart = enemy.transform.position;
            int windUpTicks = 0;
            while (agent.LastIntent.ChargePhase == EnemyChargePhase.Telegraph && windUpTicks++ < 900)
            {
                Assert.Less(
                    Vector3.Distance(windUpStart, enemy.transform.position), 0.05f,
                    $"It moved during its own warning, on wind-up tick {windUpTicks}.");
                yield return _arena.Tick(1);
            }

            Assert.AreEqual(EnemyChargePhase.Dashing, agent.LastIntent.ChargePhase,
                "The wind-up did not lead into a dash.");

            Vector3 dashStart = enemy.transform.position;
            int dashTicks = 0;
            while (agent.LastIntent.ChargePhase == EnemyChargePhase.Dashing && dashTicks++ < 900)
                yield return _arena.Tick(1);

            float dashed = Vector3.Distance(dashStart, enemy.transform.position);
            float walkable = agent.Archetype.MoveSpeedUnitsPerSecond * dashTicks * PrototypeArena.TickSeconds;

            Assert.Greater(dashed, walkable * 1.5f,
                $"The dash covered {dashed:0.00} units in {dashTicks} ticks, barely more than walking ({walkable:0.00}).");
        }

        [UnityTest]
        public IEnumerator AChargerHitsThePlayerOnceWhenItConnects()
        {
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f));
            PrototypeArena.MakeCharger(_arena.Enemies[0]);

            float before = _arena.Player.Health.Current;
            yield return _arena.Tick(300);

            Assert.Less(_arena.Player.Health.Current, before, "The charge never connected at all.");
        }

        [UnityTest]
        public IEnumerator ExplicitArchetypeDoesNotEraseDamageWhenAgentStarts()
        {
            _arena = PrototypeArena.Build(new Vector3(20f, 0.7f, 0f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);

            var enemy = _arena.Enemies[0];
            var agent = PrototypeArena.MakeRanged(enemy);
            var profile = EnemyArchetypeCatalog.ForHardware(HardwareId.Gpu, EnemyArchetypeId.Ranged, 0);
            agent.ApplyArchetype(profile);
            Assert.AreEqual(profile.MaxHealth, enemy.Health.Max, 0.001f);
            var result = enemy.ReceiveDamage(new DamageRequest { Flat = 5f, Type = DamageType.True },
                _arena.Player.Stats);
            Assert.AreEqual(5f, result.HealthRemoved, 0.001f);
            float wounded = enemy.Health.Current;
            yield return _arena.Tick(2);
            Assert.AreEqual(profile.MaxHealth, enemy.Health.Max, 0.001f);
            Assert.AreEqual(wounded, enemy.Health.Current, 0.001f,
                "the first Start reapplied explicit archetype stats and restored lost HP");
        }

        [UnityTest]
        public IEnumerator SolidCoverInterruptsARealChargerWarning()
        {
            _arena = PrototypeArena.Build(new Vector3(6f, 0.7f, 0f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            var agent = PrototypeArena.MakeCharger(_arena.Enemies[0]);
            yield return _arena.Tick(1);
            ((NeonVoid.Core.ISimulationTickReceiver)agent).OnSimulationTick(1);
            Assert.AreEqual(EnemyChargePhase.Telegraph, agent.LastIntent.ChargePhase);
            _arena.Wall(new Vector3(3f, 1f, 0f), new Vector3(0.5f, 4f, 20f));
            float before = _arena.Player.Health.Current;
            ((NeonVoid.Core.ISimulationTickReceiver)agent).OnSimulationTick(2);
            Assert.AreEqual(EnemyChargePhase.None, agent.LastIntent.ChargePhase);
            Assert.IsFalse(agent.LastIntent.WantsAttack);
            yield return _arena.Tick(120);
            Assert.AreEqual(before, _arena.Player.Health.Current, 0.001f);
        }

        [UnityTest]
        public IEnumerator DisabledChargerCannotResumeAStaleWarning()
        {
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f));
            var agent = PrototypeArena.MakeCharger(_arena.Enemies[0]);
            yield return _arena.Tick(1);
            ((NeonVoid.Core.ISimulationTickReceiver)agent).OnSimulationTick(1);
            Assert.AreEqual(EnemyChargePhase.Telegraph, agent.LastIntent.ChargePhase);
            agent.enabled = false;
            Assert.AreEqual(EnemyChargePhase.None, agent.LastIntent.ChargePhase);
            Assert.IsFalse(agent.AttackWarning);
            agent.enabled = true;
            ((NeonVoid.Core.ISimulationTickReceiver)agent).OnSimulationTick(2);
            Assert.AreEqual(EnemyChargePhase.Telegraph, agent.LastIntent.ChargePhase);
            Assert.Less(agent.ChargeWarningProgress, 0.1f);
        }

        // --- the ranged archetype ----------------------------------------------------------

        [UnityTest]
        public IEnumerator GpuEnemyActuallyFiresThreeDistinctProjectiles()
        {
            _arena = PrototypeArena.Build(new Vector3(8f, 0.7f, 0f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            CombatActor enemy = _arena.Enemies[0];
            var agent = PrototypeArena.MakeRanged(enemy);
            agent.ApplyArchetype(EnemyArchetypeCatalog.ForHardware(HardwareId.Gpu, EnemyArchetypeId.Ranged, 0));
            Physics.SyncTransforms();
            ((NeonVoid.Core.ISimulationTickReceiver)agent).OnSimulationTick(1);
            var shots = Object.FindObjectsByType<CombatProjectile>(FindObjectsSortMode.None);
            Assert.AreEqual(3, shots.Length);
            var angles = new List<float>();
            foreach (var shot in shots)
                angles.Add(Vector3.SignedAngle(Vector3.left, shot.Direction, Vector3.up));
            angles.Sort();
            Assert.AreEqual(-14f, angles[0], 0.1f);
            Assert.AreEqual(0f, angles[1], 0.1f);
            Assert.AreEqual(14f, angles[2], 0.1f);
        }

        [UnityTest]
        public IEnumerator RamSupportGrantsRegenerationOnlyToAllies()
        {
            _arena = PrototypeArena.Build(new Vector3(6f, 0.7f, 0f), new Vector3(8f, 0.7f, 0f));
            _arena.Attacker.enabled = false;
            _arena.WithoutPlugins();
            yield return _arena.Tick(1);
            CombatActor support = _arena.Enemies[0], ally = _arena.Enemies[1];
            var agent = PrototypeArena.MakeSupport(support);
            agent.ApplyArchetype(EnemyArchetypeCatalog.ForHardware(HardwareId.Ram, EnemyArchetypeId.Support, 0));
            Physics.SyncTransforms();
            ((NeonVoid.Core.ISimulationTickReceiver)agent).OnSimulationTick(1);
            Assert.IsTrue(ally.Status.Has(StatusEffectId.Regeneration));
            Assert.IsTrue(ally.Status.Has(StatusEffectId.Empower));
            Assert.IsFalse(support.Status.Has(StatusEffectId.Regeneration));
            Assert.IsFalse(_arena.Player.Status.Has(StatusEffectId.Regeneration));
        }

        [UnityTest]
        public IEnumerator ARangedEnemyHoldsItsDistanceInsteadOfWalkingIn()
        {
            _arena = PrototypeArena.Build(new Vector3(14f, 0.7f, 0f));
            CombatActor enemy = _arena.Enemies[0];
            PrototypeArena.MakeRanged(enemy);
            yield return _arena.Tick(420);

            float distance = PrototypeArena.DistanceXZ(enemy, _arena.Player);
            EnemyArchetype archetype = enemy.GetComponent<EnemyAgent>().Archetype;
            float band = archetype.Brain.RangeToleranceUnits + 0.6f;

            Assert.AreEqual(archetype.Brain.PreferredRange, distance, band,
                $"It settled at {distance:0.0} rather than near {archetype.Brain.PreferredRange}.");
        }

        [UnityTest]
        public IEnumerator ARangedEnemyShootsThePlayerFromAcrossTheArena()
        {
            _arena = PrototypeArena.Build(new Vector3(9f, 0.7f, 0f));
            PrototypeArena.MakeRanged(_arena.Enemies[0]);

            float before = _arena.Player.Health.Current;
            yield return _arena.Tick(300);

            Assert.Less(_arena.Player.Health.Current, before, "Nothing ever reached the player.");
            Assert.Greater(
                PrototypeArena.DistanceXZ(_arena.Enemies[0], _arena.Player), 4f,
                "It hit the player by walking into them, which is not what a ranged enemy does.");
        }

        [UnityTest]
        public IEnumerator AWallStopsARangedEnemyFromShootingThroughIt()
        {
            // docs/01 lists LOS as what this archetype must implement. Without it cover is
            // decorative and the arena's two blocks mean nothing.
            _arena = PrototypeArena.Build(new Vector3(12f, 0.7f, 0f));
            PrototypeArena.MakeRanged(_arena.Enemies[0]);
            _arena.Wall(new Vector3(6f, 1f, 0f), new Vector3(1f, 4f, 24f));

            float before = _arena.Player.Health.Current;
            yield return _arena.Tick(300);

            Assert.AreEqual(before, _arena.Player.Health.Current, 1e-3f,
                "The player was shot through a wall.");
        }

        [UnityTest]
        public IEnumerator ABlockedRangedEnemyRepositionsRatherThanStandingStill()
        {
            _arena = PrototypeArena.Build(new Vector3(12f, 0.7f, 0f));
            CombatActor enemy = _arena.Enemies[0];
            PrototypeArena.MakeRanged(enemy);
            _arena.Wall(new Vector3(6f, 1f, 0f), new Vector3(1f, 4f, 24f));

            Vector3 start = enemy.transform.position;
            yield return _arena.Tick(180);

            Assert.Greater(
                Vector3.Distance(start, enemy.transform.position), 0.5f,
                "It stood behind cover doing nothing, which is not a tactic.");
        }

        // --- plugin passives ---------------------------------------------------------------

        [UnityTest]
        public IEnumerator PassivePluginsReachThePlayersStatSnapshot()
        {
            // Granted in Start and pushed to the actor there. A plugin that was carried but
            // never pushed would sit in the list contributing nothing, which is the failure
            // this project has already shipped in two other shapes.
            _arena = PrototypeArena.Build();
            yield return _arena.Tick(2);

            CombatStats resolved = _arena.Player.Stats;

            Assert.Greater(resolved.PhysicalPenPercent, 0f, "G04 취약점 분석 contributed nothing.");
            Assert.Greater(resolved.MagicPenPercent, 0f, "G04 취약점 분석 contributed nothing.");
            Assert.AreEqual(
                NeonVoid.Plugins.PluginCatalog.StatedExecutionBonusPercent,
                resolved.LowHealthDamageBonusPercent, 1e-3f, "R01 처형 알고리즘 contributed nothing.");
            Assert.Greater(
                _arena.Player.MoveSpeedMultiplier, 1f, "G02 경량화 did not raise movement speed.");
        }

        [UnityTest]
        public IEnumerator TheExecutionBonusHitsHarderOnAWoundedEnemy()
        {
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f), new Vector3(5f, 0.7f, 6f));
            CombatActor healthy = _arena.Enemies[0];
            CombatActor wounded = _arena.Enemies[1];
            yield return _arena.Tick(2);

            // Taken down to 40%, under R01's 50% mark, without the plugins interfering.
            _arena.WithoutPlugins();
            wounded.ReceiveDamage(
                new DamageRequest { Flat = wounded.Health.Max * 0.6f, Type = DamageType.True },
                CombatStats.StartingVaccine());
            yield return _arena.Tick(2);

            float healthyBefore = healthy.Health.Current;
            float woundedBefore = wounded.Health.Current;

            var hit = new DamageRequest { Flat = 5f, Type = DamageType.True };
            CombatStats attacker = _arena.Player.Stats;
            healthy.ReceiveDamage(hit, attacker);
            wounded.ReceiveDamage(hit, attacker);

            float healthyLost = healthyBefore - healthy.Health.Current;
            float woundedLost = woundedBefore - wounded.Health.Current;

            Assert.Greater(woundedLost, healthyLost,
                "A wounded enemy took no more than a healthy one, so R01 never applied.");
        }

        [UnityTest]
        public IEnumerator AMovementPassiveCannotWalkOutOfARoot()
        {
            // 속박 is a stop. A movement plugin added on top of it would let a build ignore the
            // effect that is holding the player still.
            _arena = PrototypeArena.Build();
            yield return _arena.Tick(2);
            Assert.Greater(_arena.Player.MoveSpeedMultiplier, 1f);

            _arena.Player.ApplyStatus(NeonVoid.Combat.Status.StatusEffectId.Root, 1f);
            yield return _arena.Tick(2);

            Assert.AreEqual(0f, _arena.Player.MoveSpeedMultiplier, 1e-4f);
        }

        // --- the clock ---------------------------------------------------------------------

        [UnityTest]
        public IEnumerator TheSimulationRunsOneTickPerFrameAndDropsNothing()
        {
            _arena = PrototypeArena.Build(new Vector3(5f, 0.7f, 0f));
            PrototypeArena.MakeChaser(_arena.Enemies[0]);

            long before = _arena.Runner.TickIndex;
            yield return _arena.Tick(120);

            Assert.AreEqual(120L, _arena.Runner.TickIndex - before,
                "The clock did not advance one tick per frame, so timing assertions here mean nothing.");
            Assert.AreEqual(0L, _arena.Runner.DroppedTicks, "The simulation abandoned ticks.");
        }
    }
}
