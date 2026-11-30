using NeonVoid.Combat.AI;
using System;
using System.Collections.Generic;
using NeonVoid.Missions;
using NeonVoid.Missions.Generation;
using NeonVoid.Combat;
using NeonVoid.Combat.Stats;
using NeonVoid.Core;
using NeonVoid.Plugins;

namespace NeonVoid.Progression
{
    /// <summary>Cumulative outcome of a controlled reward-only full-clear replay.</summary>
    public sealed class RewardEconomyStage
    {
        public HardwareId Hardware;
        public uint MapSeed, EffectiveSeed;
        public int GeneratorVersion;
        public int Purified, Level, Screens, Picks, EmptyScreens, HighTierScreens;
        public int CommonPicks, RarePicks, LegendaryPicks, MythicPicks;
        public int Owned, TotalPluginLevels, RerollsGranted, RerollsLeft, ChallengeScreens;
        public bool SupplyPresent, ChallengePresent;
        public long MissionXp, NominalXp;
    }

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
            if(double.IsNaN(health) || double.IsInfinity(health) || health<0) return -1;
            if(health==0) return 0;
            if(double.IsNaN(dps) || double.IsInfinity(dps) || dps<=0) return -1;
            double seconds=health/dps;
            return double.IsInfinity(seconds)?-1:seconds;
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

        /// <summary>Full-clear XP from actual generated placements, using runtime per-event rounding.</summary>
        public static long FullClearXp(AreaLayout layout, int purified)
        {
            if (layout == null) throw new ArgumentNullException(nameof(layout));
            return (layout.Enemies.Count - layout.EliteCount) * MissionXpBudget.XpForNormalKill(purified) +
                layout.EliteCount * MissionXpBudget.XpForEliteKill(purified) +
                layout.Objectives.Count * MissionXpBudget.XpForObjective(purified) +
                MissionXpBudget.XpForBoss(purified);
        }

        public const double DraftAreaMinSeconds = 480;
        public const double DraftAreaMaxSeconds = 720;

        public static string CompareDraftAreaTime(double seconds) =>
            double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0 ? "unavailable" :
            seconds < DraftAreaMinSeconds ? "below" : seconds > DraftAreaMaxSeconds ? "above" : "within";

        /// <summary>Replays the actual level curve, reward session, roller, grant and upgrade rules
        /// without a Unity scene. Each area uses normal difficulty and zero external luck, fixed
        /// kill order (generated list), optional event, objectives, boss, then purification.
        /// The two deliberately simple policies are first available/no rerolls and highest
        /// rarity/one reroll per low-tier screen, taking supply rerolls if available.
        /// These are controlled economy scenarios, not player AI or measured combat.</summary>
        public static RewardEconomyStage[] ReplayRewardEconomy(IReadOnlyList<AreaLayout> layouts,
            long runId, uint rewardSeed, bool rarityPolicy)
        {
            if (layouts == null || layouts.Count == 0 || layouts.Count > HardwareIds.All.Length)
                throw new ArgumentException("Expected one to five distinct hardware layouts.", nameof(layouts));
            var seen = new HashSet<HardwareId>();
            foreach (var layout in layouts)
                if (layout == null || !seen.Add(layout.Spec.Hardware))
                    throw new ArgumentException("Layouts must be non-null and unique.", nameof(layouts));

            var run = new MissionRunState();
            if (!run.TryBegin(new RunIdentity(runId, rewardSeed), 0))
                throw new ArgumentException("Invalid run identity.", nameof(runId));
            var loadout = new PluginLoadout();
            var session = new RewardSession(RewardRoller.Approved(), loadout);
            session.BeginMission();
            var rows = new RewardEconomyStage[layouts.Count];
            int picked = 0, empty = 0, high = 0, challenges = 0;
            var grades = new int[RewardRollTable.Grades];
            long nominal = 0;

            void Drain()
            {
                while (session.IsOpen)
                {
                    var screen = session.Screen;
                    if (screen.ShowsHighTier) high++;
                    if (rarityPolicy && !screen.ShowsHighTier && session.RerollsLeft > 0 &&
                        !screen.Cards[0].IsEmpty)
                    {
                        if (!session.Reroll(0).Ok)
                            throw new InvalidOperationException("Replay reroll was refused.");
                    }

                    int slot = -1;
                    for (int i = 0; i < screen.Cards.Count; i++)
                    {
                        var card = screen.Cards[i];
                        if (card.IsEmpty) continue;
                        if (slot < 0 || (rarityPolicy &&
                            (int)card.Definition.Rarity > (int)screen.Cards[slot].Definition.Rarity))
                            slot = i;
                    }
                    if (slot < 0) { empty++; session.Dismiss(); continue; }
                    int grade = (int)screen.Cards[slot].Definition.Rarity;
                    var result = session.Pick(slot);
                    if (!result.Ok) throw new InvalidOperationException("Replay grant refused: " + result.Detail);
                    picked++;
                    grades[grade]++;
                }
            }

            for (int stage = 0; stage < layouts.Count; stage++)
            {
                AreaLayout layout = layouts[stage];
                HardwareId hardware = layout.Spec.Hardware;
                var conditions = new RewardConditions(RewardDifficulty.Normal, stage, 0);
                void Award(long amount)
                {
                    int before = run.MissionLevel;
                    if (!run.TryAwardMissionXp(amount))
                        throw new InvalidOperationException("Replay XP was refused.");
                    for (int level = before + 1; level <= run.MissionLevel; level++)
                        session.Enqueue(runId, conditions, rewardSeed, level);
                    Drain();
                }

                foreach (var spawn in layout.Enemies)
                    Award(spawn.IsElite ? MissionXpBudget.XpForEliteKill(stage) :
                        MissionXpBudget.XpForNormalKill(stage));
                if (rarityPolicy && layout.SelectableSupply && !session.TryGrantEventReroll(hardware))
                    throw new InvalidOperationException("Replay supply reroll was refused.");
                if (layout.ChallengeCell.HasValue)
                {
                    session.Open(runId, conditions, rewardSeed, isChallenge: true);
                    challenges++;
                    Drain();
                }
                for (int i = 0; i < layout.Objectives.Count; i++) Award(MissionXpBudget.XpForObjective(stage));
                Award(MissionXpBudget.XpForBoss(stage));
                if (!run.TryRecordPurification()) throw new InvalidOperationException("Replay purification refused.");
                session.Enqueue(runId, new RewardConditions(RewardDifficulty.Normal, stage + 1, 0), rewardSeed);
                Drain();
                nominal += MissionXpBudget.XpForArea(stage);
                int levels = 0;
                foreach (var plugin in loadout.Carried) levels += plugin.Level;
                rows[stage] = new RewardEconomyStage
                {
                    Hardware = hardware, MapSeed = layout.Spec.Seed, EffectiveSeed = layout.EffectiveSeed,
                    GeneratorVersion = layout.Spec.GeneratorVersion, Purified = stage + 1,
                    Level = run.MissionLevel, MissionXp = run.MissionXp, NominalXp = nominal,
                    Screens = session.ScreensThisMission, Picks = picked, EmptyScreens = empty,
                    HighTierScreens = high, CommonPicks = grades[0], RarePicks = grades[1],
                    LegendaryPicks = grades[2], MythicPicks = grades[3], Owned = loadout.OwnedCount,
                    TotalPluginLevels = levels, RerollsGranted = session.TotalRerollsGranted,
                    RerollsLeft = session.RerollsLeft, ChallengeScreens = challenges,
                    SupplyPresent = layout.SupplyCell.HasValue, ChallengePresent = layout.ChallengeCell.HasValue,
                };
            }
            return rows;
        }

        public static double SumCombatSeconds(double a, double b) =>
            a < 0 || b < 0 || double.IsNaN(a) || double.IsNaN(b) ||
            double.IsInfinity(a+b) ? -1 : a+b;

        /// <summary>Default fixed dwell for a completed hardware area, excluding travel,
        /// failed attempts and optional extraction-pad dwell.</summary>
        public static double AreaDwellSeconds(HardwareId hardware, IReadOnlyList<AreaObjectiveSpec> objectives)
        {
            if (!HardwareIds.IsArea(hardware)) throw new ArgumentOutOfRangeException(nameof(hardware));
            if (objectives == null) throw new ArgumentNullException(nameof(objectives));
            double ticks = BossPatternCycle.DraftEntranceTicks + HardwareAreaRuntime.DraftConsoleDwellTicks;
            foreach (var objective in objectives)
                if (objective.Kind == AreaObjectiveKind.Hold) ticks += AreaObjectives.HoldTicksFor(hardware);
                else if (objective.Kind == AreaObjectiveKind.Sequence) ticks += AreaObjectives.ChainNodeTicksFor(hardware);
            return ticks / DesignConstants.SimulationTicksPerSecond;
        }

        public static double AreaSeconds(double combatSeconds,double dwellSeconds,double uptime,double overheadSeconds)
        {
            if(combatSeconds<0 || dwellSeconds<0 || overheadSeconds<0 ||
                double.IsNaN(combatSeconds) || double.IsNaN(dwellSeconds) || double.IsNaN(overheadSeconds) ||
                double.IsNaN(uptime) || uptime<=0 || uptime>1)
                return -1;
            double seconds=combatSeconds/uptime+dwellSeconds+overheadSeconds;
            return double.IsInfinity(seconds)?-1:seconds;
        }
    }
}
