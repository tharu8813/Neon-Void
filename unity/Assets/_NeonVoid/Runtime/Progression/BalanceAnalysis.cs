using System;
using NeonVoid.Combat;
using NeonVoid.Combat.Stats;
using NeonVoid.Core;
using NeonVoid.Plugins;

namespace NeonVoid.Progression
{
    /// <summary>Read-only analytical model, not combat simulation or a balance policy.</summary>
    public static class BalanceAnalysis
    {
        public static double ExpectedHit(in DamageRequest request,in CombatStats attacker,in CombatStats defender)
        {
            double p=request.CanCrit?Math.Max(0,Math.Min(1,attacker.CritChancePercent/100.0)):0;
            double normal=DamageMath.Resolve(request,attacker,defender,false).AppliedBeforeShield;
            double crit=DamageMath.Resolve(request,attacker,defender,true).AppliedBeforeShield;
            return normal*(1-p)+crit*p;
        }

        public static double Dps(in DamageRequest request,in CombatStats attacker,in CombatStats defender,
            float baseRate,float passiveRateFraction,float cap,double uptime)
        {
            if(double.IsNaN(uptime)||uptime<0||uptime>1) throw new ArgumentOutOfRangeException(nameof(uptime));
            int interval=AttackRateMath.IntervalTicksFor(baseRate+attacker.AttacksPerSecondBonus,
                1f+passiveRateFraction,cap);
            return ExpectedHit(request,attacker,defender)*DesignConstants.SimulationTicksPerSecond/interval*uptime;
        }

        // Negative means unattainable, rather than infinity in JSON.
        public static double SecondsToKill(double health,double dps)
        {
            if(health<=0) return 0;
            return dps>0 && !double.IsInfinity(dps)?health/dps:-1;
        }

        public static double[] RarityWeights(in RewardConditions conditions,int missed)
        {
            var table=RewardRollTable.Approved();
            var weights=new double[RewardRollTable.Grades];
            double total=0;
            for(int i=0;i<weights.Length;i++)
            {
                weights[i]=table.WeightOf((PluginRarity)i,conditions.Difficulty,conditions.PurifiedThisMission,
                    conditions.Luck,table.PityMultiplier(missed));
                total+=weights[i];
            }
            if(total>0) for(int i=0;i<weights.Length;i++) weights[i]/=total;
            return weights;
        }

        public static double AreaSeconds(double combatSeconds,double dwellSeconds,double uptime,double overheadSeconds)
        {
            if(combatSeconds<0 || dwellSeconds<0 || overheadSeconds<0 ||
                double.IsNaN(uptime) || uptime<=0 || uptime>1)
                return -1;
            return combatSeconds/uptime+dwellSeconds+overheadSeconds;
        }
    }
}
