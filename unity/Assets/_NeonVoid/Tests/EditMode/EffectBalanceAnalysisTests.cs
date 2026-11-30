using NeonVoid.Combat;
using NeonVoid.Combat.Skills;
using NeonVoid.Missions;
using NeonVoid.Plugins;
using NeonVoid.Progression;
using NUnit.Framework;

namespace NeonVoid.Tests
{
    public sealed class EffectBalanceAnalysisTests
    {
        [Test]
        public void FixedPairResidualSeparatesAdditivePredictionAndRejectsConversion()
        {
            var baseline = new FixedMainProfile(10, 30, false, false, false, false);
            var first = new FixedMainProfile(15, 30, false, false, false, false);
            var second = new FixedMainProfile(20, 15, false, false, false, false);
            var pair = new FixedMainProfile(30, 15, false, false, false, false);
            Assert.AreEqual(5, EffectBalanceAnalysis.PairInteraction(baseline, first, second, pair));
            var converted = new FixedMainProfile(-1, 15, true, false, false, false);
            Assert.Throws<System.ArgumentException>(() =>
                EffectBalanceAnalysis.PairInteraction(baseline, first, second, converted));
        }

        [Test]
        public void AuthoredPassivePairUsesActualCadenceAndLateBossDefence()
        {
            var basis = CombatStats.StartingVaccine();
            var early = AreaWorldBuilder.GeneratedBossStats(HardwareId.Hdd, 0);
            var late = AreaWorldBuilder.GeneratedBossStats(HardwareId.Hdd, 4);
            var a = PluginCatalog.WeaknessAnalysis();
            var b = PluginCatalog.ThrottleAmplifier();
            var baseProfile = EffectBalanceAnalysis.FixedMain(basis, late, System.Array.Empty<PluginDefinition>());
            var first = EffectBalanceAnalysis.FixedMain(basis, late, new[] { a });
            var second = EffectBalanceAnalysis.FixedMain(basis, late, new[] { b });
            var pair = EffectBalanceAnalysis.FixedMain(basis, late, new[] { a, b });
            var upgraded = EffectBalanceAnalysis.FixedMain(basis, late, new[] {
                PluginLevels.At(a, PluginLevels.MaxLevelFor(a.ProposalId)),
                PluginLevels.At(b, PluginLevels.MaxLevelFor(b.ProposalId)) });
            Assert.IsTrue(pair.Comparable);
            Assert.GreaterOrEqual(pair.Dps, first.Dps);
            Assert.GreaterOrEqual(pair.Dps, second.Dps);
            Assert.GreaterOrEqual(upgraded.Dps, pair.Dps);
            Assert.LessOrEqual(upgraded.IntervalTicks, pair.IntervalTicks);
            Assert.AreEqual(pair.Dps-first.Dps-second.Dps+baseProfile.Dps,
                EffectBalanceAnalysis.PairInteraction(baseProfile, first, second, pair), 0.000001);
            var earlyPair = EffectBalanceAnalysis.FixedMain(basis, early, new[] { a, b });
            Assert.AreEqual(earlyPair.Dps, pair.Dps, 0.000001,
                "progression increases boss HP, not its armour");
            Assert.Greater(BalanceAnalysis.SecondsToKill(late.MaxHealth, pair.Dps),
                BalanceAnalysis.SecondsToKill(early.MaxHealth, earlyPair.Dps));
        }

        [Test]
        public void CatalogueConversionAndProcAreExplicitlyExcluded()
        {
            var basis = CombatStats.StartingVaccine();
            foreach (var card in PluginCatalog.All())
            {
                var profile = EffectBalanceAnalysis.FixedMain(basis, basis, new[] { card });
                Assert.AreEqual(!card.Firing.ConvertsMainShot, profile.Comparable);
                Assert.AreEqual(card.Firing.AddsExtraShots, profile.ExtraShots);
                if (card.Firing.ConvertsMainShot) Assert.AreEqual(-1, profile.Dps);
                if (card.Trigger != PluginTriggerKind.None || card.Firing.FiresBursts)
                    Assert.IsTrue(profile.Triggered);
            }
        }

        [Test]
        public void FieldCountsImmediateAndPeriodicHitsButHealDoesNotBecomeDamage()
        {
            var stats=CombatStats.StartingVaccine();
            var skill=new SkillDefinition{SkillId=1,BaseCooldownTicks=120,ManaCost=20,
                Damage=new DamageRequest{Flat=10,Type=DamageType.True}};
            var field=new SkillShape{Kind=SkillEffectKind.PersistentField,Field=FieldSchedule.Of(121,60)};
            Assert.AreEqual(3,EffectBalanceAnalysis.DamageEvents(field));
            Assert.AreEqual(30,EffectBalanceAnalysis.DamagePerCast(skill,field,stats,stats));
            field.Kind=SkillEffectKind.SelfHeal;
            Assert.AreEqual(0,EffectBalanceAnalysis.DamagePerCast(skill,field,stats,stats));
            Assert.AreEqual(10,EffectBalanceAnalysis.UtilityPerCast(skill,field,stats));
            Assert.AreEqual(0.5,EffectBalanceAnalysis.CastRate(skill,stats),0.0001);
        }
        [Test]
        public void SharedManaDemandIsNotIndependentlyAllocatedToEachSkill()
        {
            Assert.AreEqual(0.25,EffectBalanceAnalysis.SharedManaFactor(20,5),0.0001);
            Assert.AreEqual(1,EffectBalanceAnalysis.SharedManaFactor(0,0));
            Assert.AreEqual(1,EffectBalanceAnalysis.SharedManaFactor(2,5));
            Assert.AreEqual(0,EffectBalanceAnalysis.SharedManaFactor(10,0));
        }
        [Test]
        public void SustainUsesHealthRemovedAndAreaPeriodicEfficiencyOnlyOnce()
        {
            var stats=CombatStats.StartingVaccine();
            stats.OmnivampPercent=10;
            var hit=new DamageRequest{Flat=100,Type=DamageType.True,IsArea=true,IsPeriodic=true};
            Assert.AreEqual(0.66,EffectBalanceAnalysis.ExpectedHealingPerHit(hit,stats,stats,50,20,false),0.0001);
            hit.IsArea=false;hit.IsPeriodic=false;
            Assert.AreEqual(2,EffectBalanceAnalysis.ExpectedHealingPerHit(hit,stats,stats,50,20,false),0.0001);
            Assert.AreEqual(0,EffectBalanceAnalysis.ExpectedHealingPerHit(hit,stats,stats,100,20,false));
        }
    }
}
