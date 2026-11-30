#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NeonVoid.Combat;
using NeonVoid.Combat.AI;
using NeonVoid.Combat.Stats;
using NeonVoid.Missions;
using NeonVoid.Missions.Generation;
using NeonVoid.Plugins;
using NeonVoid.Progression;
using UnityEditor;
using UnityEngine;

namespace NeonVoid.EditorTools
{
    /// <summary>Exports deterministic draft comparisons; never edits assets, settings or saves.</summary>
    public static class BalanceReportExporter
    {
        private const float BaseRate=2f; // AutoAttacker prototype serialized default
        private const uint Seed=20261130u;
        private const int Screens=10000;
        private static readonly DamageRequest Basic=new DamageRequest {AdRatio=1f,Type=DamageType.Physical,CanCrit=true};
        private sealed class Build
        {
            public string Name;
            public CombatStats Stats;
            public float RateFraction;
            public int Points;
        }

        private static Build Make(string name,VaccineStatInvestment[] investments,params PluginDefinition[] plugins)
        {
            var basis=StatInvestments.Apply(CombatStats.StartingVaccine(),investments);
            var modifiers=new List<StatModifier>();
            float rate=0;
            int points=0;
            foreach(var i in investments) points+=i.PointsSpent;
            foreach(var plugin in plugins)
            {
                if(plugin.Passive.StatModifiers!=null) modifiers.AddRange(plugin.Passive.StatModifiers);
                rate+=plugin.Passive.AttackSpeedFraction;
            }
            return new Build {Name=name,Stats=CombatStatResolution.Resolve(basis,modifiers,StatCaps.Draft()),
                RateFraction=rate,Points=points};
        }

        private static VaccineStatInvestment Invest(InvestableStat stat,int count)=>
            new VaccineStatInvestment(stat,count,count*StatInvestments.CostOf(stat));

        private static Build[] Builds()
        {
            var none=Array.Empty<VaccineStatInvestment>();
            var ad=new[]{Invest(InvestableStat.AttackDamage,10)};
            var speed=new[]{Invest(InvestableStat.AttacksPerSecond,10)};
            var split=new[]{Invest(InvestableStat.AttackDamage,5),Invest(InvestableStat.AttacksPerSecond,5)};
            return new[]{
                Make("base",none),Make("AD_10_steps",ad),Make("rate_10_steps",speed),
                Make("split_5_5",split),
                Make("split_G04_G06_L1",split,PluginCatalog.WeaknessAnalysis(),PluginCatalog.ThrottleAmplifier()),
                Make("split_G04_G06_L3",split,PluginLevels.At(PluginCatalog.WeaknessAnalysis(),3),
                    PluginLevels.At(PluginCatalog.ThrottleAmplifier(),3))
            };
        }

        private static string N(double value)=>value.ToString("0.######",CultureInfo.InvariantCulture);
        private static void Row(StringBuilder b,params object[] cells)
        {
            for(int i=0;i<cells.Length;i++)
            {
                if(i>0)b.Append(',');
                string s=Convert.ToString(cells[i],CultureInfo.InvariantCulture)??"";
                b.Append('"').Append(s.Replace("\"","\"\"")).Append('"');
            }
            b.AppendLine();
        }

        [MenuItem("Neon Void/QA/Export Balance Report")]
        public static void Export()
        {
            string output=Environment.GetEnvironmentVariable("NEON_VOID_BALANCE_OUTPUT");
            if(string.IsNullOrWhiteSpace(output))
                output=Path.Combine(Application.dataPath,"..","Logs","balance");
            Directory.CreateDirectory(output);
            var builds=Builds();
            float cap=StatCaps.Draft().MaxAttacksPerSecond;
            var hits=new StringBuilder("build,investment_points,target,hp,armor,magic_resistance,expected_hit,interval_ticks,dps_full_uptime,ttk_seconds\n");
            var bosses=new StringBuilder("hardware,boss,pattern,warning_ticks,recovery_ticks,damage_type,damage_vs_base,target_ground,range_units\n");
            var phases=new StringBuilder("hardware,phase,health_threshold,warning_percent,recovery_percent,gimmick_interval_percent,patterns_per_cooling,cooling_ticks\n");
            var areas=new StringBuilder("build,hardware,seed,effective_seed,normal,elite,objectives,dwell_seconds,combat_seconds_full_uptime,fast_scenario_seconds,slow_scenario_seconds,fast_vs_target,slow_vs_target,purified_before,actual_full_clear_xp,generator_version\n");
            var encounters=new StringBuilder("hardware,role,purified_before,elite,hp,attack_damage,attack_mode,projectiles,warning_ticks,recovery_ticks,attack_interval_ticks,damage_per_projectile_vs_base,all_projectiles_damage_vs_base,base_basic_dps,base_ttk_seconds,kill_xp\n");
            var growth=new StringBuilder("areas,nominal_mission_xp,nominal_mission_level,vaccine_xp_success,starting_vaccine_level,earned_points\n");
            var rewards=new StringBuilder("difficulty,purified,luck,missed,common_weight_fraction,rare_weight_fraction,legendary_weight_fraction,mythic_weight_fraction\n");
            var rolls=new StringBuilder("difficulty,purified,luck,screens,common,rare,legendary,mythic,empty,high_tier_screens,fallback_cards,mean_completed_drought,max_completed_drought,trailing_drought\n");
            var warnings=new StringBuilder();
            foreach(var build in builds)
            {
                foreach(EnemyArchetypeId id in Enum.GetValues(typeof(EnemyArchetypeId)))
                    WriteHit(hits,build,id.ToString(),EnemyArchetypeCatalog.Of(id).Stats(),cap);
                WriteHit(hits,build,"objective",AreaWorldBuilder.PrototypeDeviceStats(),cap);
                // Retain the fixed reference row for earlier report comparisons.
                WriteHit(hits,build,"boss_shared_default",AreaWorldBuilder.PrototypeBossStats(),cap);
                foreach(var hardware in HardwareIds.All)
                for(int stage=0;stage<HardwareIds.All.Length;stage++)
                    WriteHit(hits,build,$"boss_{hardware}_stage{stage}",AreaWorldBuilder.GeneratedBossStats(hardware,stage),cap);
            }
            foreach(var hardware in HardwareIds.All)
            {
                var cycle=AreaWorldBuilder.CycleFor(hardware);
                var phase=cycle.PhaseProfile;
                Row(phases,hardware,phase.Name,N(phase.HealthThreshold),phase.WarningPercent,
                    phase.RecoveryPercent,phase.GimmickIntervalPercent,phase.PatternsPerCooling,phase.CoolingTicks);
                var boss=AreaWorldBuilder.GeneratedBossStats(hardware,0);
                for(int i=0;i<cycle.PatternCount;i++) WritePattern(bosses,hardware,cycle.PatternAt(i),boss);
                WritePattern(bosses,hardware,cycle.Gimmick,boss);
                var roles=new HashSet<EnemyArchetypeId>(AreaGenerator.DraftArchetypeMixFor(hardware));
                foreach(EnemyArchetypeId role in Enum.GetValues(typeof(EnemyArchetypeId)))
                {
                    if(!roles.Contains(role)) continue;
                    for(int stage=0;stage<HardwareIds.All.Length;stage++)
                    foreach(bool isElite in new[]{false,true})
                    {
                        var profile=AreaWorldBuilder.GeneratedEnemyArchetype(hardware,role,stage,isElite);
                        var stats=profile.Stats();
                        int shots=profile.EffectiveProjectileCount;
                        var request=new DamageRequest { AdRatio=profile.AdRatio/shots,Type=DamageType.Physical };
                        double perHit=BalanceAnalysis.ExpectedHit(request,stats,CombatStats.StartingVaccine());
                        double dps=BalanceAnalysis.Dps(Basic,builds[0].Stats,stats,BaseRate,builds[0].RateFraction,cap,1);
                        Row(encounters,hardware,role,stage,isElite,N(stats.MaxHealth),N(stats.AttackDamage),
                            profile.AttackMode,shots,profile.Brain.UsesCharge?profile.Brain.ChargeTelegraphTicks:profile.WindupTicks,
                            profile.Brain.UsesCharge?profile.Brain.ChargeRecoverTicks:0,profile.Brain.AttackIntervalTicks,
                            N(perHit),N(perHit*shots),N(dps),N(BalanceAnalysis.SecondsToKill(stats.MaxHealth,dps)),
                            isElite?MissionXpBudget.XpForEliteKill(stage):MissionXpBudget.XpForNormalKill(stage));
                    }
                }
                for(uint offset=0;offset<3;offset++)
                {
                    var spec=new AreaSpec(hardware,Seed+offset,3);
                    if(!AreaGenerator.TryGenerate(spec,out var layout,out string failure))
                    {
                        warnings.AppendLine(hardware+" "+spec.Seed+": "+failure);
                        continue;
                    }
                    var objectives=AreaObjectives.For(hardware,layout.Objectives.Count);
                    for(int stage=0;stage<HardwareIds.All.Length;stage++)
                    foreach(var build in builds)
                    {
                        double combat=0,dwell=0;
                        int normal=0,elite=0;
                        foreach(var spawn in layout.Enemies)
                        {
                            var stats=AreaWorldBuilder.GeneratedEnemyArchetype(hardware,spawn.Archetype,stage,spawn.IsElite).Stats();
                            if(spawn.IsElite)elite++;
                            else normal++;
                            combat=SumTime(combat,Ttk(build,stats,cap));
                        }
                        foreach(var objective in objectives)
                        {
                            if(objective.Kind==AreaObjectiveKind.Destroy)
                                combat=SumTime(combat,Ttk(build,AreaWorldBuilder.PrototypeDeviceStats(),cap));
                            else dwell+=(objective.Kind==AreaObjectiveKind.Sequence?
                                AreaObjectives.ChainNodeTicksFor(hardware):AreaObjectives.HoldTicksFor(hardware))/60.0;
                        }
                        combat=SumTime(combat,Ttk(build,AreaWorldBuilder.GeneratedBossStats(hardware,stage),cap));
                        dwell+=BossPatternCycle.DraftEntranceTicks/60.0;
                        double fast=BalanceAnalysis.AreaSeconds(combat,dwell,0.8,90);
                        double slow=BalanceAnalysis.AreaSeconds(combat,dwell,0.5,180);
                        long actualXp=normal*MissionXpBudget.XpForNormalKill(stage)+elite*MissionXpBudget.XpForEliteKill(stage)+
                            objectives.Length*MissionXpBudget.XpForObjective(stage)+MissionXpBudget.XpForBoss(stage);
                        // Single-area estimates are not whole-mission clear times.
                        Row(areas,build.Name,hardware,spec.Seed,layout.EffectiveSeed,normal,elite,objectives.Length,
                            N(dwell),N(combat),N(fast),N(slow),"not_evaluated","not_evaluated",stage,actualXp,spec.GeneratorVersion);
                    }
                }
            }
            long missionXp=0;
            for(int n=1;n<=HardwareIds.All.Length;n++)
            {
                missionXp+=MissionXpBudget.XpForArea(n-1);
                long vaccineXp=VaccineXpBudget.XpEarnedAtStandardObjectiveRate(n);
                int level=ProgressionCurves.DraftVaccineLevels.LevelFor(vaccineXp);
                Row(growth,n,missionXp,ProgressionCurves.DraftMissionLevels.LevelFor(missionXp),
                    vaccineXp,level,(level-1)*ProgressionCurves.DraftPointsPerVaccineLevel);
            }
            foreach(RewardDifficulty difficulty in Enum.GetValues(typeof(RewardDifficulty)))
            foreach(int purified in new[]{1,3,5})
            foreach(float luck in new[]{0f,0.5f,10f,25f})
            {
                var conditions=new RewardConditions(difficulty,purified,luck);
                foreach(int missed in new[]{0,5,10})
                {
                    var weights=BalanceAnalysis.RarityWeights(conditions,missed);
                    Row(rewards,difficulty,purified,N(luck),missed,N(weights[0]),N(weights[1]),N(weights[2]),N(weights[3]));
                }
                var roller=RewardRoller.Approved();
                long[] count=new long[4];
                int empty=0,high=0,fallback=0,gap=0,maxGap=0;
                long completedGapSum=0;
                for(int i=0;i<Screens;i++)
                {
                    var screen=roller.Deal(1L,i+1,conditions,Seed);
                    foreach(var card in screen.Cards)
                    {
                        if(card.IsEmpty){empty++;continue;}
                        count[(int)card.Definition.Rarity]++;
                        if(card.FellBack)fallback++;
                    }
                    if(screen.ShowsHighTier)
                    {
                        high++;completedGapSum+=gap;maxGap=Math.Max(maxGap,gap);gap=0;
                    }
                    else gap++;
                }
                Row(rolls,difficulty,purified,N(luck),Screens,count[0],count[1],count[2],count[3],empty,high,
                    fallback,N(high>0?completedGapSum/(double)high:0),maxGap,gap);
            }
            File.WriteAllText(Path.Combine(output,"dps.csv"),hits.ToString());
            File.WriteAllText(Path.Combine(output,"boss-patterns.csv"),bosses.ToString());
            File.WriteAllText(Path.Combine(output,"boss-phases.csv"),phases.ToString());
            File.WriteAllText(Path.Combine(output,"area-scenarios.csv"),areas.ToString());
            File.WriteAllText(Path.Combine(output,"generated-encounters.csv"),encounters.ToString());
            File.WriteAllText(Path.Combine(output,"growth.csv"),growth.ToString());
            File.WriteAllText(Path.Combine(output,"reward-weights.csv"),rewards.ToString());
            File.WriteAllText(Path.Combine(output,"reward-screens.csv"),rolls.ToString());
            File.WriteAllText(Path.Combine(output,"assumptions.txt"),
                "Draft / analytical comparisons only\nUnity="+Application.unityVersion+
                "\nSeed="+Seed+"\nNo skills, procs, misses, shields, regen, mutation, aim/travel, or multi-target DPS in damage model."+
                "\nArea estimates assume sequential kills; uptime 80% + 90s or 50% + 180s overhead."+
                "\nPrototype device and fixed boss reference retained; generated boss and enemy scenarios use runtime hardware/stage scaling, default elite values, no scene/prefab overrides. Boss pattern damage uses stage-zero profile; current scaling changes defence only."+
                "\nGenerated encounters report theoretical single-projectile and all-projectile damage, not hit probability or observed damage."+
                "\nArea estimates compare one area at a time; whole-mission 8-12 minute target is not evaluated by this report."+
                "\nActual full-clear XP sums per-event rounded awards; growth.csv remains the nominal curve reference."+
                "\nReward weights are before availability fallback. Screen trials use fixed conditions, pity, no ownership or rerolls."+
                "\nNo playtime or balance target has been validated.\nGeneration failures:\n"+warnings);
            EffectBalanceExporter.Export(output);
            Debug.Log("Neon Void balance report: "+output);
        }

        private static double SumTime(double a,double b)=>a<0||b<0?-1:a+b;
        private static double Ttk(Build build,CombatStats defender,float cap)=>
            BalanceAnalysis.SecondsToKill(defender.MaxHealth,
                BalanceAnalysis.Dps(Basic,build.Stats,defender,BaseRate,build.RateFraction,cap,1));
        private static void WriteHit(StringBuilder output,Build build,string target,CombatStats defender,float cap)
        {
            var hit=BalanceAnalysis.ExpectedHit(Basic,build.Stats,defender);
            int interval=AttackRateMath.IntervalTicksFor(BaseRate+build.Stats.AttacksPerSecondBonus,
                1+build.RateFraction,cap);
            double dps=BalanceAnalysis.Dps(Basic,build.Stats,defender,BaseRate,build.RateFraction,cap,1);
            Row(output,build.Name,build.Points,target,N(defender.MaxHealth),N(defender.PhysicalArmor),
                N(defender.MagicResistance),N(hit),interval,N(dps),N(BalanceAnalysis.SecondsToKill(defender.MaxHealth,dps)));
        }
        private static void WritePattern(StringBuilder output,HardwareId hardware,BossPattern pattern,CombatStats boss)
        {
            Row(output,hardware,AreaWorldBuilder.BossNameFor(hardware),pattern.Name,pattern.TelegraphTicks,
                pattern.RecoveryTicks,pattern.Damage.Type,
                N(BalanceAnalysis.ExpectedHit(pattern.Damage,boss,CombatStats.StartingVaccine())),pattern.TargetGround,N(pattern.RangeUnits));
        }
    }
}
#endif
