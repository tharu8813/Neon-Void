#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NeonVoid.Combat;
using NeonVoid.Combat.Skills;
using NeonVoid.Combat.Stats;
using NeonVoid.Core;
using NeonVoid.Missions;
using NeonVoid.Plugins;
using NeonVoid.Progression;
using UnityEditor;

namespace NeonVoid.EditorTools
{
    public static class EffectBalanceExporter
    {
        private static readonly DamageRequest Basic=new DamageRequest {AdRatio=1f,Type=DamageType.Physical,CanCrit=true};
        private static string N(double n)=>n.ToString("0.######",CultureInfo.InvariantCulture);
        private static void Row(StringBuilder b,params object[] values)
        {
            for(int i=0;i<values.Length;i++)
            {
                if(i>0)b.Append(',');
                b.Append('"').Append((Convert.ToString(values[i],CultureInfo.InvariantCulture)??"").Replace("\"","\"\"")).Append('"');
            }
            b.AppendLine();
        }
        private static bool Gated(in PluginDefinition p)=>p.Effect==PluginEffectKind.ConditionalPassive ||
            p.Effect==PluginEffectKind.ChargedPassive;
        private static bool DirectDamage(in PluginDefinition p)=>p.Effect==PluginEffectKind.ChainToNearbyEnemy ||
            p.Effect==PluginEffectKind.ExplodeAroundTarget || p.Effect==PluginEffectKind.DamageTarget;

        private static CombatStats FixedStats(in CombatStats basis,PluginDefinition[] cards,out float rate,out int extra)
        {
            var mods=new List<StatModifier>();
            rate=0;extra=0;
            foreach(var p in cards)
            {
                if(!Gated(p))
                {
                    if(p.Passive.StatModifiers!=null)mods.AddRange(p.Passive.StatModifiers);
                    rate+=p.Passive.AttackSpeedFraction;
                }
                extra+=p.Firing.ExtraShotsPerVolley;
            }
            return CombatStatResolution.Resolve(basis,mods,StatCaps.Draft());
        }

        private static double FixedMainDps(in CombatStats stats,in CombatStats target,float rate)=>
            BalanceAnalysis.Dps(Basic,stats,target,2f,rate,StatCaps.Draft().MaxAttacksPerSecond,1);

        public static void Export(string output)
        {
            var basis=CombatStats.StartingVaccine();
            var boss=AreaWorldBuilder.PrototypeBossStats();
            var cards=PluginCatalog.All();
            var plugin=new StringBuilder("id,level,rarity,trigger,effect,random_stats,gated,move_fraction,rate_fraction,projectile_speed_fraction,projectile_size_fraction,extra_shots,extra_onhit_scale,burst_trigger_count,burst_shots,burst_onhit_scale,conversion,main_shots,main_onhit_scale,internal_cd_ticks,max_per_chain,damage_per_valid_target,shield_authored_amount,shield_ticks,timer_ticks,status,status_magnitude,status_duration_ticks,ordinary_main_dps_fixed_only\n");
            var pairs=new StringBuilder("first,second,fixed_ordinary_main_dps,delta_vs_base,extra_shots_per_volley,conversion_present,random_or_conditional_excluded,proc_not_modelled\n");
            foreach(var original in cards)
            for(int level=1;level<=PluginLevels.MaxLevelFor(original.ProposalId);level++)
            {
                var p=PluginLevels.At(original,level);
                var stats=FixedStats(basis,new[]{p},out float rate,out int extra);
                var f=p.Firing;
                Row(plugin,p.ProposalId,level,p.Rarity,p.Trigger,p.Effect,p.Passive.RandomStatCount,Gated(p),
                    N(p.Passive.MoveSpeedFraction),N(p.Passive.AttackSpeedFraction),N(p.Passive.ProjectileSpeedFraction),
                    N(p.Passive.ProjectileSizeFraction),extra,N(f.ExtraShotOnHitScale),f.HitEffectsPerBurst,f.BurstShots,
                    N(f.BurstOnHitScale),f.ShotConversion,f.MainShotCount,N(f.MainShotOnHitScale),
                    p.Rule.InternalCooldownTicks,p.Rule.MaxOccurrencesPerChain,
                    DirectDamage(p)?N(BalanceAnalysis.ExpectedHit(p.Damage,stats,boss)):"",
                    N(p.Shield.Amount),p.Shield.LifetimeTicks,p.TimerPeriodTicks,p.AppliedStatus,N(p.StatusMagnitude),
                    p.StatusDurationTicksOverride,f.ConvertsMainShot?"":N(FixedMainDps(stats,boss,rate)));
            }
            double baseline=FixedMainDps(basis,boss,0);
            for(int i=0;i<cards.Count;i++)
            for(int j=i+1;j<cards.Count;j++)
            {
                var a=cards[i];var b=cards[j];
                var stats=FixedStats(basis,new[]{a,b},out float rate,out int extra);
                bool converted=a.Firing.ConvertsMainShot||b.Firing.ConvertsMainShot;
                bool omitted=Gated(a)||Gated(b)||a.Passive.RandomStatCount>0||b.Passive.RandomStatCount>0||
                    a.Effect==PluginEffectKind.GrowingPassive||b.Effect==PluginEffectKind.GrowingPassive;
                double dps=FixedMainDps(stats,boss,rate);
                Row(pairs,a.ProposalId,b.ProposalId,converted?"":N(dps),converted?"":N(dps-baseline),
                    extra,converted,omitted,a.Trigger!=PluginTriggerKind.None||b.Trigger!=PluginTriggerKind.None||
                    a.Firing.FiresBursts||b.Firing.FiresBursts);
            }
            // Compare pair interaction at equal card levels and the same target. A
            // primary-projectile residual is not the total effect of a synergy build.
            var synergy=new StringBuilder("hardware,purified_before,first,first_level,second,second_level,base_dps,first_dps,second_dps,pair_dps,additive_prediction_dps,interaction_dps,pair_vs_base,pair_interval_ticks,boss_ttk_seconds,conversion_excluded,random_or_conditional_excluded,triggered_or_burst_excluded,extra_shots_excluded\n");
            foreach(var hardware in HardwareIds.All)
            foreach(int stage in new[]{0,HardwareIds.All.Length-1})
            {
                var target=AreaWorldBuilder.GeneratedBossStats(hardware,stage);
                var reference=EffectBalanceAnalysis.FixedMain(basis,target,Array.Empty<PluginDefinition>());
                // Cache singles by card and endpoint level rather than recomputing them per pair.
                var variants=new PluginDefinition[cards.Count,2];
                var singles=new FixedMainProfile[cards.Count,2];
                for(int i=0;i<cards.Count;i++)
                for(int endpoint=0;endpoint<2;endpoint++)
                {
                    var card=cards[i];
                    variants[i,endpoint]=PluginLevels.At(card,endpoint==0?1:PluginLevels.MaxLevelFor(card.ProposalId));
                    singles[i,endpoint]=EffectBalanceAnalysis.FixedMain(basis,target,new[]{variants[i,endpoint]});
                }
                for(int i=0;i<cards.Count;i++)
                for(int j=i+1;j<cards.Count;j++)
                for(int x=0;x<2;x++)
                for(int y=0;y<2;y++)
                {
                    var a=variants[i,x]; var b=variants[j,y];
                    if(x==1 && a.Level==variants[i,0].Level || y==1 && b.Level==variants[j,0].Level) continue;
                    var first=singles[i,x]; var second=singles[j,y];
                    var pair=EffectBalanceAnalysis.FixedMain(basis,target,new[]{a,b});
                    bool ok=pair.Comparable && first.Comparable && second.Comparable;
                    Row(synergy,hardware,stage,a.ProposalId,a.Level,b.ProposalId,b.Level,N(reference.Dps),
                        first.Comparable?N(first.Dps):"",second.Comparable?N(second.Dps):"",
                        ok?N(pair.Dps):"",ok?N(first.Dps+second.Dps-reference.Dps):"",
                        ok?N(EffectBalanceAnalysis.PairInteraction(reference,first,second,pair)):"",
                        ok&&reference.Dps>0?N(pair.Dps/reference.Dps):"",ok?pair.IntervalTicks.ToString():"",
                        ok?N(BalanceAnalysis.SecondsToKill(target.MaxHealth,pair.Dps)):"",
                        pair.Converted,pair.RandomOrConditional,pair.Triggered,pair.ExtraShots);
                }
            }

            // Actual asset data, sorted by stable key, rather than a second skill table.
            var assets=new List<SkillAsset>();
            var ids=new HashSet<int>();
            foreach(string guid in AssetDatabase.FindAssets("t:SkillAsset",new[]{"Assets/_NeonVoid/Content/Skills"}))
            {
                var asset=AssetDatabase.LoadAssetAtPath<SkillAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if(asset==null)continue;
                asset.Validate();
                if(asset.Definition.IsEmpty || !ids.Add(asset.Definition.SkillId))
                    throw new InvalidOperationException("Empty or duplicate skill: "+asset.DocumentKey);
                assets.Add(asset);
            }
            assets.Sort((a,b)=>StringComparer.Ordinal.Compare(a.DocumentKey,b.DocumentKey));
            if(assets.Count==0)throw new InvalidOperationException("No skill assets found.");
            var skills=new StringBuilder("profile,skill,kind,mana,cooldown_ticks,damage_events,damage_per_cast_single_target,heal_per_cast,shield_per_cast,casts_per_second_cd,mana_demand_per_second,casts_per_second_sustainable,damage_per_second_sustainable,damage_per_mana\n");
            var sets=new StringBuilder("profile,skill_a,skill_b,skill_c,combined_mana_demand,regen,mana_factor,damage_per_second_sustainable,heal_per_second_nominal,shield_per_second_nominal\n");
            var sustain=new StringBuilder("profile,case,health_before,shield_absorbed,expected_healing_per_hit\n");
            foreach(int steps in new[]{0,10})
            {
                var allocation=new[]{
                    Invest(InvestableStat.AbilityPower,steps),Invest(InvestableStat.SkillHaste,steps),
                    Invest(InvestableStat.ManaRegen,steps)};
                var stats=CombatStatResolution.Resolve(StatInvestments.Apply(basis,allocation),null,StatCaps.Draft());
                var mana=ManaPool.ForStats(stats);
                string profile=steps==0?"base":"AP_haste_regen_10_steps_each";
                var damage=new double[assets.Count];var utility=new double[assets.Count];
                var casts=new double[assets.Count];var demand=new double[assets.Count];
                for(int i=0;i<assets.Count;i++)
                {
                    var a=assets[i];var def=a.Definition;var shape=a.Shape;
                    damage[i]=EffectBalanceAnalysis.DamagePerCast(def,shape,stats,boss);
                    utility[i]=EffectBalanceAnalysis.UtilityPerCast(def,shape,stats);
                    casts[i]=def.ManaCost>mana.Max?0:EffectBalanceAnalysis.CastRate(def,stats);
                    demand[i]=casts[i]*def.ManaCost;
                    double sustainable=casts[i]*EffectBalanceAnalysis.SharedManaFactor(demand[i],mana.RegenPerSecond);
                    Row(skills,profile,a.DocumentKey,shape.Kind,N(def.ManaCost),
                        CooldownMath.EffectiveCooldownTicks(def.BaseCooldownTicks,stats.SkillHaste),
                        EffectBalanceAnalysis.DamageEvents(shape),N(damage[i]),
                        N(shape.Kind==SkillEffectKind.SelfHeal?utility[i]:0),
                        N(shape.Kind==SkillEffectKind.SelfShield?utility[i]:0),N(casts[i]),N(demand[i]),
                        N(sustainable),N(sustainable*damage[i]),def.ManaCost>0?N(damage[i]/def.ManaCost):"");
                }
                for(int i=0;i<assets.Count;i++)
                for(int j=i+1;j<assets.Count;j++)
                for(int k=j+1;k<assets.Count;k++)
                {
                    double total=demand[i]+demand[j]+demand[k];
                    double factor=EffectBalanceAnalysis.SharedManaFactor(total,mana.RegenPerSecond);
                    double dps=0,heal=0,shield=0;
                    foreach(int index in new[]{i,j,k})
                    {
                        double rate=casts[index]*factor;
                        dps+=rate*damage[index];
                        if(assets[index].Shape.Kind==SkillEffectKind.SelfHeal)heal+=rate*utility[index];
                        if(assets[index].Shape.Kind==SkillEffectKind.SelfShield)shield+=rate*utility[index];
                    }
                    Row(sets,profile,assets[i].DocumentKey,assets[j].DocumentKey,assets[k].DocumentKey,
                        N(total),N(mana.RegenPerSecond),N(factor),N(dps),N(heal),N(shield));
                }
            }
            // Explicitly hypothetical sustain stat, with runtime policy and actual health limits.
            var sustainStats=basis;
            sustainStats.OmnivampPercent=10;
            sustainStats.OnHitLifestealPercent=10;
            var request=new DamageRequest {Flat=100,Type=DamageType.True};
            foreach(string label in new[]{"single","area","periodic","area_periodic"})
            {
                request.IsArea=label=="area"||label=="area_periodic";
                request.IsPeriodic=label=="periodic"||label=="area_periodic";
                foreach(float health in new[]{100f,20f})
                foreach(float absorbed in new[]{0f,50f})
                    Row(sustain,"hypothetical_10pct_each",label,N(health),N(absorbed),
                        N(EffectBalanceAnalysis.ExpectedHealingPerHit(request,sustainStats,boss,absorbed,health,label=="single")));
            }
            File.WriteAllText(Path.Combine(output,"plugin-effects.csv"),plugin.ToString());
            File.WriteAllText(Path.Combine(output,"plugin-pairs.csv"),pairs.ToString());
            File.WriteAllText(Path.Combine(output,"plugin-synergy.csv"),synergy.ToString());
            File.WriteAllText(Path.Combine(output,"skills.csv"),skills.ToString());
            File.WriteAllText(Path.Combine(output,"skill-sets.csv"),sets.ToString());
            File.WriteAllText(Path.Combine(output,"sustain.csv"),sustain.ToString());
        }

        private static VaccineStatInvestment Invest(InvestableStat stat,int steps)=>
            new VaccineStatInvestment(stat,steps,steps*StatInvestments.CostOf(stat));
    }
}
#endif
