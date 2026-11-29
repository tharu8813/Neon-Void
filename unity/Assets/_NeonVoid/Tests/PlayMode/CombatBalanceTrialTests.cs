using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NeonVoid.Combat;
using NeonVoid.Combat.Skills;
using NeonVoid.Combat.Stats;
using NeonVoid.Plugins;
using NeonVoid.Progression;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

namespace NeonVoid.Tests.PlayModeTests
{
    /// <summary>Real combat components in a controlled fixture. No saved progression,
    /// no claim of actual player clear times. Enemy bodies stay stationary.</summary>
    public sealed class CombatBalanceTrialTests
    {
        private PrototypeArena _arena;
        private readonly List<SkillAsset> _assets=new List<SkillAsset>();
        private const int TickRate=60;

        [Serializable]
        public sealed class ProcCount
        {
            public string id;
            public int level,effectId,resolved;
        }

        [Serializable]
        public sealed class Trial
        {
            public int schema=2;
            public bool extremeFixture;
            public int ownedCards,peakShieldLayers,minimumObservedInterval;
            public string scenario,unityVersion;
            public int requestedFrames,actualTicks,configuredAttackInterval,minShotEventGap,maxShotEventGap;
            public int shotEvents,landedReports,projectileReports,skillOriginReports,otherReports,criticalReports;
            public int enemyDamageEvents,kills,firstKillTick=-1,primaryKillTick=-1;
            public int castAttempts,successfulCasts,cooldownRefusals,manaRefusals,otherRefusals;
            public int blockedByCooldown,blockedByCycleOrLimit;
            public double enemyHealthRemoved,reportedHealthRemoved,projectileReportedDamage,skillOriginReportedDamage;
            public double playerHealthRemoved,enemyOutcomeHealingRequested,manaSpent;
            public float initialMana,finalMana,minimumMana,initialHealth,finalHealth,peakShield,primaryInitialHealth;
            public double nominalBasicHit,nominalBasicDps,observedDamagePerSecond;
            public string[] grantedCards;
            public ProcCount[] procs;
        }

        [UnityTest]
        public IEnumerator BaselineTrialRecordsRealDamageAndCadence()
        {
            Trial report=null;
            yield return Run("baseline",180,false,false,Array.Empty<PluginDefinition>(),t=>report=t);
            Assert.IsNotNull(report);
            Assert.Greater(report.actualTicks,0);
            Assert.Greater(report.shotEvents,1);
            Assert.Greater(report.projectileReports,0);
            Assert.Greater(report.enemyHealthRemoved,0);
            Assert.AreEqual(report.enemyHealthRemoved,report.reportedHealthRemoved,0.001);
            Assert.AreEqual(report.nominalBasicHit*report.projectileReports,report.projectileReportedDamage,0.01);
            Assert.AreEqual(report.configuredAttackInterval,report.minShotEventGap);
            Assert.AreEqual(report.configuredAttackInterval,report.maxShotEventGap);
            Assert.AreEqual(0,report.successfulCasts);
        }

        [UnityTest]
        public IEnumerator SkillAndProcTrialRecordsRealManaAndResolvedEffects()
        {
            Trial report=null;
            yield return Run("skills_and_proc",360,true,false,new[]{
                PluginCatalog.ExecutionBarrier(),PluginCatalog.ArcChain(),
                PluginCatalog.DetonationGlyph()},t=>report=t);
            Assert.IsNotNull(report);
            Assert.Greater(report.successfulCasts,0);
            Assert.Greater(report.manaSpent,0);
            Assert.Greater(report.cooldownRefusals+report.manaRefusals,0);
            Assert.Greater(report.enemyHealthRemoved,0);
            Assert.Greater(report.skillOriginReports,0);
            Assert.Greater(report.peakShield,0);
            Assert.Greater(report.enemyOutcomeHealingRequested,0);
            Assert.AreEqual(report.castAttempts,report.successfulCasts+report.cooldownRefusals+
                report.manaRefusals+report.otherRefusals);
            int resolved=0;
            foreach(var p in report.procs) resolved+=p.resolved;
            Assert.Greater(resolved,0);
        }

        private static PluginDefinition[] AllCardsForStress()
        {
            // Give the rare-bonus card last: all approved rare cards are already owned.
            // This avoids a random free card being counted as an extra distinct grant.
            var cards=new List<PluginDefinition>();
            var bonus=PluginCatalog.RareAcquisition();
            foreach(var card in PluginCatalog.All())
                if(card.ProposalId!=bonus.ProposalId)cards.Add(card);
            cards.Add(bonus);
            return cards.ToArray();
        }

        private static PluginDefinition[] ChainStressCards()=>new[]{
            PluginCatalog.ArcChain(),PluginCatalog.DetonationGlyph(),
            PluginCatalog.CorrosionMark(),PluginCatalog.ThrottleAmplifier(),
            PluginCatalog.ExecutionBarrier(),PluginCatalog.PeriodicBarrier()
        };

        [UnityTest]
        public IEnumerator MaxLevelChainAndShieldStressRespectsRuntimeBounds()
        {
            Trial report=null;
            yield return Run("max_chain_shield",720,true,false,ChainStressCards(),t=>report=t,extreme:true);
            Assert.IsNotNull(report);
            Assert.Greater(report.actualTicks,0);
            Assert.Greater(report.projectileReports,0);
            Assert.Greater(report.successfulCasts,0);
            Assert.Greater(report.peakShieldLayers,0);
            Assert.Greater(report.enemyOutcomeHealingRequested,0);
            Assert.Greater(report.blockedByCooldown,0);
            Assert.AreEqual(AttackRateMath.IntervalTicks(StatCaps.Draft().MaxAttacksPerSecond),
                report.configuredAttackInterval);
            // These cards have no bonus volley/burst: a shorter gap would bypass the cap.
            Assert.GreaterOrEqual(report.minShotEventGap,report.minimumObservedInterval);
            Assert.Greater(report.shotEvents,1);
            foreach(var proc in report.procs)
            {
                Assert.AreEqual(PluginLevels.MaxLevelFor(proc.id),proc.level);
                if(proc.id==PluginCatalog.ArcChain().ProposalId ||
                    proc.id==PluginCatalog.DetonationGlyph().ProposalId)
                    Assert.Greater(proc.resolved,0,proc.id);
            }
        }

        [UnityTest]
        public IEnumerator AllApprovedCardsAtMaxLevelCanRunTogether()
        {
            Trial report=null;
            var cards=AllCardsForStress();
            yield return Run("all_max",720,true,false,cards,t=>report=t,extreme:true);
            Assert.IsNotNull(report);
            Assert.AreEqual(cards.Length,report.ownedCards);
            Assert.Greater(report.shotEvents,0);
            Assert.Greater(report.enemyHealthRemoved,0);
            Assert.Greater(report.successfulCasts,0);
            foreach(var proc in report.procs)
                Assert.AreEqual(PluginLevels.MaxLevelFor(proc.id),proc.level,proc.id);
        }

        [UnityTest,Category("BalanceTrial")]
        public IEnumerator ExportControlledCombatTrials()
        {
            if(Environment.GetEnvironmentVariable("NEON_VOID_BALANCE_TRIAL")!="1")
                Assert.Ignore("Opt-in: set NEON_VOID_BALANCE_TRIAL=1.");
            string output=Environment.GetEnvironmentVariable("NEON_VOID_BALANCE_OUTPUT");
            if(string.IsNullOrWhiteSpace(output))
                output=Path.Combine(Application.temporaryCachePath,"NeonVoidBalanceTrials");
            Directory.CreateDirectory(output);
            yield return Export(output,"baseline",false,false,Array.Empty<PluginDefinition>());
            yield return Export(output,"passives",false,false,new[]{
                PluginCatalog.ThrottleAmplifier(),PluginCatalog.WeaknessAnalysis()});
            yield return Export(output,"chain_explosion",false,false,new[]{
                PluginCatalog.ArcChain(),PluginCatalog.DetonationGlyph(),PluginCatalog.SupportRound()});
            yield return Export(output,"skills_barrier",true,false,new[]{
                PluginCatalog.ExecutionBarrier(),PluginCatalog.SkillResponse(),PluginCatalog.ArcChain()});
            yield return Export(output,"conversion_pair",false,false,new[]{
                PluginCatalog.LaserCore(),PluginCatalog.BoomerangProtocol(),PluginCatalog.SupportRound()});
            yield return Export(output,"finite_target",true,true,new[]{
                PluginCatalog.ThrottleAmplifier(),PluginCatalog.ArcChain()});
            yield return Export(output,"max_chain_shield",true,false,ChainStressCards(),extreme:true);
            yield return Export(output,"all_max",true,false,AllCardsForStress(),extreme:true);
        }

        private IEnumerator Export(string output,string name,bool skills,bool finite,PluginDefinition[] cards,bool extreme=false)
        {
            Trial report=null;
            yield return Run(name,1800,skills,finite,cards,t=>report=t,extreme);
            Assert.IsNotNull(report);
            File.WriteAllText(Path.Combine(output,"trial-"+name+".json"),JsonUtility.ToJson(report,true));
        }

        private SkillAsset Equip(int slot,string key,SkillDefinition definition,SkillShape shape)
        {
            var asset=PrototypeArena.SkillFrom(key,definition,shape,SkillStatusEffect.None);
            _assets.Add(asset);
            _arena.Caster.Equip(slot,asset);
            return asset;
        }

        private void EquipFixtureSkills()
        {
            // Explicit synthetic fixtures, NOT copies promised to stay in sync with authored assets.
            Equip(0,"trial.cone",new SkillDefinition{SkillId=9101,ManaCost=25,BaseCooldownTicks=300,
                Damage=new DamageRequest{Flat=10,ApRatio=0.8f,Type=DamageType.Magic,IsArea=true}},
                new SkillShape{Kind=SkillEffectKind.ConeDamage,RadiusUnits=5,ConeHalfAngleDegrees=45});
            Equip(1,"trial.field",new SkillDefinition{SkillId=9102,ManaCost=40,BaseCooldownTicks=480,
                Damage=new DamageRequest{Flat=4,ApRatio=0.25f,Type=DamageType.Magic,IsArea=true,IsPeriodic=true}},
                new SkillShape{Kind=SkillEffectKind.PersistentField,RadiusUnits=3,Field=FieldSchedule.Of(300,30)});
            Equip(2,"trial.heal",new SkillDefinition{SkillId=9103,ManaCost=30,BaseCooldownTicks=540,
                Damage=new DamageRequest{Flat=18,ApRatio=0.5f,Type=DamageType.Magic}},
                new SkillShape{Kind=SkillEffectKind.SelfHeal});
        }

        private IEnumerator Run(string scenario,int frames,bool skills,bool finite,PluginDefinition[] cards,Action<Trial> done,bool extreme=false)
        {
            // Use the default +Z aim; the second and third targets are off the central ray.
            _arena=PrototypeArena.Build(new Vector3(0f,0.7f,2.4f),
                new Vector3(1.7f,0.7f,2.4f),new Vector3(-1.7f,0.7f,2.4f));
            yield return _arena.Tick(2);
            _arena.Procs.Loadout.Clear();
            _arena.Procs.PushPassivesToOwner();
            var stats=CombatStats.StartingVaccine();
            if(skills){stats.AbilityPower=20;stats.OmnivampPercent=15;}
            stats.MaxHealth=1000;
            // Deliberately unreachable fixture values, not a proposed player build or tuning.
            if(extreme)
            {
                stats.AttacksPerSecondBonus=1000;
                stats.OmnivampPercent=250;
                stats.OnHitLifestealPercent=250;
            }
            _arena.Player.Configure(PrototypeArena.PlayerTeam,stats);
            foreach(var enemy in _arena.Enemies)
            {
                var target=PrototypeArena.EnemyStats();
                target.MaxHealth=finite && enemy==_arena.Enemies[0]?120:100000;
                enemy.Configure(PrototypeArena.EnemyTeam,target);
            }
            foreach(var card in cards)
            {
                Assert.AreEqual(PluginGrantVerdict.Granted,_arena.Procs.Grant(card,out string why),why);
                if(!extreme)continue;
                for(int level=PluginLevels.FirstLevel+1;level<=PluginLevels.MaxLevelFor(card.ProposalId);level++)
                    Assert.AreEqual(PluginGrantVerdict.LevelledUp,_arena.Procs.Grant(card,out why),why);
                Assert.AreEqual(PluginGrantVerdict.RejectedAlreadyCarried,_arena.Procs.Grant(card,out why),why);
                Assert.AreEqual(PluginLevels.MaxLevelFor(card.ProposalId),
                    _arena.Procs.Loadout.LevelOf(card.ProposalId));
            }
            if(skills)EquipFixtureSkills();
            Physics.SyncTransforms();

            var primary=_arena.Enemies[0];
            long start=_arena.Runner.TickIndex;
            var report=new Trial{
                scenario=scenario,unityVersion=Application.unityVersion,requestedFrames=frames,
                configuredAttackInterval=_arena.Attacker.IntervalTicks,
                minimumObservedInterval=_arena.Attacker.IntervalTicks,
                extremeFixture=extreme,ownedCards=_arena.Procs.Loadout.OwnedCount,
                initialMana=_arena.Player.Mana.Current,minimumMana=_arena.Player.Mana.Current,
                initialHealth=_arena.Player.Health.Current,primaryInitialHealth=primary.Health.Current,
                grantedCards=new string[cards.Length],procs=new ProcCount[cards.Length]
            };
            var before=new int[cards.Length];
            int cooldownBefore=_arena.Procs.BlockedByInternalCooldown,cycleBefore=_arena.Procs.BlockedByCycleOrLimit;
            for(int i=0;i<cards.Length;i++)
            {
                report.grantedCards[i]=cards[i].ProposalId;
                before[i]=_arena.Procs.ResolvedCountOf(cards[i].EffectId);
            }
            var basic=new DamageRequest{AdRatio=1,Type=DamageType.Physical,CanCrit=true};
            report.nominalBasicHit=BalanceAnalysis.ExpectedHit(basic,_arena.Player.Stats,primary.Stats);
            report.nominalBasicDps=report.nominalBasicHit*TickRate/Math.Max(1,report.configuredAttackInterval);
            long lastShot=-1;
            void OnShot(Vector3 direction)
            {
                long tick=_arena.Runner.TickIndex;
                report.shotEvents++;
                if(lastShot>=0)
                {
                    int gap=(int)(tick-lastShot);
                    if(report.shotEvents==2 || gap<report.minShotEventGap)report.minShotEventGap=gap;
                    report.maxShotEventGap=Math.Max(report.maxShotEventGap,gap);
                }
                lastShot=tick;
            }
            void OnHit(HitReport hit)
            {
                if(!hit.Landed)return;
                report.landedReports++;
                report.reportedHealthRemoved+=hit.HealthRemoved;
                if(hit.IsCritical)report.criticalReports++;
                switch(hit.Origin)
                {
                    case HitOrigin.Projectile:report.projectileReports++;report.projectileReportedDamage+=hit.HealthRemoved;break;
                    case HitOrigin.Skill:report.skillOriginReports++;report.skillOriginReportedDamage+=hit.HealthRemoved;break;
                    default:report.otherReports++;break;
                }
            }
            void OnEnemyDamage(CombatActor actor,DamageOutcome outcome)
            {
                report.enemyDamageEvents++;
                report.enemyHealthRemoved+=outcome.HealthRemoved;
                report.enemyOutcomeHealingRequested+=outcome.Lifesteal.Total;
                if(outcome.Killed)
                {
                    int tick=(int)(_arena.Runner.TickIndex-start);
                    if(report.kills++==0)report.firstKillTick=tick;
                    if(actor==primary && report.primaryKillTick<0)report.primaryKillTick=tick;
                }
            }
            void OnPlayerDamage(CombatActor actor,DamageOutcome outcome)=>report.playerHealthRemoved+=outcome.HealthRemoved;
            _arena.Attacker.ShotFired+=OnShot;
            _arena.Player.HitLanded+=OnHit;
            _arena.Player.DamageTaken+=OnPlayerDamage;
            foreach(var enemy in _arena.Enemies)enemy.DamageTaken+=OnEnemyDamage;
            _arena.Attacker.enabled=true;
            try
            {
                for(int frame=0;frame<frames;frame++)
                {
                    // Predictable incoming pressure for sustain tests, not enemy AI.
                    if(skills && frame%60==0)
                        _arena.Player.ReceiveDamage(new DamageRequest{Flat=12,Type=DamageType.True},
                            CombatStats.StartingVaccine(),isOnHitEvent:false);
                    if(skills && frame%30==0)
                    {
                        for(int slot=0;slot<3;slot++)
                        {
                            report.castAttempts++;
                            var cast=_arena.Caster.CastSlot(slot,new Vector2(0,5));
                            if(cast.Succeeded){report.successfulCasts++;report.manaSpent+=cast.ManaSpent;}
                            else if(cast.Rejection==SkillCastRejection.OnCooldown)report.cooldownRefusals++;
                            else if(cast.Rejection==SkillCastRejection.NotEnoughMana)report.manaRefusals++;
                            else report.otherRefusals++;
                            report.minimumMana=Math.Min(report.minimumMana,_arena.Player.Mana.Current);
                            report.peakShield=Math.Max(report.peakShield,_arena.Player.Shields.Total);
                        }
                    }
                    yield return null;
                    report.minimumObservedInterval=Math.Min(report.minimumObservedInterval,_arena.Attacker.IntervalTicks);
                    report.peakShieldLayers=Math.Max(report.peakShieldLayers,_arena.Player.Shields.LayerCount);
                    if(extreme)AssertExtremeState();
                    report.minimumMana=Math.Min(report.minimumMana,_arena.Player.Mana.Current);
                    report.peakShield=Math.Max(report.peakShield,_arena.Player.Shields.Total);
                }
                report.actualTicks=(int)(_arena.Runner.TickIndex-start);
                report.finalMana=_arena.Player.Mana.Current;
                report.finalHealth=_arena.Player.Health.Current;
                if(extreme)
                {
                    AssertFiniteNonnegative(report.enemyHealthRemoved,"damage");
                    AssertFiniteNonnegative(report.reportedHealthRemoved,"hit damage");
                    AssertFiniteNonnegative(report.enemyOutcomeHealingRequested,"requested healing");
                    // Periodic status damage (e.g. Dismantle) has no credited attacker
                    // and legitimately produces DamageTaken without a player HitLanded.
                    Assert.LessOrEqual(report.reportedHealthRemoved,report.enemyHealthRemoved+0.01);
                    if(scenario=="max_chain_shield")
                        Assert.AreEqual(report.enemyHealthRemoved,report.reportedHealthRemoved,0.01);
                    Assert.AreEqual(report.castAttempts,report.successfulCasts+report.cooldownRefusals+
                        report.manaRefusals+report.otherRefusals);
                }
                report.observedDamagePerSecond=report.actualTicks>0?report.enemyHealthRemoved*TickRate/report.actualTicks:0;
                report.blockedByCooldown=_arena.Procs.BlockedByInternalCooldown-cooldownBefore;
                report.blockedByCycleOrLimit=_arena.Procs.BlockedByCycleOrLimit-cycleBefore;
                for(int i=0;i<cards.Length;i++)
                    report.procs[i]=new ProcCount{id=cards[i].ProposalId,level=_arena.Procs.Loadout.LevelOf(cards[i].ProposalId),
                        effectId=cards[i].EffectId,resolved=_arena.Procs.ResolvedCountOf(cards[i].EffectId)-before[i]};
            }
            finally
            {
                _arena.Attacker.enabled=false;
                _arena.Attacker.ShotFired-=OnShot;
                _arena.Player.HitLanded-=OnHit;
                _arena.Player.DamageTaken-=OnPlayerDamage;
                foreach(var enemy in _arena.Enemies)enemy.DamageTaken-=OnEnemyDamage;
                Cleanup();
            }
            yield return null;
            done(report);
        }

        private static void AssertFiniteNonnegative(double value,string label)
        {
            Assert.IsFalse(double.IsNaN(value)||double.IsInfinity(value),label);
            Assert.GreaterOrEqual(value,0,label);
        }

        private void AssertExtremeState()
        {
            var player=_arena.Player;
            AssertFiniteNonnegative(player.Health.Current,"player health");
            Assert.LessOrEqual(player.Health.Current,player.Health.Max);
            AssertFiniteNonnegative(player.Mana.Current,"mana");
            Assert.LessOrEqual(player.Mana.Current,player.Mana.Max);
            AssertFiniteNonnegative(player.Shields.Total,"shield");
            double sum=0;
            for(int i=0;i<player.Shields.LayerCount;i++)
            {
                var layer=player.Shields.LayerAt(i);
                AssertFiniteNonnegative(layer.Remaining,"shield layer");
                sum+=layer.Remaining;
            }
            Assert.AreEqual(sum,player.Shields.Total,Math.Max(0.001,sum*0.00001));
            Assert.GreaterOrEqual(_arena.Attacker.IntervalTicks,
                AttackRateMath.IntervalTicks(StatCaps.Draft().MaxAttacksPerSecond));
            foreach(var enemy in _arena.Enemies)
            {
                AssertFiniteNonnegative(enemy.Health.Current,"enemy health");
                Assert.LessOrEqual(enemy.Health.Current,enemy.Health.Max);
            }
        }

        [TearDown]
        public void Cleanup()
        {
            if(_arena!=null){_arena.Dispose();_arena=null;}
            foreach(var asset in _assets)if(asset!=null)Object.Destroy(asset);
            _assets.Clear();
        }
    }
}
