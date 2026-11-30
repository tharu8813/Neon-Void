using NeonVoid.Combat;
using NeonVoid.Combat.Skills;
using NeonVoid.Progression;
using NUnit.Framework;

namespace NeonVoid.Tests
{
    public sealed class EffectBalanceAnalysisTests
    {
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
