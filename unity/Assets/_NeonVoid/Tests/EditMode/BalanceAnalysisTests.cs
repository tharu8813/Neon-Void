using System.Linq;
using NeonVoid.Combat;
using NeonVoid.Combat.AI;
using NeonVoid.Missions;
using NeonVoid.Missions.Generation;
using NeonVoid.Plugins;
using NeonVoid.Progression;
using NUnit.Framework;

namespace NeonVoid.Tests
{
    public sealed class BalanceAnalysisTests
    {
        [TestCase(HardwareId.Cpu, 0.85f, 10f, 5f)]
        [TestCase(HardwareId.Gpu, 0.80f, 6f, 15f)]
        [TestCase(HardwareId.Ram, 0.95f, 8f, 20f)]
        [TestCase(HardwareId.Ssd, 0.75f, 5f, 3f)]
        [TestCase(HardwareId.Hdd, 1.15f, 30f, 8f)]
        public void GeneratedBossDefenceFollowsHardwareAndPurificationStage(
            HardwareId hardware, float healthFactor, float armor, float resistance)
        {
            var baseline = AreaWorldBuilder.PrototypeBossStats();
            float previous = 0f;
            for (int stage = 0; stage < HardwareIds.All.Length; stage++)
            {
                var stats = AreaWorldBuilder.GeneratedBossStats(hardware, stage);
                Assert.AreEqual(baseline.MaxHealth * healthFactor * (0.85f + stage * 0.075f),
                    stats.MaxHealth, 0.001f);
                Assert.Greater(stats.MaxHealth, previous);
                Assert.AreEqual(armor, stats.PhysicalArmor);
                Assert.AreEqual(resistance, stats.MagicResistance);
                Assert.AreEqual(baseline.AttackDamage, stats.AttackDamage);
                Assert.AreEqual(baseline.AbilityPower, stats.AbilityPower);
                previous = stats.MaxHealth;
            }
        }

        [Test]
        public void GeneratedBossProfilesPreserveCustomBaselineAndRejectInvalidStage()
        {
            var baseline = AreaWorldBuilder.PrototypeBossStats();
            baseline.MaxHealth = 2000f;
            baseline.PhysicalArmor = 50f;
            baseline.MagicResistance = 12f;
            baseline.AttackDamage = 17f;
            var boss = AreaWorldBuilder.GeneratedBossStats(HardwareId.Hdd, 2, baseline);
            Assert.AreEqual(2300f, boss.MaxHealth, 0.001f);
            Assert.AreEqual(70f, boss.PhysicalArmor);
            Assert.AreEqual(20f, boss.MagicResistance);
            Assert.AreEqual(17f, boss.AttackDamage);
            Assert.AreEqual(2000f, baseline.MaxHealth);
            Assert.Throws<System.ArgumentOutOfRangeException>(() =>
                AreaWorldBuilder.GeneratedBossStats(HardwareId.Cpu, -1));
            Assert.Throws<System.ArgumentOutOfRangeException>(() =>
                AreaWorldBuilder.GeneratedBossStats(HardwareId.Cpu, HardwareIds.All.Length));
        }

        [Test]
        public void DpsUsesMitigationCritExpectationAndTickRoundedRate()
        {
            var attacker=CombatStats.StartingVaccine();
            attacker.AttackDamage=20;
            attacker.CritChancePercent=25;
            attacker.CritDamageMultiplier=2;
            var defender=CombatStats.StartingVaccine();
            defender.PhysicalArmor=100;
            var shot=new DamageRequest{AdRatio=1,Type=DamageType.Physical,CanCrit=true};
            Assert.AreEqual(12.5,BalanceAnalysis.ExpectedHit(shot,attacker,defender),0.00001);
            Assert.AreEqual(12.5*60/23.0*0.5,BalanceAnalysis.Dps(shot,attacker,defender,2.6f,0,10,0.5),0.0001);
            shot.CanCrit=false;
            Assert.AreEqual(10,BalanceAnalysis.ExpectedHit(shot,attacker,defender),0.00001);
        }

        [Test]
        public void RarityFractionsRespectApprovedPityAndFractionalLuck()
        {
            var baseline=BalanceAnalysis.RarityWeights(new RewardConditions(RewardDifficulty.Normal,0,0),0);
            var luck=BalanceAnalysis.RarityWeights(new RewardConditions(RewardDifficulty.Normal,0,0.5f),0);
            var pity=BalanceAnalysis.RarityWeights(new RewardConditions(RewardDifficulty.Normal,0,0.5f),10);
            Assert.AreEqual(1,baseline.Sum(),0.000001);
            Assert.AreEqual(0.02,baseline[2],0.000001);
            Assert.Greater(luck[2],baseline[2]);
            Assert.Greater(pity[2],luck[2]);
            Assert.AreEqual(0,pity[3]);
        }

        [Test]
        public void GeneratedEnemyTuningMatchesOnboardingAndLateStageRules()
        {
            foreach (var hardware in HardwareIds.All)
            foreach (EnemyArchetypeId role in System.Enum.GetValues(typeof(EnemyArchetypeId)))
            {
                var baseline = EnemyArchetypeCatalog.Of(role);
                var first = AreaWorldBuilder.GeneratedEnemyArchetype(hardware, role, 0, false);
                var late = AreaWorldBuilder.GeneratedEnemyArchetype(hardware, role, 4, false);
                var elite = AreaWorldBuilder.GeneratedEnemyArchetype(hardware, role, 0, true);
                Assert.AreEqual(baseline.MaxHealth * 0.6f, first.MaxHealth, 0.001f);
                Assert.AreEqual(baseline.AttackDamage * 0.7f, first.AttackDamage, 0.001f);
                Assert.AreEqual(baseline.MaxHealth, late.MaxHealth, 0.001f);
                Assert.AreEqual(baseline.AttackDamage, late.AttackDamage, 0.001f);
                Assert.AreEqual(first.MaxHealth * 1.45f, elite.MaxHealth, 0.001f);
                Assert.AreEqual(first.AttackDamage * AreaWorldBuilder.DefaultEliteDamageMultiplier, elite.AttackDamage, 0.001f);
                Assert.IsTrue(first.Brain.RequiresLineOfSight);
                first.Validate(); late.Validate(); elite.Validate();
                var middle = AreaWorldBuilder.GeneratedEnemyArchetype(hardware, role, 2, true, 1, 3f, 2f);
                var clear = AreaWorldBuilder.GeneratedEnemyArchetype(hardware, role, 2, true, 0, 3f, 2f);
                Assert.AreEqual(clear.MaxHealth * AreaMutation.HealthMultiplier(1), middle.MaxHealth, 0.001f);
                Assert.AreEqual(clear.AttackDamage * AreaMutation.DamageMultiplier(1), middle.AttackDamage, 0.001f);
            }
            Assert.AreEqual(3, AreaWorldBuilder.GeneratedEnemyArchetype(HardwareId.Gpu, EnemyArchetypeId.Ranged, 0, false).EffectiveProjectileCount);
            Assert.AreEqual(5, AreaWorldBuilder.GeneratedEnemyArchetype(HardwareId.Gpu, EnemyArchetypeId.Ranged, 2, false).EffectiveProjectileCount);
        }

        [TestCase(HardwareDifficulty.Easy, 0.85f, 0.85f, 0.90f)]
        [TestCase(HardwareDifficulty.Normal, 1f, 1f, 1f)]
        [TestCase(HardwareDifficulty.Hard, 1.12f, 1.10f, 1.10f)]
        public void DifficultyProfilesComposeWithStageEliteAndMutationWithoutChangingPatterns(
            HardwareDifficulty difficulty, float health, float damage, float bossHealth)
        {
            foreach (HardwareId hardware in HardwareIds.All)
            for (int stage = 0; stage < HardwareIds.All.Length; stage++)
            {
                foreach (EnemyArchetypeId role in System.Enum.GetValues(typeof(EnemyArchetypeId)))
                foreach (bool elite in new[] { false, true })
                foreach (int mutation in new[] { 0, AreaConditions.MaxMutationLevel })
                {
                    var normal = AreaWorldBuilder.GeneratedEnemyArchetype(hardware, role, stage, elite, mutation);
                    var actual = AreaWorldBuilder.GeneratedEnemyArchetype(hardware, role, stage, elite, mutation,
                        difficulty: difficulty);
                    Assert.AreEqual(normal.MaxHealth * health, actual.MaxHealth, 0.001f);
                    Assert.AreEqual(normal.AttackDamage * damage, actual.AttackDamage, 0.001f);
                    Assert.AreEqual(normal.Brain.AttackIntervalTicks, actual.Brain.AttackIntervalTicks);
                    Assert.AreEqual(normal.EffectiveProjectileCount, actual.EffectiveProjectileCount);
                    actual.Validate();
                }
                var baseline = AreaWorldBuilder.GeneratedBossStats(hardware, stage);
                var boss = AreaWorldBuilder.GeneratedBossStats(hardware, stage, difficulty);
                Assert.AreEqual(baseline.MaxHealth * bossHealth, boss.MaxHealth, 0.001f);
                Assert.AreEqual(baseline.PhysicalArmor, boss.PhysicalArmor);
                Assert.AreEqual(baseline.MagicResistance, boss.MagicResistance);
                Assert.AreEqual(baseline.AttackDamage, boss.AttackDamage);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RewardEconomyReplayAccountsForEveryLevelAndEvent(bool rarityPolicy)
        {
            var layouts = new System.Collections.Generic.List<AreaLayout>();
            foreach (HardwareId hardware in HardwareIds.All)
            {
                Assert.IsTrue(AreaGenerator.TryGenerate(new AreaSpec(hardware, 123u + (uint)hardware, 3),
                    out var layout, out string failure), failure);
                layouts.Add(layout);
            }
            var rows = BalanceAnalysis.ReplayRewardEconomy(layouts, 7, 123, rarityPolicy);
            var replay = BalanceAnalysis.ReplayRewardEconomy(layouts, 7, 123, rarityPolicy);
            long xp = 0;
            int challenges = 0, supplies = 0;
            for (int stage = 0; stage < rows.Length; stage++)
            {
                var row = rows[stage];
                xp += BalanceAnalysis.FullClearXp(layouts[stage], stage);
                if (layouts[stage].ChallengeCell.HasValue) challenges++;
                if (layouts[stage].SelectableSupply) supplies++;
                Assert.AreEqual(xp, row.MissionXp);
                Assert.AreEqual(ProgressionCurves.DraftMissionLevels.LevelFor(xp), row.Level);
                Assert.AreEqual(row.Level - 1 + stage + 1 + challenges, row.Screens);
                Assert.AreEqual(row.Screens, row.Picks + row.EmptyScreens);
                Assert.AreEqual(row.Picks, row.CommonPicks + row.RarePicks + row.LegendaryPicks + row.MythicPicks);
                Assert.AreEqual(challenges, row.ChallengeScreens);
                Assert.AreEqual(3 + (rarityPolicy ? supplies : 0), row.RerollsGranted);
                Assert.That(row.RerollsLeft, Is.InRange(0,row.RerollsGranted));
                if (!rarityPolicy) Assert.AreEqual(3, row.RerollsLeft);
                Assert.AreEqual(replay[stage].Owned, row.Owned);
                Assert.AreEqual(replay[stage].TotalPluginLevels, row.TotalPluginLevels);
                Assert.AreEqual(replay[stage].LegendaryPicks, row.LegendaryPicks);
                Assert.AreEqual(replay[stage].RerollsLeft, row.RerollsLeft);
            }
        }

        [Test]
        public void DraftTimingComparisonUsesPerHardwareBoundaries()
        {
            Assert.AreEqual("below", BalanceAnalysis.CompareDraftAreaTime(479));
            Assert.AreEqual("within", BalanceAnalysis.CompareDraftAreaTime(480));
            Assert.AreEqual("within", BalanceAnalysis.CompareDraftAreaTime(720));
            Assert.AreEqual("above", BalanceAnalysis.CompareDraftAreaTime(721));
            Assert.AreEqual("unavailable", BalanceAnalysis.CompareDraftAreaTime(-1));
            Assert.AreEqual("unavailable", BalanceAnalysis.CompareDraftAreaTime(double.NaN));
        }

        [Test]
        public void AreaDwellIncludesDefaultPurificationAndBossEntrance()
        {
            foreach(var hardware in HardwareIds.All)
            {
                var objectives=AreaObjectives.For(hardware,3);
                double ticks=HardwareAreaRuntime.DraftConsoleDwellTicks + BossPatternCycle.DraftEntranceTicks;
                foreach(var objective in objectives)
                    if(objective.Kind==AreaObjectiveKind.Hold) ticks+=AreaObjectives.HoldTicksFor(hardware);
                    else if(objective.Kind==AreaObjectiveKind.Sequence) ticks+=AreaObjectives.ChainNodeTicksFor(hardware);
                Assert.AreEqual(ticks/NeonVoid.Core.DesignConstants.SimulationTicksPerSecond,
                    BalanceAnalysis.AreaDwellSeconds(hardware,objectives),0.00001);
            }
        }

        [Test]
        public void InvalidAndOverflowedEstimatesStayUnavailable()
        {
            Assert.AreEqual(-1,BalanceAnalysis.SecondsToKill(double.NaN,1));
            Assert.AreEqual(-1,BalanceAnalysis.SecondsToKill(-1,1));
            Assert.AreEqual(-1,BalanceAnalysis.SecondsToKill(double.MaxValue,double.Epsilon));
            Assert.AreEqual(-1,BalanceAnalysis.SumCombatSeconds(4,-1));
            Assert.AreEqual(-1,BalanceAnalysis.SumCombatSeconds(double.NaN,4));
            Assert.AreEqual(-1,BalanceAnalysis.SumCombatSeconds(double.MaxValue,double.MaxValue));
            Assert.AreEqual(-1,BalanceAnalysis.AreaSeconds(double.NaN,5,1,10));
            Assert.AreEqual(-1,BalanceAnalysis.AreaSeconds(5,double.PositiveInfinity,1,10));
            Assert.AreEqual(-1,BalanceAnalysis.AreaSeconds(5,5,1,double.NaN));
            Assert.AreEqual(9,BalanceAnalysis.SumCombatSeconds(4,5));
        }

        [Test]
        public void AreaEstimateSeparatesUptimeDwellAndTravel()
        {
            Assert.AreEqual(605,BalanceAnalysis.AreaSeconds(300,5,0.6,100),0.00001);
            Assert.AreEqual(-1,BalanceAnalysis.AreaSeconds(-1,5,0.6,100));
            Assert.AreEqual(-1,BalanceAnalysis.SecondsToKill(100,0));
            Assert.AreEqual(10,BalanceAnalysis.SecondsToKill(100,10));
        }
    }
}
