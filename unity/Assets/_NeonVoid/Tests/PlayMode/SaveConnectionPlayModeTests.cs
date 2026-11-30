using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NeonVoid.Missions;
using NeonVoid.Progression;
using NeonVoid.Progression.Save;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NeonVoid.Tests.PlayModeTests
{
    /// <summary>
    /// The player dies in a running scene and a clone is spent in a file on disk.
    /// <para>
    /// Everything between combat and the bytes is tested elsewhere - the ledger, the commit
    /// service, the transaction, the real filesystem - but the component that joins them was
    /// about thirty lines that nothing executed: find the death director, decide whether the
    /// slot can take a commit, register a service that can. That is the shape of gap this
    /// project keeps finding things in, so it is driven here end to end.
    /// </para>
    /// <para>
    /// The store is built over a temporary directory and injected, because docs/04 section 4
    /// fails a test that reaches the player's save directory. The component has no serialized
    /// path override, so only a test can do this.
    /// </para>
    /// </summary>
    public sealed class SaveConnectionPlayModeTests
    {
        private string _root;
        private PrototypeArena _arena;
        private GameObject _saveObject;
        private GameObject _hudObject;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "neonvoid-playsave-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown()
        {
            if (_hudObject != null)
                UnityEngine.Object.Destroy(_hudObject);
            _hudObject = null;

            if (_saveObject != null)
                UnityEngine.Object.Destroy(_saveObject);
            _arena?.Dispose();
            _arena = null;

            if (_root != null && Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }

        private SaveStore NewStore() =>
            new SaveStore(new DiskSaveFileSystem(), SaveSlotLayout.Under(_root));

        /// <summary>
        /// Adds the director without letting its Awake resolve the real save root: a component
        /// added to a deactivated object does not wake until the object is activated.
        /// </summary>
        /// <param name="sandbox">
        /// Off unless a test says otherwise. [확정] docs/04 section 4: a test must be handed a
        /// temporary directory and must never reach a real save path - and the 샌드박스 is a real
        /// path under <c>Application.persistentDataPath</c>. A test that wants a store injects
        /// one over its own temporary root instead.
        /// </param>
        private VaccineSaveDirector AddDirector(
            bool writeToRealSaveDirectory, SaveStore store, bool sandbox = false)
        {
            _saveObject = new GameObject("Vaccine Save Director");
            _saveObject.SetActive(false);
            VaccineSaveDirector director = _saveObject.AddComponent<VaccineSaveDirector>();

            typeof(VaccineSaveDirector)
                .GetField("writeToRealSaveDirectory", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(director, writeToRealSaveDirectory);
            typeof(VaccineSaveDirector)
                .GetField("useSandboxSaveWhenRealWritesAreOff", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(director, sandbox);

            if (store != null)
                director.UseStore(store, sessionNonce: "playmode-session");

            _saveObject.SetActive(true);
            return director;
        }

        [UnityTest]
        public IEnumerator MissionEndObserverExceptionCannotPreventDeathCommit()
        {
            _arena = PrototypeArena.Build();
            SaveStore store = NewStore();
            AddDirector(true, store);
            int ended = 0;
            _arena.Mission.Flow.MissionEnded += () => throw new InvalidOperationException("mission end observer fixture");
            _arena.Mission.Flow.MissionEnded += () => ended++;
            LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("mission end observer fixture"));
            PrototypeArena.Kill(_arena.Player);
            Assert.AreEqual(1, ended);
            Assert.AreEqual(RunDeathPhase.Committed, _arena.DeathDirector.Ledger.Phase);
            Assert.IsTrue(_arena.Player.IsAlive);
            var reopened = NewStore();
            Assert.AreEqual(SaveOpenVerdict.Loaded, reopened.Open().Verdict);
            Assert.AreEqual(1, reopened.Snapshot.vaccine.deathCount);
            Assert.AreEqual(2, reopened.Snapshot.vaccine.copiesRemaining);
            yield return null;
        }

        [UnityTest]
        public IEnumerator PlayerDamageObserverExceptionCannotPreventVerifiedDeathCommit()
        {
            _arena = PrototypeArena.Build();
            SaveStore store = NewStore();
            AddDirector(true, store);
            _arena.Player.DamageTaken += (actor, outcome) =>
                throw new InvalidOperationException("player damage observer fixture");
            LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("player damage observer fixture"));
            PrototypeArena.Kill(_arena.Player);
            Assert.AreEqual(RunDeathPhase.Committed, _arena.DeathDirector.Ledger.Phase);
            Assert.IsTrue(_arena.Player.IsAlive);
            var reopened = NewStore();
            Assert.AreEqual(SaveOpenVerdict.Loaded, reopened.Open().Verdict);
            Assert.AreEqual(1, reopened.Snapshot.vaccine.deathCount);
            Assert.AreEqual(2, reopened.Snapshot.vaccine.copiesRemaining);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ADeathInAPlayingSceneSpendsACloneOnDisk()
        {
            _arena = PrototypeArena.Build();
            SaveStore store = NewStore();
            VaccineSaveDirector director = AddDirector(true, store);

            Assert.IsTrue(director.CanCommit, director.Result.Detail);
            Assert.AreEqual(
                VaccineSaveState.DesignStartingCopies, store.Snapshot.vaccine.copiesRemaining);
            Assert.AreEqual(RunDeathPhase.Alive, _arena.DeathDirector.Ledger.Phase);

            PrototypeArena.Kill(_arena.Player);
            yield return _arena.Tick(2);

            Assert.AreEqual(
                RunDeathPhase.Committed, _arena.DeathDirector.Ledger.Phase,
                _arena.DeathDirector.Ledger.LastFailureReason);
            Assert.IsTrue(
                _arena.DeathDirector.Ledger.MayReleaseResults,
                "Results may only be released once the save has acknowledged a verified write.");

            // The assertion that matters: not that the object in memory changed, but that the
            // bytes a new process would read say a clone was spent.
            var reopened = NewStore();
            Assert.AreEqual(SaveOpenVerdict.Loaded, reopened.Open().Verdict);
            Assert.AreEqual(2, reopened.Snapshot.vaccine.copiesRemaining);
            Assert.AreEqual(1, reopened.Snapshot.vaccine.deathCount);
            Assert.AreEqual(1, reopened.Snapshot.runsStarted, "The run id was not taken from the save.");
        }

        // Delay delivery only: the actual acknowledgement is produced by the real store
        // over the fixture's temporary directory, never fabricated by a mock save.
        private sealed class DeferredDeathAcknowledgement : IDeathCommitService
        {
            private readonly SaveDeathCommitService _service;
            private DeathCommitAck _pending;
            public DeferredDeathAcknowledgement(SaveStore store)
            {
                _service = new SaveDeathCommitService(store);
                _service.CommitCompleted += ack => _pending = ack;
            }

            public event Action<DeathCommitAck> CommitCompleted;
            public int Subscribers => CommitCompleted?.GetInvocationList().Length ?? 0;
            public SaveCommitResult LastCommit => _service.LastCommit;
            public void RequestDeathCommit(in DeathReport report) => _service.RequestDeathCommit(report);
            public void Deliver() => CommitCompleted?.Invoke(_pending);
        }

        [UnityTest]
        public IEnumerator DeathDirectorKeepsPendingAckWhenDisabledButUnsubscribesOnDestroy()
        {
            _arena = PrototypeArena.Build();
            SaveStore store = NewStore();
            AddDirector(true, store);
            var director = _arena.DeathDirector;
            var previous = new DeferredDeathAcknowledgement(store);
            var current = new DeferredDeathAcknowledgement(store);
            director.RegisterCommitService(previous);
            Assert.AreEqual(1, previous.Subscribers);
            director.RegisterCommitService(current);
            Assert.AreEqual(0, previous.Subscribers);
            Assert.AreEqual(1, current.Subscribers);
            director.RegisterCommitService(current);
            Assert.AreEqual(1, current.Subscribers, "registration duplicated the listener");

            PrototypeArena.Kill(_arena.Player);
            Assert.AreEqual(RunDeathPhase.AwaitingCommit, director.Ledger.Phase);
            Assert.IsTrue(current.LastCommit.Acknowledged);
            Assert.AreEqual(2, store.Snapshot.vaccine.copiesRemaining);
            Assert.IsFalse(_arena.Player.IsAlive);

            director.enabled = false;
            Assert.AreEqual(1, current.Subscribers);
            current.Deliver();
            Assert.AreEqual(RunDeathPhase.Committed, director.Ledger.Phase);
            Assert.IsTrue(_arena.Player.IsAlive);

            UnityEngine.Object.Destroy(director);
            yield return null;
            Assert.IsTrue(director == null);
            Assert.AreEqual(0, current.Subscribers, "destroyed director retained by save service");
            current.Deliver();
            Assert.AreEqual(2, store.Snapshot.vaccine.copiesRemaining);
            Assert.AreEqual(1, store.Snapshot.vaccine.deathCount);
        }

        // Real store write followed by a fault at the delivery boundary. No fabricated success.
        private sealed class ThrowingDeathDelivery : IDeathCommitService
        {
            private readonly SaveDeathCommitService _service;
            private DeathCommitAck _ack;
            public bool ThrowBeforeWrite;
            public bool ThrowAfterWrite;

            public ThrowingDeathDelivery(SaveStore store)
            {
                _service = new SaveDeathCommitService(store);
                _service.CommitCompleted += ack => _ack = ack;
            }

            public event Action<DeathCommitAck> CommitCompleted;
            public SaveCommitResult LastCommit => _service.LastCommit;
            public void RequestDeathCommit(in DeathReport report)
            {
                if (ThrowBeforeWrite) throw new IOException("before receipt");
                _service.RequestDeathCommit(report);
                if (ThrowAfterWrite) throw new IOException("after receipt");
                DeliverAgain();
            }

            public void DeliverAgain() => CommitCompleted?.Invoke(_ack);
        }

        [UnityTest]
        public IEnumerator FailedDeathDeliveryCanRetryTheSameReceiptWithoutASecondCloneCharge()
        {
            _arena = PrototypeArena.Build();
            SaveStore store = NewStore();
            AddDirector(true, store);
            var director = _arena.DeathDirector;
            var service = new ThrowingDeathDelivery(store) { ThrowBeforeWrite = true };
            director.RegisterCommitService(service);
            int revivals = 0;
            _arena.Player.Revived += actor => revivals++;

            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("save service threw: before receipt"));
            PrototypeArena.Kill(_arena.Player);
            DeathId identity = director.Ledger.RegisteredDeathId;
            Assert.AreEqual(RunDeathPhase.CommitFailed, director.Ledger.Phase);
            Assert.IsFalse(director.Ledger.MayReleaseResults);
            Assert.IsFalse(_arena.Player.IsAlive);
            Assert.AreEqual(3, store.Snapshot.vaccine.copiesRemaining);

            service.ThrowBeforeWrite = false;
            service.ThrowAfterWrite = true;
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("save service threw: after receipt"));
            Assert.IsTrue(director.RetryCommit());
            Assert.AreEqual(identity, director.Ledger.RegisteredDeathId);
            Assert.AreEqual(RunDeathPhase.CommitFailed, director.Ledger.Phase);
            Assert.IsFalse(_arena.Player.IsAlive);
            Assert.IsFalse(director.Ledger.MayReleaseResults);
            Assert.AreEqual(2, store.Snapshot.vaccine.copiesRemaining);

            service.ThrowAfterWrite = false;
            Assert.IsTrue(director.RetryCommit());
            Assert.AreEqual(SaveCommitVerdict.AlreadyApplied, service.LastCommit.Verdict);
            Assert.AreEqual(identity, director.Ledger.RegisteredDeathId);
            Assert.AreEqual(RunDeathPhase.Committed, director.Ledger.Phase);
            Assert.IsTrue(_arena.Player.IsAlive);
            Assert.AreEqual(1, revivals);
            service.DeliverAgain();
            Assert.AreEqual(1, revivals);
            Assert.IsFalse(director.RetryCommit());
            var reopened = NewStore();
            Assert.AreEqual(SaveOpenVerdict.Loaded, reopened.Open().Verdict);
            Assert.AreEqual(1, reopened.Snapshot.vaccine.deathCount);
            Assert.AreEqual(2, reopened.Snapshot.vaccine.copiesRemaining);
            yield return null;
        }

        [UnityTest]
        public IEnumerator TheSameDeathAfterARelaunchSpendsNoSecondClone()
        {
            // docs/04 section 7: 사망 직후 앱 강제 종료 → 마지막 확정 사망영수증으로 1회 복구.
            // 금지: 복제 2회 차감. The scene going away and coming back is the relaunch.
            _arena = PrototypeArena.Build();
            AddDirector(true, NewStore());
            PrototypeArena.Kill(_arena.Player);
            yield return _arena.Tick(2);

            Assert.AreEqual(RunDeathPhase.Committed, _arena.DeathDirector.Ledger.Phase);
            DeathId died = _arena.DeathDirector.Ledger.RegisteredDeathId;

            // The same death reported again by a fresh service over a fresh store, exactly as
            // the next launch would.
            var relaunched = NewStore();
            relaunched.Open();
            var service = new SaveDeathCommitService(relaunched);
            DeathCommitAck ack = default;
            service.CommitCompleted += a => ack = a;
            service.RequestDeathCommit(new DeathReport(died, 0L));

            Assert.IsTrue(ack.Succeeded, ack.FailureReason);
            Assert.AreEqual(SaveCommitVerdict.AlreadyApplied, service.LastCommit.Verdict);
            Assert.AreEqual(
                2, relaunched.Snapshot.vaccine.copiesRemaining,
                "A relaunch charged a second clone for one death.");
        }

        [UnityTest]
        public IEnumerator WithPermanentWritesOffADeathIsReportedAndLeftUncommitted()
        {
            // The switch on the component, which is the way back to playing without
            // consequences. It has to leave the run in the honest unfinished state rather than
            // in a failure: nothing was attempted, so nothing failed.
            _arena = PrototypeArena.Build();
            VaccineSaveDirector director = AddDirector(false, null);

            Assert.IsFalse(director.CanCommit);
            Assert.AreEqual(SlotBootstrapVerdict.NotConnected, director.Result.Verdict);

            PrototypeArena.Kill(_arena.Player);
            yield return _arena.Tick(2);

            Assert.AreEqual(
                RunDeathPhase.AwaitingCommit, _arena.DeathDirector.Ledger.Phase,
                "A death with no save connected must wait, not succeed and not fail.");
            Assert.IsFalse(_arena.DeathDirector.Ledger.MayReleaseResults);
            Assert.IsFalse(
                Directory.Exists(Path.Combine(_root, SaveSlotLayout.ProductDirectory)),
                "Something wrote a save while permanent writes were off.");
        }

        [UnityTest]
        public IEnumerator AHaltedSaveRegistersNoServiceSoTheDeathWaitsInsteadOfFailing()
        {
            // docs/04: a halted save writes nothing. Registering a service that cannot write
            // would turn every death into a failure dialogue; waiting is what the ledger was
            // built to do.
            SaveStore first = NewStore();
            first.Open();
            first.CreateSlot("vaccine-1", "create:1");
            string snapshot = first.Layout.SnapshotPath;

            // A value changed by hand: valid JSON, wrong checksum, and no backup yet to fall
            // back to - which is the read-only halt.
            File.WriteAllText(
                snapshot, File.ReadAllText(snapshot).Replace("\"deathCount\":0", "\"deathCount\":2"));

            _arena = PrototypeArena.Build();
            SaveStore halted = NewStore();

            LogAssert.ignoreFailingMessages = true;
            VaccineSaveDirector director = AddDirector(true, halted);

            Assert.AreEqual(SaveStoreState.Halted, halted.State, "The damaged save was accepted.");
            Assert.IsFalse(director.CanCommit);
            Assert.AreEqual(SlotBootstrapVerdict.Halted, director.Result.Verdict);

            PrototypeArena.Kill(_arena.Player);
            yield return _arena.Tick(2);
            LogAssert.ignoreFailingMessages = false;

            Assert.AreEqual(
                RunDeathPhase.AwaitingCommit, _arena.DeathDirector.Ledger.Phase,
                "A death against a halted save must wait, not report a loss.");
        }

        [UnityTest]
        public IEnumerator TheRunIdComesFromTheSaveRatherThanASerializedConstant()
        {
            // Two sessions in a row over the same files. A serialized run id would hand both
            // the same one, and the second session's first death would be answered from the
            // first session's receipt - no clone spent, no error, nothing to see.
            long firstRun = RunIdOfAFreshSession();
            yield return null;   // let the destroyed objects actually go before the next scan
            long secondRun = RunIdOfAFreshSession();

            Assert.AreEqual(1L, firstRun);
            Assert.AreEqual(2L, secondRun, "The second session did not take a new run id.");
        }

        /// <summary>
        /// A save director and a mission, in that order, because the mission reads its run id
        /// in its own Awake. No arena: this is about where the number comes from.
        /// </summary>
        private long RunIdOfAFreshSession()
        {
            var saveObject = new GameObject("Vaccine Save Director");
            saveObject.SetActive(false);
            VaccineSaveDirector director = saveObject.AddComponent<VaccineSaveDirector>();
            director.UseStore(NewStore(), "session-" + Guid.NewGuid().ToString("N"));
            saveObject.SetActive(true);

            var missionObject = new GameObject("Mission Run Director");
            long runId = missionObject.AddComponent<MissionRunDirector>().Identity.RunId;

            UnityEngine.Object.Destroy(missionObject);
            UnityEngine.Object.Destroy(saveObject);
            return runId;
        }

    
        // --- what the HUD says about it ---------------------------------------------------

        [UnityTest]
        public IEnumerator TheHudSaysWhetherTheSessionIsBeingWrittenDown()
        {
            // Permanent writes are off by default now, which trades an unrecoverable mistake
            // for a recoverable one - but only if the player is told. Unspoken, a session that
            // records nothing is indistinguishable from one that does until they quit.
            _arena = PrototypeArena.Build();
            VaccineSaveDirector off = AddDirector(false, null);

            var hudObject = new GameObject("HUD Model");
            hudObject.SetActive(false);
            hudObject.AddComponent<UnityEngine.UIElements.UIDocument>();
            var hud = hudObject.AddComponent<NeonVoid.UI.HudController>();

            try
            {
                hud.Configure(_arena.Player, saveDirector: off);
                NeonVoid.UI.HudSaveNotice notice = hud.GatherSaveNotice();

                Assert.AreEqual(SaveCommitReadiness.SwitchedOff, off.Readiness);
                Assert.IsTrue(notice.Shown, "a session that saves nothing said nothing");
                Assert.IsFalse(notice.IsFailure);

                // And a session that is counting does not carry the line at all.
                UnityEngine.Object.Destroy(_saveObject);
                yield return null;

                VaccineSaveDirector on = AddDirector(true, NewStore());
                Assert.IsTrue(on.CanCommit, on.Result.Detail);

                hud.Configure(_arena.Player, saveDirector: on);
                Assert.IsFalse(
                    hud.GatherSaveNotice().Shown,
                    "the HUD warned about a save that is working");

                // Nor does one whose writes are aimed somewhere other than the real directory.
                // The flag names that directory; a store injected over it is still a store, and
                // a session being written down must not be told it is not.
                UnityEngine.Object.Destroy(_saveObject);
                yield return null;

                VaccineSaveDirector elsewhere = AddDirector(false, NewStore());
                Assert.IsTrue(elsewhere.CanCommit, elsewhere.Result.Detail);
                Assert.AreEqual(SaveCommitReadiness.Committing, elsewhere.Readiness);

                hud.Configure(_arena.Player, saveDirector: elsewhere);
                Assert.IsFalse(
                    hud.GatherSaveNotice().Shown,
                    "a committing save was reported as switched off");
            }
            finally
            {
                UnityEngine.Object.Destroy(hudObject);
            }
        }
    
        // --- the 사망 화면 ------------------------------------------------------------------

        /// <summary>Adds a HUD that draws nothing, so what it would say can be read.</summary>
        private NeonVoid.UI.HudController AddHud(
            VaccineSaveDirector saveDirector, RunDeathDirector deathDirector)
        {
            _hudObject = new GameObject("HUD Model");
            _hudObject.SetActive(false);
            _hudObject.AddComponent<UnityEngine.UIElements.UIDocument>();
            var hud = _hudObject.AddComponent<NeonVoid.UI.HudController>();
            hud.Configure(
                _arena.Player, saveDirector: saveDirector, deathDirector: deathDirector);
            return hud;
        }

        [UnityTest]
        public IEnumerator TheDeathScreenShowsNoLossesUntilTheSaveHasAnswered()
        {
            // [확정] CLAUDE.md: 보상/사망/철수/DB 이동은 저장 커밋 승인 후 UI 및 게임 상태 확정.
            // With permanent writes off - the default since D-020 - there is no commit service,
            // so this death never settles, and the screen must say that rather than invent a
            // clone count.
            _arena = PrototypeArena.Build();
            VaccineSaveDirector off = AddDirector(false, null);
            NeonVoid.UI.HudController hud = AddHud(off, _arena.DeathDirector);

            Assert.IsFalse(hud.GatherDeath().Shown, "the screen was up before anyone died");

            PrototypeArena.Kill(_arena.Player);
            yield return _arena.Tick(2);

            Assert.AreEqual(RunDeathPhase.AwaitingCommit, _arena.DeathDirector.Ledger.Phase);
            Assert.IsFalse(_arena.DeathDirector.HasCommitService);

            NeonVoid.UI.DeathScreenSnapshot death = hud.GatherDeath();
            Assert.IsTrue(death.Shown, "the player died and the screen said nothing");
            Assert.AreEqual(NeonVoid.UI.DeathScreenPhase.AwaitingCommit, death.Phase);
            Assert.IsFalse(
                death.NumbersKnown,
                "the screen charged a clone that no write has charged");
            Assert.IsEmpty(death.Unsettled);
        }

        [UnityTest]
        public IEnumerator ACommittedDeathPutsTheWrittenCloneCountOnTheScreen()
        {
            // And here the numbers exist, because a verified write produced them. They are read
            // back from the store rather than counted in the scene.
            _arena = PrototypeArena.Build();
            SaveStore store = NewStore();
            VaccineSaveDirector director = AddDirector(true, store);
            NeonVoid.UI.HudController hud = AddHud(director, _arena.DeathDirector);

            Assert.IsTrue(director.CanCommit, director.Result.Detail);

            PrototypeArena.Kill(_arena.Player);
            yield return _arena.Tick(2);

            Assert.AreEqual(RunDeathPhase.Committed, _arena.DeathDirector.Ledger.Phase,
                _arena.DeathDirector.Ledger.LastFailureReason);

            NeonVoid.UI.DeathScreenSnapshot death = hud.GatherDeath();
            Assert.AreEqual(NeonVoid.UI.DeathScreenPhase.Settled, death.Phase);
            Assert.IsTrue(death.NumbersKnown);
            Assert.AreEqual(
                store.Snapshot.vaccine.copiesRemaining, death.ClonesRemaining,
                "the screen disagrees with the file it claims to be reporting");
            Assert.AreEqual(VaccineSaveState.DesignStartingCopies - 1, death.ClonesRemaining);
            Assert.AreEqual(1, death.DeathCount);
            Assert.AreEqual(
                VaccineSaveState.DesignDeathsBeforeFinalDestruction - 1, death.DeathsLeft);
            Assert.IsFalse(death.LastChance, "the first of four deaths read as the last chance");
            Assert.IsNotEmpty(death.Unsettled, "D-012 and D-006/D-007 went unmentioned");

            // Settings owns the modal action while it is open, even if a stale
            // death button or keyboard shortcut asks to continue.
            hud.OpenSettings();
            hud.ContinueAfterDeath();
            Assert.IsFalse(_arena.DeathDirector.ResultDismissed);
            Assert.IsTrue(hud.GatherDeath().Shown);
            hud.CloseSettings();
            Assert.IsTrue(hud.GatherDeath().Shown);
            hud.ContinueAfterDeath();
            Assert.IsFalse(hud.Death.Shown, "the result should be dismissed immediately, without a simulation tick");
            Assert.IsTrue(_arena.Player.IsAlive);
            Assert.IsTrue(_arena.Player.GetComponent<CharacterController>().enabled);
            yield return _arena.Tick(2);
            Assert.IsFalse(hud.GatherDeath().Shown, "the settled report was drawn again after dismissal");
            Assert.AreEqual(RunDeathPhase.Committed, _arena.DeathDirector.Ledger.Phase);
            Assert.AreEqual(VaccineSaveState.DesignStartingCopies - 1, store.Snapshot.vaccine.copiesRemaining);
        }
    }
}
