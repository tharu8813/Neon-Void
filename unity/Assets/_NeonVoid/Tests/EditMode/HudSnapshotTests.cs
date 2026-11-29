using System;
using NeonVoid.Missions;
using NeonVoid.Player;
using NeonVoid.UI;
using NUnit.Framework;

namespace NeonVoid.Tests
{
    /// <summary>
    /// What the HUD means by the numbers it draws, without a panel.
    /// <para>
    /// The arithmetic is separated from the writing so that both can fail independently. A
    /// bar computed right and never written, or written and never computed, are the two ways
    /// a HUD lies - and a test of "the HUD exists" catches neither.
    /// </para>
    /// </summary>
    public sealed class HudSnapshotTests
    {
        private static HudSnapshot Vitals(float health, float healthMax, float mana, float manaMax) =>
            new HudSnapshot(
                health, healthMax, mana, manaMax, 0f, 0,
                default, default, default,
                false, string.Empty, 0, 0,
                false, string.Empty, 0f, 0f,
                0f, 0f, false);

        [TestCase(MissionFlowPhase.Hub, AreaProgressPhase.None, "01")]
        [TestCase(MissionFlowPhase.Motherboard, AreaProgressPhase.None, "02")]
        [TestCase(MissionFlowPhase.InArea, AreaProgressPhase.Objectives, "03")]
        [TestCase(MissionFlowPhase.InArea, AreaProgressPhase.Boss, "04")]
        [TestCase(MissionFlowPhase.InArea, AreaProgressPhase.Purification, "05")]
        [TestCase(MissionFlowPhase.InArea, AreaProgressPhase.Purified, "06")]
        public void GuideFollowsActualMissionPhase(MissionFlowPhase phase, AreaProgressPhase area, string step)
        {
            var hint = OnboardingHint.From(phase, area, 1, true, true, false, "G");
            Assert.IsTrue(hint.Visible);
            StringAssert.StartsWith(step, hint.Title);
            if (phase == MissionFlowPhase.Hub || area == AreaProgressPhase.Purified)
                StringAssert.Contains("[G]", hint.Detail);
        }

        [Test]
        public void GuideNeverAdvertisesExtractionBeforeItIsAvailable()
        {
            var hint = OnboardingHint.From(MissionFlowPhase.InArea, AreaProgressPhase.Purified,
                1, false, true, false, "G");
            StringAssert.DoesNotContain("[G]", hint.Detail);
            StringAssert.DoesNotContain("최대 2개", hint.Detail);
        }

        [Test]
        public void GuideHidesUnderModalPromptOrAfterMissionEnds()
        {
            Assert.IsFalse(OnboardingHint.From(null, AreaProgressPhase.None, 0, false, true, false, "F").Visible);
            Assert.IsFalse(OnboardingHint.From(MissionFlowPhase.Hub, AreaProgressPhase.None, 0, false, false, false, "F").Visible);
            Assert.IsFalse(OnboardingHint.From(MissionFlowPhase.Hub, AreaProgressPhase.None, 0, false, true, true, "F").Visible);
            foreach (var ended in new[] { MissionFlowPhase.Failed, MissionFlowPhase.Extracted })
                Assert.IsFalse(OnboardingHint.From(ended, AreaProgressPhase.None, 1, false, true, false, "F").Visible);
        }

        [Test]
        public void MovementGuideUsesEffectiveCompositeBindings()
        {
            var table = new KeyBindingTable(new[]
            {
                new KeyBindingSlot("move", "Move", "이동 위", "2DVector", "2DVector", KeyBindingKind.CompositeHeader),
                new KeyBindingSlot("up", "Move", "이동 위", "<Keyboard>/w", "<Keyboard>/i", KeyBindingKind.Rebindable),
                new KeyBindingSlot("skill", "Skill1", "스킬", "<Keyboard>/q", "<Keyboard>/q", KeyBindingKind.Rebindable)
            });
            string line = OnboardingHint.MoveKeys(table);
            StringAssert.Contains("이동 위 I", line);
            StringAssert.DoesNotContain("2DVector", line);
            StringAssert.DoesNotContain("W", line);
            StringAssert.DoesNotContain("Q", line);
        }

        [Test]
        public void PoolTextChangesOnlyAtTheDisplayedRoundingBoundary()
        {
            Assert.IsTrue(HudSnapshot.SamePoolText(99.1f,100f,99.4f,100f));
            Assert.IsFalse(HudSnapshot.SamePoolText(99.49f,100f,99.51f,100f));
            Assert.IsFalse(HudSnapshot.SamePoolText(99f,100f,99f,101f));
            Assert.IsTrue(HudSnapshot.SamePoolText(float.NaN,0f,-1f,0f));
        }

        // --- pools ---------------------------------------------------------------------------

        [Test]
        public void APoolReadsAsItsFraction()
        {
            HudSnapshot snapshot = Vitals(75f, 100f, 30f, 120f);

            Assert.AreEqual(0.75f, snapshot.HealthFraction, 0.0001f);
            Assert.AreEqual(0.25f, snapshot.ManaFraction, 0.0001f);
        }

        [Test]
        public void AnEmptyMaximumReadsAsEmptyAndNotAsFull()
        {
            // The most misleading thing a HUD could show: a dead or unconfigured actor at 100%.
            HudSnapshot snapshot = Vitals(0f, 0f, 0f, 0f);

            Assert.AreEqual(0f, snapshot.HealthFraction);
            Assert.AreEqual(0f, snapshot.ManaFraction);
        }

        [Test]
        public void AFractionNeverLeavesItsBar()
        {
            Assert.AreEqual(1f, Vitals(500f, 100f, 0f, 1f).HealthFraction, 0.0001f);
            Assert.AreEqual(0f, Vitals(-20f, 100f, 0f, 1f).HealthFraction, 0.0001f);
            Assert.AreEqual(0f, Vitals(float.NaN, 100f, 0f, 1f).HealthFraction, 0.0001f);
        }

        [Test]
        public void APoolsLabelIsRounded()
        {
            Assert.AreEqual("75 / 100", HudSnapshot.Pool(74.6f, 100f));
            Assert.AreEqual("0 / 100", HudSnapshot.Pool(-3f, 100f));
        }

        // --- 보호막 ----------------------------------------------------------------------------

        [Test]
        public void OneShieldShowsItsAmountAndSeveralShowTheCount()
        {
            // The layer count is only worth the space when it tells the player something they
            // cannot already see, which is when there is more than one.
            var one = new HudSnapshot(
                1f, 1f, 1f, 1f, 40f, 1, default, default, default,
                false, string.Empty, 0, 0, false, string.Empty, 0f, 0f, 0f, 0f, false);
            var two = new HudSnapshot(
                1f, 1f, 1f, 1f, 75f, 2, default, default, default,
                false, string.Empty, 0, 0, false, string.Empty, 0f, 0f, 0f, 0f, false);

            Assert.AreEqual("40", one.ShieldLine);
            Assert.AreEqual("75 (2)", two.ShieldLine);
            Assert.IsTrue(one.HasShield);
        }

        [Test]
        public void NoShieldIsNotDrawn()
        {
            Assert.IsFalse(Vitals(1f, 1f, 1f, 1f).HasShield);
        }

        // --- skills --------------------------------------------------------------------------

        [Test]
        public void ASkillBarFillsBackUpAsItsCooldownRunsDown()
        {
            // The direction a player reads as "becoming usable". A bar that emptied would say
            // the opposite with the same numbers.
            var justCast = new HudSkillSlot(true, 300, 300);
            var halfway = new HudSkillSlot(true, 150, 300);
            var ready = new HudSkillSlot(true, 0, 300);

            Assert.AreEqual(0f, justCast.ReadyFraction, 0.0001f);
            Assert.AreEqual(0.5f, halfway.ReadyFraction, 0.0001f);
            Assert.AreEqual(1f, ready.ReadyFraction, 0.0001f);
            Assert.IsTrue(ready.IsReady);
            Assert.IsFalse(halfway.IsReady);
        }

        [Test]
        public void AnEmptySlotIsNeitherReadyNorFull()
        {
            var empty = new HudSkillSlot(false, 0, 0);

            Assert.IsFalse(empty.IsReady);
            Assert.AreEqual(0f, empty.ReadyFraction, 0.0001f, "an empty slot read as a ready one");
        }

        [Test]
        public void TheSecondsLeftRoundUpSoAlmostReadyStillReadsAsOne()
        {
            Assert.AreEqual(0, new HudSkillSlot(true, 0, 300).SecondsLeft);
            Assert.AreEqual(1, new HudSkillSlot(true, 1, 300).SecondsLeft);
            Assert.AreEqual(1, new HudSkillSlot(true, 60, 300).SecondsLeft);
            Assert.AreEqual(2, new HudSkillSlot(true, 61, 300).SecondsLeft);
        }

        [Test]
        public void ASkillWithNoStatedCooldownIsSimplyReady()
        {
            Assert.AreEqual(1f, new HudSkillSlot(true, 0, 0).ReadyFraction, 0.0001f);
        }

        // --- the area -------------------------------------------------------------------------

        [Test]
        public void TheObjectiveLineShowsTheTotalEvenAtZero()
        {
            var snapshot = new HudSnapshot(
                1f, 1f, 1f, 1f, 0f, 0, default, default, default,
                true, "Cpu", 0, 3, false, string.Empty, 0f, 0f, 0f, 0f, false);

            Assert.AreEqual("0 / 3", snapshot.ObjectiveLine);
            Assert.IsTrue(snapshot.InArea);
        }

        [Test]
        public void TheGaugesAreClampedAndTheBossFractionBehavesLikeAPool()
        {
            var snapshot = new HudSnapshot(
                1f, 1f, 1f, 1f, 0f, 0, default, default, default,
                true, "Hdd", 1, 3,
                true, "섹터 콜로서스", 250f, 500f,
                1.4f, -0.2f, true);

            Assert.AreEqual(0.5f, snapshot.BossHealthFraction, 0.0001f);
            Assert.AreEqual(1f, snapshot.PurificationProgress, 0.0001f);
            Assert.AreEqual(0f, snapshot.ExtractionProgress, 0.0001f);
            Assert.IsTrue(snapshot.ExtractionArmed);
        }

        [Test]
        public void ThereAreExactlyThreeSkillSlots()
        {
            // [확정] docs/03 section 6: 별도 3슬롯 액티브 스킬.
            Assert.AreEqual(3, HudSnapshot.SkillSlots);

            HudSnapshot snapshot = Vitals(1f, 1f, 1f, 1f);
            Assert.DoesNotThrow(() => snapshot.SkillAt(2));
            Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.SkillAt(3));
        }
    
        // --- the interaction prompt ------------------------------------------------------

        [Test]
        public void NothingInReachIsDrawnAsNothing()
        {
            Assert.IsFalse(HudPrompt.None.HasSubject);
            Assert.IsFalse(HudPrompt.None.IsDwell);
        }

        [Test]
        public void SomethingHeldCarriesItsProgressAndSomethingPressedDoesNot()
        {
            // The difference the player acts on: a thing you stand on shows how far along you
            // are, a thing you press does not pretend to.
            HudPrompt held = HudPrompt.Holding("정화 콘솔", "유지하여 정화", 0.4f);
            var pressed = new HudPrompt("의뢰 터미널", "F 키로 사용", true);

            Assert.IsTrue(held.IsDwell);
            Assert.AreEqual(0.4f, held.Progress, 0.0001f);
            Assert.IsFalse(pressed.IsDwell);
            Assert.IsTrue(pressed.Available);
        }

        [Test]
        public void AHeldPromptsProgressStaysInsideItsBar()
        {
            Assert.AreEqual(1f, HudPrompt.Holding("x", "y", 4f).Progress, 0.0001f);
            Assert.AreEqual(0f, HudPrompt.Holding("x", "y", -1f).Progress, 0.0001f);
        }

        [Test]
        public void AnUnavailablePromptStillNamesWhatItIs()
        {
            // A pillar the player walks up to and gets no answer from reads as a bug. It has
            // to say what it is and that it is not ready.
            HudPrompt pending = HudPrompt.Unavailable("스킬 장착 터미널", "미연결 · 스킬 풀 미확정");

            Assert.IsTrue(pending.HasSubject);
            Assert.IsFalse(pending.Available);
            Assert.IsNotEmpty(pending.Detail);
            Assert.IsFalse(pending.IsDwell);
        }
    
        // --- the 메인보드 row -------------------------------------------------------------

        [Test]
        public void ABoardRowNamesTheDifficultyAndTheEnvironment()
        {
            // docs/01 section 1: 현재 임무 위험도/환경 패널. Both halves, because the choice
            // [확정] docs/01 calls 입장 순서는 자유 is made on them.
            var clear = new HudBoardRow(
                AreaConditions.Clear(HardwareId.Gpu, HardwareDifficulty.Easy), purified: false);

            Assert.AreEqual(HardwareId.Gpu, clear.Hardware);
            StringAssert.Contains("Easy", clear.ConditionLine);
            StringAssert.Contains("Clear", clear.ConditionLine);
            Assert.IsTrue(clear.IsOpen);
        }

        [Test]
        public void AMutationRowCarriesItsLevel()
        {
            // The level is the whole difference between one 변이발생 area and another, so a
            // row that dropped it would make two different areas read identically.
            var mutated = new HudBoardRow(
                new AreaConditions(
                    HardwareId.Ram, HardwareDifficulty.Hard, EnvironmentKind.Mutation, 4),
                purified: false);

            StringAssert.Contains("Lv.4", mutated.ConditionLine);
        }

        [Test]
        public void APurifiedAreaIsShownDoneRatherThanHidden()
        {
            // [확정] docs/01 section 1 forbids 중복 정화, so a purified area cannot be entered
            // again - but hiding it would make the board look like the mission was rolled with
            // fewer choices than it was.
            var done = new HudBoardRow(
                AreaConditions.Clear(HardwareId.Ssd, HardwareDifficulty.Normal), purified: true);

            Assert.IsFalse(done.IsOpen);
            Assert.IsTrue(done.Purified);
            StringAssert.Contains("Ssd", done.ToString());
        }
    }
}
