using System.Linq;
using NeonVoid.Combat;
using NeonVoid.Combat.Skills;
using NeonVoid.UI;
using NUnit.Framework;
using UnityEngine;

namespace NeonVoid.Tests
{
    public sealed class SkillPresentationTests
    {
        [Test]
        public void FieldPreviewUsesActualScheduleAndHaste()
        {
            var asset=ScriptableObject.CreateInstance<SkillAsset>();
            try
            {
                asset.Configure("test.field","Field",new SkillDefinition {
                    SkillId=42,ManaCost=12,BaseCooldownTicks=120,
                    Damage=new DamageRequest {Flat=10,AdRatio=0.5f,ApRatio=1f,Type=DamageType.Magic}
                },new SkillShape {Kind=SkillEffectKind.PersistentField,RadiusUnits=3,
                    Field=FieldSchedule.Of(121,60)},SkillStatusEffect.None);
                var stats=CombatStats.StartingVaccine();
                stats.SkillHaste=100; stats.AttackDamage=20; stats.AbilityPower=10;
                string text=string.Join("\n",SkillPresentation.Describe(asset,stats));
                StringAssert.Contains("쿨타임 1초 (기본 2초)",text);
                StringAssert.Contains("최대 3회",text);
                StringAssert.Contains("마법 피해/회 30",text);
                StringAssert.Contains("AD 50% + AP 100%",text);
            }
            finally { Object.DestroyImmediate(asset); }
        }

        [Test]
        public void BrowserFilterCombinesRoleAndSearchAndSummaryUsesEffectiveCooldown()
        {
            var asset = ScriptableObject.CreateInstance<SkillAsset>();
            try
            {
                asset.Configure("skill.arc_test", "Arc Pulse", new SkillDefinition
                {
                    SkillId = 42, ManaCost = 12, BaseCooldownTicks = 120,
                    Damage = new DamageRequest { Flat = 10, Type = DamageType.Magic }
                }, new SkillShape { Kind = SkillEffectKind.ConeDamage, RadiusUnits = 3, ConeHalfAngleDegrees = 45 },
                    SkillStatusEffect.None);
                Assert.IsTrue(SkillPresentation.Matches(asset, " ARC ", 1));
                Assert.IsTrue(SkillPresentation.Matches(asset, "광역", 0));
                Assert.IsFalse(SkillPresentation.Matches(asset, "ARC", 3));
                Assert.IsFalse(SkillPresentation.Matches(asset, "missing", 0));
                Assert.IsFalse(SkillPresentation.Matches(null, "", 0));
                var stats = CombatStats.StartingVaccine();
                stats.SkillHaste = 100;
                Assert.AreEqual("광역 공격 · MP 12 · 1초", SkillPresentation.Summary(asset, stats));
            }
            finally { Object.DestroyImmediate(asset); }
        }

        [Test]
        public void ConeOutlineContainsCasterAndCorrectEndpoints()
        {
            var shape=new SkillShape {Kind=SkillEffectKind.ConeDamage,RadiusUnits=4,ConeHalfAngleDegrees=45};
            var outline=SkillPresentation.Outline(shape);
            Assert.AreEqual(Vector2.zero,outline[0]);
            Assert.AreEqual(-Mathf.Sqrt(0.5f),outline[1].x,0.0001f);
            Assert.AreEqual(Mathf.Sqrt(0.5f),outline[outline.Length-1].x,0.0001f);
            Assert.AreEqual(-Mathf.Sqrt(0.5f),outline[outline.Length-1].y,0.0001f);
            Assert.IsTrue(outline.All(p=>p.sqrMagnitude<=1.00001f));
            shape.ConeHalfAngleDegrees=180;
            Assert.AreEqual(1f,SkillPresentation.Outline(shape)[0].magnitude,0.0001f);
            Assert.IsEmpty(SkillPresentation.Outline(new SkillShape {Kind=SkillEffectKind.SelfHeal}));
        }
    }
}
