using System;
using NeonVoid.Combat;
using NeonVoid.Combat.Skills;
using NeonVoid.Core;

namespace NeonVoid.Progression
{
    /// <summary>Analytical effect magnitude and mana demand; no cast scheduling or combat mutation.</summary>
    public static class EffectBalanceAnalysis
    {
        public static int DamageEvents(in SkillShape shape)
        {
            switch(shape.Kind)
            {
                case SkillEffectKind.ConeDamage:
                case SkillEffectKind.SingleTarget: return 1;
                case SkillEffectKind.PersistentField: return shape.Field.DamageEventCount();
                default:return 0;
            }
        }

        // Single target, present for every event. Heal/shield amounts are separate, not damage.
        public static double DamagePerCast(in SkillDefinition skill,in SkillShape shape,
            in CombatStats attacker,in CombatStats defender)
            => DamageEvents(shape)*BalanceAnalysis.ExpectedHit(skill.Damage,attacker,defender);

        public static double UtilityPerCast(in SkillDefinition skill,in SkillShape shape,in CombatStats attacker)
            => shape.Kind==SkillEffectKind.SelfHeal || shape.Kind==SkillEffectKind.SelfShield
                ? DamageMath.RawDamage(skill.Damage,attacker,false):0;

        public static double CastRate(in SkillDefinition skill,in CombatStats attacker)
            => CooldownMath.CastsPerSecond(skill.BaseCooldownTicks,attacker.SkillHaste,
                DesignConstants.SimulationTicksPerSecond);

        // Proportional average allocation across equipped skills, not a claim that casts occur on schedule.
        public static double SharedManaFactor(double totalDemand,double regen)
        {
            if(double.IsNaN(totalDemand)||double.IsInfinity(totalDemand)||totalDemand<0 ||
                double.IsNaN(regen)||double.IsInfinity(regen)||regen<0)
                throw new ArgumentOutOfRangeException(nameof(totalDemand));
            return totalDemand==0?1:Math.Min(1,regen/totalDemand);
        }

        public static double ExpectedHealingPerHit(in DamageRequest request,in CombatStats attacker,
            in CombatStats defender,float shieldAbsorbed,float targetHealth,bool isOnHit)
        {
            var policy=LifestealPolicy.Draft();
            double p=request.CanCrit?Math.Max(0,Math.Min(1,attacker.CritChancePercent/100.0)):0;
            var normal=DamageMath.Resolve(request,attacker,defender,false);
            var critical=DamageMath.Resolve(request,attacker,defender,true);
            return (1-p)*LifestealMath.Compute(request,normal,attacker,policy,shieldAbsorbed,targetHealth,isOnHit).Total
                +p*LifestealMath.Compute(request,critical,attacker,policy,shieldAbsorbed,targetHealth,isOnHit).Total;
        }
    }
}
