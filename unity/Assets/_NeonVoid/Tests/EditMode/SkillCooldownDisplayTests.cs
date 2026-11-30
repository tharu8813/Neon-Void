using NeonVoid.Combat;
using NeonVoid.Combat.Skills;
using NUnit.Framework;

namespace NeonVoid.Tests
{
    public sealed class SkillCooldownDisplayTests
    {
        [Test]
        public void CapturesActualCooldownAndResetsWithoutChangingCastRules()
        {
            var skills=new SkillLoadout();
            skills.Equip(0,new SkillDefinition {SkillId=1,BaseCooldownTicks=120});
            var mana=ManaPool.Starting();
            var stats=CombatStats.StartingVaccine();
            var cast=skills.TryCast(0,ref mana,stats,SkillGate.Open);
            Assert.IsTrue(cast.Succeeded);
            Assert.AreEqual(cast.CooldownTicks,skills.CooldownTotal(0));
            skills.Tick();
            Assert.AreEqual(cast.CooldownTicks-1,skills.CooldownRemaining(0));
            Assert.AreEqual(cast.CooldownTicks,skills.CooldownTotal(0));
            skills.ResetCooldowns();
            Assert.AreEqual(0,skills.CooldownTotal(0));
            Assert.AreEqual(0,skills.CooldownRemaining(0));
        }
    }
}
