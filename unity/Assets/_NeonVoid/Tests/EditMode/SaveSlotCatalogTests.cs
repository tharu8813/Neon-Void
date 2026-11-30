using System.Linq;
using NeonVoid.Presentation;
using NeonVoid.Progression.Save;
using NeonVoid.UI;
using NUnit.Framework;
using UnityEngine;

namespace NeonVoid.Tests
{
    /// <summary>
    /// The title screen's save-file list: what each slot reads as, that looking at it writes
    /// nothing, and that the choice reaches the loop scene's save director.
    /// </summary>
    public sealed class SaveSlotCatalogTests
    {
        private const string Root = "/tmp/neonvoid-slot-tests";

        private FakeSaveFileSystem _files;

        [SetUp]
        public void SetUp()
        {
            _files = new FakeSaveFileSystem();
            SaveSlotSelection.Clear();
        }

        [TearDown]
        public void TearDown() => SaveSlotSelection.Clear();

        private SaveStore Created(string slot)
        {
            var store = new SaveStore(_files, SaveSlotLayout.Under(Root, slot));
            store.Open();
            Assert.That(store.CreateSlot("vaccine-" + slot, "create:" + slot).Acknowledged, Is.True);
            return store;
        }

        [Test]
        public void ThreeSlotsAreOfferedAndNumberedFromOne()
        {
            Assert.That(SaveSlotCatalog.SlotIds, Is.EqualTo(new[] { "slot-1", "slot-2", "slot-3" }));
            Assert.That(SaveSlotCatalog.NumberOf("slot-3"), Is.EqualTo(3));
            Assert.That(SaveSlotCatalog.NumberOf("slot-9"), Is.EqualTo(0));
        }

        [Test]
        public void AnUntouchedSlotIsEmptyAndStartsANewGame()
        {
            SaveSlotPeek peek = SaveSlotCatalog.Peek(_files, Root, "slot-2");
            SaveSlotCard card = SaveSlotCard.From(peek);

            Assert.That(peek.State, Is.EqualTo(SaveSlotPeekState.Empty));
            Assert.That(card.CanStart, Is.True);
            Assert.That(card.Action, Is.EqualTo("새 게임"));
            Assert.That(card.Header, Is.EqualTo("FILE 2"));
        }

        [Test]
        public void PeekingWritesNothingNotEvenADirectory()
        {
            Created("slot-1");
            int writes = _files.WriteCount;
            string[] before = _files.Paths.OrderBy(p => p).ToArray();

            foreach (string slot in SaveSlotCatalog.SlotIds)
                SaveSlotCatalog.Peek(_files, Root, slot);

            Assert.That(_files.WriteCount, Is.EqualTo(writes));
            Assert.That(_files.Paths.OrderBy(p => p).ToArray(), Is.EqualTo(before));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DeletingOneSlotRemovesItsBackupAndLeavesTheOtherSlot(bool damagedSnapshot)
        {
            SaveSlotLayout deleted = Created("slot-1").Layout;
            SaveSlotLayout kept = Created("slot-2").Layout;
            string keptSnapshot = _files.Peek(kept.SnapshotPath);
            _files.Plant(deleted.BackupPath, _files.Peek(deleted.SnapshotPath));
            _files.Plant(deleted.TempPath, "unfinished write");
            if (damagedSnapshot) _files.BreakChecksum(deleted.SnapshotPath);

            SaveSlotCatalog.Delete(_files, Root, "slot-1");

            Assert.That(SaveSlotCatalog.Peek(_files, Root, "slot-1").State, Is.EqualTo(SaveSlotPeekState.Empty));
            Assert.That(_files.Exists(deleted.BackupPath), Is.False);
            Assert.That(_files.Exists(deleted.TempPath), Is.False);
            Assert.That(_files.Peek(kept.SnapshotPath), Is.EqualTo(keptSnapshot));
            Assert.Throws<System.ArgumentException>(() => SaveSlotCatalog.Delete(_files, Root, "../slot-2"));
        }

        [Test]
        public void AbandonedTempOnlyCanBeDeletedWithoutBlockingNewGame()
        {
            var layout = SaveSlotLayout.Under(Root, "slot-1");
            _files.Plant(layout.TempPath, "abandoned write");
            var peek = SaveSlotCatalog.Peek(_files, Root, "slot-1");
            Assert.That(peek.State, Is.EqualTo(SaveSlotPeekState.Empty));
            Assert.That(peek.CanStart, Is.True);
            Assert.That(peek.CanDelete, Is.True);
            SaveSlotCatalog.Delete(_files, Root, "slot-1");
            Assert.That(SaveSlotCatalog.Peek(_files, Root, "slot-1").CanDelete, Is.False);
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void FailedRemovalOfBadCopyPreservesRecoverableCopyAndCanRetry(bool damagedSnapshot, bool silent)
        {
            var layout = Created("slot-1").Layout;
            _files.Plant(layout.BackupPath, _files.Peek(layout.SnapshotPath));
            if (damagedSnapshot) _files.BreakChecksum(layout.SnapshotPath);
            string bad = damagedSnapshot ? layout.SnapshotPath : layout.BackupPath;
            string good = damagedSnapshot ? layout.BackupPath : layout.SnapshotPath;
            string original = _files.Peek(good);
            var faults = silent ? _files.DeleteIgnored : _files.DeleteDenied;
            faults.Add(bad);
            Assert.Throws<SaveIoException>(() => SaveSlotCatalog.Delete(_files, Root, "slot-1"));
            Assert.That(_files.Peek(good), Is.EqualTo(original));
            Assert.That(SaveSlotCatalog.Peek(_files, Root, "slot-1").CanStart, Is.True);
            faults.Clear();
            SaveSlotCatalog.Delete(_files, Root, "slot-1");
            Assert.That(SaveSlotCatalog.Peek(_files, Root, "slot-1").CanDelete, Is.False);
        }

        [Test]
        public void UnreadableSlotCanBeDeletedExplicitly()
        {
            var layout = SaveSlotLayout.Under(Root, "slot-1");
            _files.Plant(layout.SnapshotPath, "not JSON");
            var peek = SaveSlotCatalog.Peek(_files, Root, "slot-1");
            Assert.That(peek.CanStart, Is.False);
            Assert.That(peek.CanDelete, Is.True);
            SaveSlotCatalog.Delete(_files, Root, "slot-1");
            Assert.That(SaveSlotCatalog.Peek(_files, Root, "slot-1").State, Is.EqualTo(SaveSlotPeekState.Empty));
        }

        [Test]
        public void ACreatedSlotShowsItsVaccineAndContinues()
        {
            SaveStore store = Created("slot-1");
            store.Snapshot.vaccine.permanentLevel = 7;
            store.Snapshot.vaccine.unusedStatPoints = 2;
            _files.PersistFixture(store);

            SaveSlotPeek peek = SaveSlotCatalog.Peek(_files, Root, "slot-1");
            SaveSlotCard card = SaveSlotCard.From(peek);

            Assert.That(peek.State, Is.EqualTo(SaveSlotPeekState.Ready));
            Assert.That(card.Title, Does.Contain("세대 1"));
            Assert.That(card.Line1, Does.Contain("Lv.7"));
            Assert.That(card.Line2, Does.Contain($"복제 {VaccineSaveState.DesignStartingCopies}"));
            Assert.That(card.Action, Is.EqualTo("이어하기"));
        }

        [Test]
        public void AFinallyDestroyedVaccineIsShownAsSuchAndHandedToTheBootstrap()
        {
            SaveStore store = Created("slot-3");
            VaccineSaveState v = store.Snapshot.vaccine;
            v.alive = false;
            v.copiesRemaining = 0;
            v.deathCount = VaccineSaveState.DesignDeathsBeforeFinalDestruction;
            _files.PersistFixture(store);

            SaveSlotCard card = SaveSlotCard.From(SaveSlotCatalog.Peek(_files, Root, "slot-3"));

            Assert.That(card.State, Is.EqualTo(SaveSlotPeekState.Destroyed));
            Assert.That(card.Title, Does.Contain("최종 파기"));
            Assert.That(card.Action, Is.EqualTo("다음 세대로 시작"));
        }

        [Test]
        public void ADamagedSnapshotWithAGoodBackupShowsTheBackup()
        {
            SaveStore store = Created("slot-1");
            SaveSlotLayout layout = store.Layout;
            _files.Plant(layout.BackupPath, _files.Peek(layout.SnapshotPath));
            _files.BreakChecksum(layout.SnapshotPath);

            SaveSlotPeek peek = SaveSlotCatalog.Peek(_files, Root, "slot-1");

            Assert.That(peek.State, Is.EqualTo(SaveSlotPeekState.NeedsRecovery));
            Assert.That(peek.Document, Is.Not.Null);
            Assert.That(SaveSlotCard.From(peek).CanStart, Is.True);
        }

        [Test]
        public void AFutureSchemaIsRefusedAndTheBackupIsNotConsulted()
        {
            SaveStore store = Created("slot-1");
            SaveSlotLayout layout = store.Layout;
            _files.Plant(layout.BackupPath, _files.Peek(layout.SnapshotPath));
            _files.Rewrite(layout.SnapshotPath,
                $"\"schemaVersion\":{SaveDocument.CurrentSchemaVersion}",
                $"\"schemaVersion\":{SaveDocument.CurrentSchemaVersion + 1}");

            SaveSlotPeek peek = SaveSlotCatalog.Peek(_files, Root, "slot-1");

            Assert.That(peek.State, Is.EqualTo(SaveSlotPeekState.Unreadable));
            Assert.That(peek.CanStart, Is.False);
            Assert.That(SaveSlotCard.From(peek).CanStart, Is.False);
        }

        [Test]
        public void AFileCopiedFromAnotherSlotIsNotShownAsThisOne()
        {
            SaveStore store = Created("slot-1");
            _files.Plant(SaveSlotLayout.Under(Root, "slot-2").SnapshotPath, _files.Peek(store.Layout.SnapshotPath));

            Assert.That(SaveSlotCatalog.Peek(_files, Root, "slot-2").State, Is.EqualTo(SaveSlotPeekState.Unreadable));
        }

        [Test]
        public void TheShippedTitleSceneKeepsItsPanelAndStyle()
        {
            // The first generated title serialized both as null (loaded before NewScene), and
            // the scene opened to a blank screen with no error.
            string path = System.IO.Path.Combine(Application.dataPath, "_NeonVoid", "Scenes", "Title.unity");
            string text = System.IO.File.ReadAllText(path);
            StringAssert.DoesNotContain("m_PanelSettings: {fileID: 0}", text);
            StringAssert.DoesNotContain("styleSheet: {fileID: 0}", text);
        }

        [Test]
        public void TheSelectionOnlyAcceptsOfferedSlots()
        {
            Assert.That(SaveSlotSelection.HasChoice, Is.False);
            SaveSlotSelection.Choose("slot-2");
            Assert.That(SaveSlotSelection.ChosenSlotId, Is.EqualTo("slot-2"));
            Assert.Throws<System.ArgumentException>(() => SaveSlotSelection.Choose("../legacy"));
            Assert.That(SaveSlotSelection.ChosenSlotId, Is.EqualTo("slot-2"));
            SaveSlotSelection.Clear();
            Assert.That(SaveSlotSelection.HasChoice, Is.False);
        }
    }

    /// <summary>The camera shake ported from the Python reference.</summary>
    public sealed class ScreenShakeTests
    {
        private GameObject _host;
        private ScreenShake _shake;
        private GraphicsOptions _saved;

        [SetUp]
        public void SetUp()
        {
            _saved = new GraphicsOptions();
            PresentationOptions.Apply(new GraphicsOptions());
            _host = new GameObject("shake");
            _shake = _host.AddComponent<ScreenShake>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_host);
            PresentationOptions.Apply(_saved);
        }

        [Test]
        public void AKickRaisesToTheStrongerEventAndDoesNotStack()
        {
            _shake.Kick(ShakeStrength.Dash);
            _shake.Kick(ShakeStrength.PlayerHitLanded);
            Assert.That(_shake.Amount, Is.EqualTo(ShakeStrength.Dash));
            _shake.Kick(ShakeStrength.PlayerHurt);
            Assert.That(_shake.Amount, Is.EqualTo(ShakeStrength.PlayerHurt));
        }

        [Test]
        public void ItMovesTheCameraThenSettlesToExactlyZero()
        {
            _shake.Kick(ShakeStrength.BossKilled);
            Vector3 first = _shake.Advance(1f / 60f);
            Assert.That(first.magnitude, Is.GreaterThan(0f));
            Assert.That(first.y, Is.EqualTo(0f), "shake stays in the ground plane");

            for (int i = 0; i < 120; ++i) _shake.Advance(1f / 60f);
            Assert.That(_shake.Amount, Is.EqualTo(0f));
            Assert.That(_shake.Advance(1f / 60f), Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void ReducedMotionTurnsItOff()
        {
            PresentationOptions.Apply(new GraphicsOptions { reducedMotion = true });
            _shake.Kick(ShakeStrength.PlayerDied);
            Assert.That(_shake.Amount, Is.EqualTo(0f));
            Assert.That(_shake.Advance(1f / 60f), Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void TheAppliedOffsetIsWhatTheAimRemoves()
        {
            var cam = _host.AddComponent<Camera>();
            _shake.AppliedOffset = new Vector3(0.3f, 0f, -0.2f);
            Assert.That(ScreenShake.AppliedOffsetOf(cam), Is.EqualTo(new Vector3(0.3f, 0f, -0.2f)));
            Assert.That(ScreenShake.AppliedOffsetOf(null), Is.EqualTo(Vector3.zero));
        }
    }
}
