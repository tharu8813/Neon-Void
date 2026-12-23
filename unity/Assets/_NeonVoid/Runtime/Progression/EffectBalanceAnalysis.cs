using System;
using System.Collections.Generic;
using NeonVoid.Combat;
using NeonVoid.Combat.Stats;
using NeonVoid.Plugins;
using NeonVoid.Combat.Skills;
using NeonVoid.Core;

namespace NeonVoid.Progression
{
    /// <summary>Ordinary primary projectile only. Excluded systems are marked, never
    /// silently estimated as full damage or folded into the interaction residual.</summary>
    public readonly struct FixedMainProfile
    {
        public readonly double Dps;
        public readonly int IntervalTicks;
        public readonly bool Converted, RandomOrConditional, Triggered, ExtraShots;

        public FixedMainProfile(double dps, int interval, bool converted,
            bool randomOrConditional, bool triggered, bool extraShots)
        {
            Dps = dps;
            IntervalTicks = interval;
            Converted = converted;
            RandomOrConditional = randomOrConditional;
            Triggered = triggered;
            ExtraShots = extraShots;
        }

        public bool Comparable => !Converted;
    }

    /// <summary>Analytical effect magnitude and mana demand; no cast scheduling or combat mutation.</summary>
    public static class EffectBalanceAnalysis
    {
        /// <summary>Uses authored fixed modifiers and actual stat resolution/cadence.
        /// Does not roll random stats, simulate growing/conditional buffs, additional
        /// projectiles, conversions, bursts or proc chains. A converted primary has
        /// no comparable ordinary DPS at all.</summary>
        public static FixedMainProfile FixedMain(in CombatStats basis, in CombatStats target,
            IReadOnlyList<PluginDefinition> cards, float baseRate = 2f)
        {
            if (cards == null) throw new ArgumentNullException(nameof(cards));
            var modifiers = new List<StatModifier>();
            float rate = 0;
            bool converted = false, dynamic = false, triggered = false, extra = false;
            foreach (var card in cards)
            {
                bool gated = card.Effect == PluginEffectKind.ConditionalPassive ||
                    card.Effect == PluginEffectKind.ChargedPassive;
                dynamic |= gated || card.Passive.RandomStatCount > 0 ||
                    card.Effect == PluginEffectKind.GrowingPassive;
                if (!gated)
                {
                    if (card.Passive.StatModifiers != null)
                        modifiers.AddRange(card.Passive.StatModifiers);
                    rate += card.Passive.AttackSpeedFraction;
                }
                converted |= card.Firing.ConvertsMainShot;
                extra |= card.Firing.AddsExtraShots;
                triggered |= card.Trigger != PluginTriggerKind.None || card.Firing.FiresBursts;
            }

            var caps = StatCaps.Draft();
            var stats = CombatStatResolution.Resolve(basis, modifiers, caps);
            var request = new DamageRequest { AdRatio = 1f, Type = DamageType.Physical, CanCrit = true };
            int interval = AttackRateMath.IntervalTicksFor(baseRate + stats.AttacksPerSecondBonus,
                1f + rate, caps.MaxAttacksPerSecond);
            double dps = converted ? -1 : BalanceAnalysis.Dps(request, stats, target,
                baseRate, rate, caps.MaxAttacksPerSecond, 1);
            return new FixedMainProfile(dps, interval, converted, dynamic, triggered, extra);
        }

        /// <summary>Pair DPS minus the additive prediction from both single-card gains.
        /// A positive residual signals interaction in this limited model, not an exploit.</summary>
        public static double PairInteraction(in FixedMainProfile baseline, in FixedMainProfile first,
            in FixedMainProfile second, in FixedMainProfile pair)
        {
            if (!baseline.Comparable || !first.Comparable || !second.Comparable || !pair.Comparable)
                throw new ArgumentException("Converted attacks are not ordinary primary projectiles.");
            return pair.Dps - first.Dps - second.Dps + baseline.Dps;
        }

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
