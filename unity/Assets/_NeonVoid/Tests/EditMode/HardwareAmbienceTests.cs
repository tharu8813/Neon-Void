using System;
using NeonVoid.Combat.Skills;
using NeonVoid.Missions;
using NeonVoid.Presentation;
using NUnit.Framework;

namespace NeonVoid.Tests
{
    public sealed class HardwareAmbienceTests
    {
        [Test]
        public void EveryHardwareHasADistinctPeriodicBoundedLoop()
        {
            var seen=new System.Collections.Generic.HashSet<AmbientZone>();
            float previous=0f;
            foreach(var area in HardwareIds.All)
            {
                var zone=HardwareAmbience.ZoneFor(MissionFlowPhase.InArea,area,AreaProgressPhase.Objectives);
                Assert.IsTrue(seen.Add(zone));
                var a=HardwareAmbience.Samples(zone);
                Assert.AreEqual(HardwareAmbience.SampleRate*HardwareAmbience.LoopSeconds,a.Length);
                double energy=0;
                float peak=0f;
                bool valid=true;
                foreach(float sample in a)
                {
                    valid &= !float.IsNaN(sample)&&!float.IsInfinity(sample);
                    peak=Math.Max(peak,Math.Abs(sample));
                    energy+=sample*sample;
                }
                Assert.IsTrue(valid);
                Assert.LessOrEqual(peak,0.5f);
                Assert.Greater(energy,0);
                Assert.Less(Math.Abs(a[0]-a[a.Length-1]),0.2f);
                Assert.AreNotEqual(previous,a[137]);
                previous=a[137];
            }
            Assert.AreEqual(AmbientZone.Boss,HardwareAmbience.ZoneFor(MissionFlowPhase.InArea,HardwareId.Cpu,AreaProgressPhase.Boss));
            Assert.AreEqual(AmbientZone.Hub,HardwareAmbience.ZoneFor(MissionFlowPhase.Hub,HardwareId.None,AreaProgressPhase.None));
            Assert.AreEqual(AmbientZone.Silent,HardwareAmbience.ZoneFor(MissionFlowPhase.Failed,HardwareId.Cpu,AreaProgressPhase.None));
        }

        [Test]
        public void SkillCuesUseSeparateIdsAndRespectEffectsBus()
        {
            Assert.AreEqual(AudioCue.SkillHeal,PrototypeAudioCues.ForSkill(SkillEffectKind.SelfHeal));
            Assert.AreEqual(AudioCue.SkillBlink,PrototypeAudioCues.ForSkill(SkillEffectKind.Teleport));
            Assert.AreEqual(AudioCue.SkillShield,PrototypeAudioCues.ForSkill(SkillEffectKind.SelfShield));
            Assert.AreEqual(AudioBus.Effects,PrototypeAudioCues.BusOf(AudioCue.Chain));
            Assert.AreEqual(AudioBus.Effects,PrototypeAudioCues.BusOf(AudioCue.RegionalWarning));
            Assert.Less(PrototypeAudioCues.GainOf(AudioCue.Shot),PrototypeAudioCues.GainOf(AudioCue.PlayerHurt));
        }
    }
}
