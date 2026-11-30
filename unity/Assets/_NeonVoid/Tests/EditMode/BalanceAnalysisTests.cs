using System.Linq;
using NeonVoid.Combat;
using NeonVoid.Plugins;
using NeonVoid.Progression;
using NUnit.Framework;

namespace NeonVoid.Tests
{
    public sealed class BalanceAnalysisTests
    {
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
        public void AreaEstimateSeparatesUptimeDwellAndTravel()
        {
            Assert.AreEqual(605,BalanceAnalysis.AreaSeconds(300,5,0.6,100),0.00001);
            Assert.AreEqual(-1,BalanceAnalysis.AreaSeconds(-1,5,0.6,100));
            Assert.AreEqual(-1,BalanceAnalysis.SecondsToKill(100,0));
            Assert.AreEqual(10,BalanceAnalysis.SecondsToKill(100,10));
        }
    }
}
