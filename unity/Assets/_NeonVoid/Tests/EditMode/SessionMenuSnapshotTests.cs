using NeonVoid.Progression.Save;
using NeonVoid.UI;
using NUnit.Framework;

namespace NeonVoid.Tests
{
    public sealed class SessionMenuSnapshotTests
    {
        private static void Receipt(SaveDocument doc, string command, string id, int revision)
        {
            doc.receipts.Add(new SaveReceiptRecord
            {
                command=command, receiptId=id, revisionApplied=revision
            });
        }

        [Test]
        public void NoticeCountsPurifiedRunsWithoutSettlementNotAllocatedRuns()
        {
            var doc = SaveDocument.NewSlot("slot-1", "fixture");
            doc.runsStarted = 5;
            Receipt(doc, "AllocateRunId", "beginrun:unused", 2);
            Receipt(doc, "CleanseHardware", "cleanse:1:CPU", 3);
            Receipt(doc, "CleanseHardware", "cleanse:1:GPU", 4);
            Receipt(doc, "CleanseHardware", "cleanse:2:CPU", 5);
            Receipt(doc, "ExtractRun", "extract:2", 6);
            Receipt(doc, "CleanseHardware", "cleanse:3:RAM", 7);
            Receipt(doc, "RegisterDeath", "death:run3-actor1-death1", 8);
            Receipt(doc, "CleanseHardware", "cleanse:4:SSD", 9);
            int copies = doc.vaccine.copiesRemaining;
            int count = doc.receipts.Count;
            var menu = SessionMenuSnapshot.From(doc, SaveCommitReadiness.Committing,
                SlotBootstrapVerdict.Ready, "slot-1");
            Assert.AreEqual(2, SessionMenuSnapshot.CountUnsettledPurifiedRuns(doc));
            StringAssert.Contains("의뢰: 2개", menu.Notice);
            StringAssert.Contains("이전 의뢰를 복원하지 않습니다", menu.Notice);
            Assert.IsTrue(menu.CanEnter);
            Assert.AreEqual(copies, doc.vaccine.copiesRemaining);
            Assert.AreEqual(count, doc.receipts.Count);
            Receipt(doc, "ExtractRun", "extract:1", 10);
            Assert.AreEqual(1, SessionMenuSnapshot.CountUnsettledPurifiedRuns(doc));
        }

        [Test]
        public void OldGenerationsAndMalformedReceiptsAreNotTreatedAsCurrentRuns()
        {
            var doc = SaveDocument.NewSlot("slot-1", "fixture");
            doc.runsStarted = 4;
            doc.vaccine.generation = 2;
            Receipt(doc, "CleanseHardware", "cleanse:1:CPU", 2);
            Receipt(doc, "StartNextVaccine", "nextvaccine:after-g1", 3);
            Receipt(doc, "CleanseHardware", "cleanse:2:RAM", 4);
            Receipt(doc, "CleanseHardware", "cleanse:99:GPU", 5);
            Receipt(doc, "CleanseHardware", "cleanse:3:", 6);
            Receipt(doc, "Other", "cleanse:3:SSD", 7);
            Receipt(doc, "RegisterDeath", "death:run2-actor0-death1", 8);
            Receipt(doc, "ExtractRun", "extract:2:extra", 9);
            Assert.AreEqual(1, SessionMenuSnapshot.CountUnsettledPurifiedRuns(doc));
            Receipt(doc, "RegisterDeath", "death:run2-actor9-death1", 10);
            Assert.AreEqual(0, SessionMenuSnapshot.CountUnsettledPurifiedRuns(doc));
        }

        [Test]
        public void NoticeDoesNotOverrideHaltedOrDestroyedState()
        {
            var doc = SaveDocument.NewSlot("slot-1", "fixture");
            doc.runsStarted = 1;
            Receipt(doc, "CleanseHardware", "cleanse:1:CPU", 2);
            var halted = SessionMenuSnapshot.From(doc, SaveCommitReadiness.Halted,
                SlotBootstrapVerdict.Halted, "slot-1");
            Assert.IsFalse(halted.CanEnter);
            StringAssert.DoesNotContain("의뢰: 1개", halted.Notice);
            doc.vaccine.alive = false;
            Assert.AreEqual(0, SessionMenuSnapshot.CountUnsettledPurifiedRuns(doc));
            Assert.IsFalse(SessionMenuSnapshot.From(doc, SaveCommitReadiness.Committing,
                SlotBootstrapVerdict.AwaitingNextVaccine, "slot-1").CanEnter);
        }

        [Test]
        public void LastCloneIsNotFinalDestruction()
        {
            var doc=new SaveDocument();
            doc.vaccine=new VaccineSaveState {alive=true,copiesRemaining=0,deathCount=3,permanentLevel=7};
            var menu=SessionMenuSnapshot.From(doc,SaveCommitReadiness.Committing,SlotBootstrapVerdict.Ready,"slot-1");
            Assert.IsTrue(menu.CanEnter);
            StringAssert.Contains("마지막 기회",menu.Clones);
            StringAssert.Contains("Lv.7",menu.Growth);
            doc.vaccine.alive=false;
            var dead=SessionMenuSnapshot.From(doc,SaveCommitReadiness.Committing,SlotBootstrapVerdict.AwaitingNextVaccine,"slot-1");
            Assert.IsFalse(dead.CanEnter);
            StringAssert.Contains("최종 파기",dead.Identity);
        }

        [Test]
        public void HaltedAndUnavailableCannotEnterEvenWithAnOldSnapshot()
        {
            var doc=new SaveDocument {vaccine=new VaccineSaveState()};
            foreach(var state in new[]{SaveCommitReadiness.Halted,SaveCommitReadiness.Unavailable})
                Assert.IsFalse(SessionMenuSnapshot.From(doc,state,SlotBootstrapVerdict.Ready,"slot-1").CanEnter);
        }

        [Test]
        public void SandboxIsExplicitAndNoStoreShowsNoInventedCloneCount()
        {
            var doc=new SaveDocument {vaccine=new VaccineSaveState()};
            var sandbox=SessionMenuSnapshot.From(doc,SaveCommitReadiness.Sandbox,SlotBootstrapVerdict.CreatedSlot,"slot-1");
            Assert.IsTrue(sandbox.CanEnter);
            StringAssert.Contains("샌드박스",sandbox.SaveLabel);
            StringAssert.Contains("새 백신",sandbox.EnterLabel);
            var off=SessionMenuSnapshot.From(null,SaveCommitReadiness.SwitchedOff,SlotBootstrapVerdict.NotConnected,null);
            Assert.IsTrue(off.CanEnter);
            Assert.AreEqual("복제 —",off.Clones);
        }
    }
}
