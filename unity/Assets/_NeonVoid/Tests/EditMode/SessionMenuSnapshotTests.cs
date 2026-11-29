using NeonVoid.Progression.Save;
using NeonVoid.UI;
using NUnit.Framework;

namespace NeonVoid.Tests
{
    public sealed class SessionMenuSnapshotTests
    {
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
