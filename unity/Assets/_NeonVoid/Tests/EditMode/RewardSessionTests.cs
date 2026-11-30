using System.Collections.Generic;
using NeonVoid.Core;
using NeonVoid.Plugins;
using NUnit.Framework;

namespace NeonVoid.Tests
{
    /// <summary>
    /// The 보상 화면 as a thing a player acts on: three rerolls a mission, one card taken, and
    /// what happens when the loadout says no.
    /// <para>
    /// The distribution is held in <c>RewardRollTests</c>. This is the session on top of it.
    /// </para>
    /// </summary>
    public sealed class RewardSessionTests
    {
        private const uint Seed = 20_261_122u;
        private const long Run = 1L;

        private static RewardConditions Normal(int purified = 1) =>
            new RewardConditions(RewardDifficulty.Normal, purified, 0);

        private static RewardSession Session(out PluginLoadout loadout)
        {
            loadout = new PluginLoadout();
            return new RewardSession(RewardRoller.Approved(), loadout);
        }

        // --- opening and closing ---------------------------------------------------------------

        [Test]
        public void NothingIsOpenUntilAnAreaIsPurified()
        {
            RewardSession session = Session(out _);

            Assert.IsFalse(session.IsOpen);
            Assert.IsNull(session.Screen);
        }

        [Test]
        public void OpeningDealsThreeSlots()
        {
            RewardSession session = Session(out _);
            RewardScreen screen = session.Open(Run, Normal(), Seed);

            Assert.IsTrue(session.IsOpen);
            Assert.AreEqual(DesignConstants.RewardCardSlots, screen.Cards.Count);
            Assert.AreEqual(1, session.ScreensThisMission);
        }

        [Test]
        public void TakingACardClosesTheScreenAndGrantsIt()
        {
            RewardSession session = Session(out PluginLoadout loadout);
            RewardScreen screen = session.Open(Run, Normal(), Seed);
            string taken = screen.Cards[0].Definition.ProposalId;

            RewardResult result = session.Pick(0);

            Assert.IsTrue(result.Ok, result.Detail);
            Assert.IsFalse(session.IsOpen, "the screen stayed open after a pick");
            Assert.IsTrue(loadout.Carries(taken), "the card never reached the loadout");
            Assert.AreEqual(1, loadout.Count);
        }

        [Test]
        public void OnlyOneCardOfThreeIsTaken()
        {
            RewardSession session = Session(out PluginLoadout loadout);
            session.Open(Run, Normal(), Seed);

            Assert.IsTrue(session.Pick(1).Ok);
            Assert.AreEqual(1, loadout.Count, "more than one card was granted");
        }

        [Test]
        public void PickingWithNothingOpenIsRefused()
        {
            RewardSession session = Session(out _);
            RewardResult result = session.Pick(0);

            Assert.AreEqual(RewardVerdict.NoScreenOpen, result.Verdict);
            Assert.IsNotEmpty(result.Detail);
        }

        [Test]
        public void PickingASlotThatIsNotThereIsRefused()
        {
            RewardSession session = Session(out _);
            session.Open(Run, Normal(), Seed);

            Assert.AreEqual(RewardVerdict.NoSuchSlot, session.Pick(-1).Verdict);
            Assert.AreEqual(RewardVerdict.NoSuchSlot, session.Pick(3).Verdict);
            Assert.IsTrue(session.IsOpen, "a refused pick closed the screen");
        }

        [Test]
        public void ARefusedGrantLeavesTheScreenOpen()
        {
            // The player must not lose the reward and the other two choices at once because the
            // loadout said no to one of them.
            var loadout = new PluginLoadout();
            var session = new RewardSession(RewardRoller.Approved(), loadout);
            RewardScreen screen = session.Open(Run, Normal(), Seed);

            // Maxed after dealing: a stale offer must refuse without mutating or closing.
            var card = screen.Cards[0].Definition;
            loadout.TryGrant(card, out _);
            for (int i = 1; i < PluginLevels.MaxLevelFor(card.ProposalId); i++)
                loadout.TryGrant(card, out _);

            RewardResult result = session.Pick(0);

            Assert.AreEqual(RewardVerdict.LoadoutRefused, result.Verdict);
            Assert.IsTrue(session.IsOpen, "a refused grant threw the screen away");
            Assert.IsNotEmpty(session.LastRefusal);
        }

        [Test]
        public void TakingAnUpgradeClosesScreenExactlyOnce()
        {
            RewardSession session=Session(out PluginLoadout loadout);
            RewardScreen screen=session.Open(Run,Normal(),Seed);
            var card=screen.Cards[0].Definition;
            loadout.TryGrant(card,out _);
            int before=loadout.LevelOf(card.ProposalId);
            Assert.IsTrue(session.Pick(0).Ok);
            Assert.IsFalse(session.IsOpen);
            Assert.AreEqual(before+1,loadout.LevelOf(card.ProposalId));
            Assert.AreEqual(RewardVerdict.NoScreenOpen,session.Pick(0).Verdict);
            Assert.AreEqual(before+1,loadout.LevelOf(card.ProposalId));
        }

        [Test]
        public void RandomPatchRewardRollsOnceAndPreviewUsesCarriedStats()
        {
            var card=PluginCatalog.RandomPatch();
            var roller=new RewardRoller(new[]{card},RewardRollTable.Approved());
            var loadout=new PluginLoadout();
            var session=new RewardSession(roller,loadout);
            var offered=session.Open(Run,Normal(),Seed).Cards[0];
            var preview=RewardCardPreview.For(offered,loadout);
            Assert.IsFalse(preview.Owned);
            Assert.AreEqual(3,preview.Next.Passive.RandomStatCount);
            Assert.IsTrue(session.Pick(0).Ok);
            var owned=loadout.At(0);
            Assert.AreEqual(0,owned.Passive.RandomStatCount);
            Assert.AreEqual(3,owned.Passive.StatModifiers.Length);
            var next=session.Open(Run,Normal(),Seed).Cards[0];
            var upgrade=RewardCardPreview.For(next,loadout);
            Assert.IsTrue(upgrade.Owned);
            Assert.AreEqual(2,upgrade.Next.Level);
            for(int i=0;i<3;i++)
            {
                Assert.AreEqual(owned.Passive.StatModifiers[i].Stat,upgrade.Next.Passive.StatModifiers[i].Stat);
                Assert.AreEqual(owned.Passive.StatModifiers[i].FractionOfBase*1.5f,
                    upgrade.Next.Passive.StatModifiers[i].FractionOfBase,0.0001f);
            }
            Assert.AreEqual(1,loadout.LevelOf(card.ProposalId),"preview mutated the loadout");
            Assert.IsTrue(session.Pick(0).Ok);
            Assert.AreEqual(2,loadout.LevelOf(card.ProposalId));
        }

        [Test]
        public void SuppressedMaxedCardDoesNotReturnToRewardPool()
        {
            var card=PluginCatalog.Lightweight();
            var loadout=new PluginLoadout();
            for(int i=0;i<PluginLevels.MaxLevelFor(card.ProposalId);i++)
                loadout.TryGrant(card,out _);
            Assert.IsTrue(loadout.Suppress(card.ProposalId));
            var session=new RewardSession(new RewardRoller(new[]{card},RewardRollTable.Approved()),loadout);
            Assert.AreEqual(0,session.Open(Run,Normal(),Seed).Offered);
        }

        [Test]
        public void ASessionWithNoLoadoutRefusesInsteadOfSwallowingTheCard()
        {
            // Found by playing it: the director was built before the component that owns the
            // loadout, captured null, and then every pick closed the screen and granted
            // nothing. The player watched the reward go and got nothing.
            var session = new RewardSession(RewardRoller.Approved(), (PluginLoadout)null);
            session.Open(Run, Normal(), Seed);

            RewardResult result = session.Pick(0);

            Assert.AreEqual(RewardVerdict.LoadoutRefused, result.Verdict);
            Assert.IsTrue(session.IsOpen, "the screen closed over a card nobody received");
            Assert.IsNotEmpty(session.LastRefusal);
        }

        [Test]
        public void TheLoadoutIsAskedForEachTimeRatherThanHeld()
        {
            // A new vaccine replaces the loadout, and a session holding the old one would grant
            // into something nobody is carrying.
            PluginLoadout current = null;
            var session = new RewardSession(RewardRoller.Approved(), () => current);
            session.Open(Run, Normal(), Seed);

            Assert.AreEqual(RewardVerdict.LoadoutRefused, session.Pick(0).Verdict);

            current = new PluginLoadout();
            Assert.IsTrue(session.Pick(0).Ok, session.LastRefusal);
            Assert.AreEqual(1, current.Count);
        }

        [Test]
        public void DismissingTakesNothing()
        {
            RewardSession session = Session(out PluginLoadout loadout);
            session.Open(Run, Normal(), Seed);

            session.Dismiss();

            Assert.IsFalse(session.IsOpen);
            Assert.AreEqual(0, loadout.Count);
        }

        // --- 리롤 --------------------------------------------------------------------------------

        [Test]
        public void EarnedRewardsQueueWithoutReplacingAndDealOnlyWhenVisible()
        {
            var session = Session(out var loadout);
            session.Enqueue(Run, Normal(), Seed, 2);
            var first = session.Screen;
            session.Enqueue(Run, Normal(), Seed, 3);
            session.Enqueue(Run, Normal(), Seed);
            Assert.AreSame(first, session.Screen);
            Assert.AreEqual(2, session.RewardLevel);
            Assert.AreEqual(2, session.PendingCount);
            Assert.AreEqual(1, session.ScreensThisMission);
            Assert.IsFalse(session.Pick(-1).Ok);
            Assert.AreSame(first, session.Screen);
            Assert.IsTrue(session.Pick(0).Ok);
            Assert.Greater(loadout.Count, 0);
            Assert.AreEqual(3, session.RewardLevel);
            Assert.AreEqual(1, session.PendingCount);
            Assert.AreEqual(2, session.ScreensThisMission);
            session.Dismiss();
            Assert.AreEqual(0, session.RewardLevel);
            Assert.IsTrue(session.IsOpen);
            Assert.AreEqual(3, session.ScreensThisMission);
            session.Dismiss();
            Assert.IsFalse(session.IsOpen);
            Assert.AreEqual(0, session.PendingCount);
        }

        [Test]
        public void StaleOfferCannotPickOrRerollTheNextQueuedReward()
        {
            var session = Session(out var loadout);
            session.Enqueue(Run, Normal(), Seed, 2);
            session.Enqueue(Run, Normal(), Seed, 3);
            long previous = session.OfferRevision;
            Assert.IsTrue(session.Pick(0, previous).Ok);
            var next = session.Screen;
            int count = loadout.Count;
            int rerolls = session.RerollsLeft;
            Assert.AreEqual(RewardVerdict.StaleOffer, session.Pick(0, previous).Verdict);
            Assert.AreEqual(RewardVerdict.StaleOffer, session.Reroll(0, previous).Verdict);
            Assert.AreSame(next, session.Screen);
            Assert.AreEqual(3, session.RewardLevel);
            Assert.AreEqual(count, loadout.Count);
            Assert.AreEqual(rerolls, session.RerollsLeft);
            Assert.IsTrue(session.Pick(0, session.OfferRevision).Ok);
            Assert.IsFalse(session.IsOpen);
        }

        [Test]
        public void RerollInvalidatesOldOfferEvenWhenScreenObjectIsUnchanged()
        {
            var session = Session(out var loadout);
            var screen = session.Open(Run, Normal(), Seed);
            long before = session.OfferRevision;
            Assert.IsTrue(session.Reroll(0, before).Ok);
            Assert.AreSame(screen, session.Screen);
            Assert.AreNotEqual(before, session.OfferRevision);
            Assert.AreEqual(RewardVerdict.StaleOffer, session.Pick(0, before).Verdict);
            Assert.AreEqual(RewardVerdict.StaleOffer, session.Reroll(0, before).Verdict);
            Assert.AreEqual(0, loadout.Count);
            Assert.AreEqual(DesignConstants.InitialRewardRerolls - 1, session.RerollsLeft);
            session.BeginMission();
            session.Open(Run + 1, Normal(), Seed);
            Assert.AreEqual(RewardVerdict.StaleOffer, session.Pick(0, before).Verdict);
        }

        [Test]
        public void ReentrantGrantCannotConsumeAnotherCardOrReroll()
        {
            var loadout = new PluginLoadout();
            RewardSession session = null;
            int calls = 0;
            PluginGrantVerdict Grant(in PluginDefinition card, DeterministicRng rng, out string reason)
            {
                calls++;
                Assert.AreEqual(RewardVerdict.GrantInProgress, session.Pick(0).Verdict);
                Assert.AreEqual(RewardVerdict.GrantInProgress, session.Reroll(0).Verdict);
                session.Dismiss();
                return loadout.TryGrant(card, rng, out reason);
            }
            session = RewardSession.Approved(() => loadout, Grant);
            session.Enqueue(Run, Normal(), Seed, 2);
            session.Enqueue(Run, Normal(), Seed, 3);
            Assert.IsTrue(session.Pick(0).Ok);
            Assert.AreEqual(1, calls);
            Assert.AreEqual(3, session.RewardLevel);
            Assert.AreEqual(DesignConstants.InitialRewardRerolls, session.RerollsLeft);
        }

        [Test]
        public void GrantReturningAfterMissionChangeDoesNotDismissNewReward()
        {
            var loadout = new PluginLoadout();
            RewardSession session = null;
            PluginGrantVerdict Grant(in PluginDefinition card, DeterministicRng rng, out string reason)
            {
                var result = loadout.TryGrant(card, rng, out reason);
                session.BeginMission();
                session.Enqueue(Run + 1, Normal(), Seed, 2);
                return result;
            }
            session = RewardSession.Approved(() => loadout, Grant);
            session.Enqueue(Run, Normal(), Seed, 2);
            Assert.IsTrue(session.Pick(0).Ok);
            Assert.IsTrue(session.IsOpen);
            Assert.AreEqual(1, session.ScreensThisMission);
            Assert.AreEqual(2, session.RewardLevel);
        }

        [Test]
        public void EndingMissionDiscardsAllQueuedRewardsWithoutDealingThem()
        {
            var session = Session(out var loadout);
            session.Enqueue(Run, Normal(), Seed, 2);
            session.Enqueue(Run, Normal(), Seed, 3);
            session.ClearOutstanding();
            Assert.IsFalse(session.IsOpen);
            Assert.AreEqual(0, session.PendingCount);
            Assert.AreEqual(1, session.ScreensThisMission);
            Assert.IsFalse(session.Pick(0).Ok);
            Assert.AreEqual(0, loadout.Count);
            session.BeginMission();
            Assert.AreEqual(0, session.ScreensThisMission);
            Assert.AreEqual(0, session.RewardLevel);
        }

        [Test]
        public void AMissionGivesThreeRerolls()
        {
            // [확정] docs/03 section 3 item 4.
            RewardSession session = Session(out _);

            Assert.AreEqual(DesignConstants.InitialRewardRerolls, session.RerollsLeft);
            Assert.AreEqual(3, session.RerollsLeft, "the constant moved away from docs/03");
        }

        [Test]
        public void EventRerollsAreOncePerHardwareAndResetWithTheMission()
        {
            RewardSession session = Session(out _);
            Assert.IsTrue(session.TryGrantEventReroll(NeonVoid.Missions.HardwareId.Cpu));
            Assert.AreEqual(4, session.RerollsLeft);
            Assert.AreEqual(4, session.TotalRerollsGranted);
            Assert.AreEqual(0, session.ScreensThisMission);
            Assert.IsFalse(session.TryGrantEventReroll(NeonVoid.Missions.HardwareId.Cpu));
            Assert.IsFalse(session.TryGrantEventReroll(NeonVoid.Missions.HardwareId.None));
            session.Open(Run, Normal(), Seed);
            Assert.IsFalse(session.TryGrantEventReroll(NeonVoid.Missions.HardwareId.Gpu));
            Assert.IsTrue(session.Reroll(0).Ok);
            Assert.AreEqual(3, session.RerollsLeft);
            session.Dismiss();
            Assert.IsTrue(session.TryGrantEventReroll(NeonVoid.Missions.HardwareId.Gpu));
            Assert.AreEqual(4, session.RerollsLeft);
            Assert.AreEqual(5, session.TotalRerollsGranted);
            session.BeginMission();
            Assert.AreEqual(3, session.TotalRerollsGranted);
            Assert.AreEqual(3, session.RerollsLeft);
            Assert.IsTrue(session.TryGrantEventReroll(NeonVoid.Missions.HardwareId.Cpu));
        }

        [Test]
        public void ARerollSpendsOneAndChangesOnlyItsSlot()
        {
            RewardSession session = Session(out _);
            RewardScreen screen = session.Open(Run, Normal(), Seed);

            string second = screen.Cards[1].ToString();
            string third = screen.Cards[2].ToString();

            Assert.IsTrue(session.Reroll(0).Ok);

            Assert.AreEqual(2, session.RerollsLeft);
            Assert.AreEqual(second, screen.Cards[1].ToString(), "슬롯 2가 같이 바뀌었다");
            Assert.AreEqual(third, screen.Cards[2].ToString(), "슬롯 3이 같이 바뀌었다");
        }

        [Test]
        public void TheRerollsRunOut()
        {
            RewardSession session = Session(out _);
            session.Open(Run, Normal(), Seed);

            for (int i = 0; i < DesignConstants.InitialRewardRerolls; ++i)
                Assert.IsTrue(session.Reroll(0).Ok, $"reroll {i} was refused");

            RewardResult spent = session.Reroll(0);
            Assert.AreEqual(RewardVerdict.NoRerollsLeft, spent.Verdict);
            Assert.AreEqual(0, session.RerollsLeft);
        }

        [Test]
        public void TheRerollsAreSharedAcrossAMissionsScreens()
        {
            // [확정] docs/03 section 3 item 4: 의뢰당 3회, not per screen. A player who purifies
            // three areas spends the same three across all of them.
            RewardSession session = Session(out _);

            session.Open(Run, Normal(1), Seed);
            Assert.IsTrue(session.Reroll(0).Ok);
            Assert.IsTrue(session.Reroll(1).Ok);
            session.Dismiss();

            session.Open(Run, Normal(2), Seed);
            Assert.AreEqual(1, session.RerollsLeft, "the second screen refilled the rerolls");

            Assert.IsTrue(session.Reroll(0).Ok);
            Assert.AreEqual(RewardVerdict.NoRerollsLeft, session.Reroll(1).Verdict);
        }

        [Test]
        public void ANewMissionRefillsThem()
        {
            RewardSession session = Session(out _);
            session.Open(Run, Normal(), Seed);
            session.Reroll(0);
            session.Reroll(0);

            session.BeginMission();

            Assert.AreEqual(DesignConstants.InitialRewardRerolls, session.RerollsLeft);
            Assert.AreEqual(0, session.ScreensThisMission);
            Assert.IsFalse(session.IsOpen, "a new mission began with the last one's screen up");
        }

        // --- 중복 ---------------------------------------------------------------------------------

        [Test]
        public void ACardAtItsCeilingIsNotOffered()
        {
            // [확정] D-007 names 미보유 후보 and [확정] docs/03 3절 6항 narrows which those are:
            // 현재 최대로 강화된 플러그인은 후보에서 제거. A card the player owns but can still
            // raise stays in the pool, because taking it again is how it goes up - so what this
            // holds is that a card at its ceiling never comes back. Offering something already is a slot the
            // player cannot use.
            var loadout = new PluginLoadout();
            var session = new RewardSession(RewardRoller.Approved(), loadout);

            // Take a card from each of several screens, then check it never comes back.
            var taken = new HashSet<string>();
            for (int screen = 0; screen < 8; ++screen)
            {
                RewardScreen dealt = session.Open(Run, Normal(screen), Seed);
                for (int i = 0; i < dealt.Cards.Count; ++i)
                {
                    if (dealt.Cards[i].IsEmpty)
                        continue;

                    string offered = dealt.Cards[i].Definition.ProposalId;
                    Assert.IsFalse(
                        loadout.IsAtMaxLevel(offered),
                        $"{offered} was offered after reaching its ceiling");
                }

                if (session.Pick(0).Ok)
                    taken.Add(dealt.Cards[0].Definition.ProposalId);
                else
                    session.Dismiss();
            }

            Assert.Greater(taken.Count, 1, "nothing was ever taken, so this proves nothing");
        }

        // --- the words on the card -------------------------------------------------------------

        [Test]
        public void EveryCardTheGameCanDealHasWordsForIt()
        {
            // A reward screen showing "G10" is unreadable. Every card in the pool needs a name
            // and a line of what it does.
            IReadOnlyList<PluginDefinition> all = PluginCatalog.All();

            for (int i = 0; i < all.Count; ++i)
            {
                Assert.IsTrue(
                    PluginCardTexts.Knows(all[i].ProposalId),
                    $"{all[i].ProposalId} has no name on the 보상 화면");

                PluginCardText text = PluginCardTexts.For(all[i].ProposalId);
                Assert.IsNotEmpty(text.Name, all[i].ProposalId);
                Assert.IsNotEmpty(text.Effect, all[i].ProposalId);
            }
        }

        [Test]
        public void TheTextTableCoversAllTwentySevenOfTheDocumentsCards()
        {
            // [확정] docs/03: 일반 17 + 레어 7 + 전설 3. Four of them are not written in code
            // yet, and the words for them are here so adding the card is adding the card.
            Assert.AreEqual(27, PluginCardTexts.Count);
        }

        [Test]
        public void ACardWithNoEntryReadsAsItsIdRatherThanAsNothing()
        {
            PluginCardText unknown = PluginCardTexts.For("Z99");

            Assert.AreEqual("Z99", unknown.Name);
            Assert.IsFalse(PluginCardTexts.Knows("Z99"));
        }

        [Test]
        public void EveryGradeHasALabel()
        {
            foreach (PluginRarity rarity in System.Enum.GetValues(typeof(PluginRarity)))
                Assert.IsNotEmpty(PluginCardTexts.LabelOf(rarity), rarity.ToString());
        }
    }
}
