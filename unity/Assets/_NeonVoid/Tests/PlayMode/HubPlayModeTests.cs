using System;
using System.Collections;
using System.Collections.Generic;
using NeonVoid.Combat.AI;
using System.IO;
using System.Reflection;
using NeonVoid.Combat;
using NeonVoid.Combat.Projectiles;
using NeonVoid.Combat.Skills;
using NeonVoid.Combat.Status;
using NeonVoid.Missions;
using NeonVoid.Missions.Generation;
using NeonVoid.Progression;
using NeonVoid.Progression.Save;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NeonVoid.Tests.PlayModeTests
{
    /// <summary>
    /// The loop closed on itself: 허브 → 의뢰 시작 → 메인보드 → 구역 → 정화 → 철수 → 허브 →
    /// 다시 의뢰 시작.
    /// <para>
    /// Everything under this has its own tests. What only this can show is that a session is
    /// more than one mission - that the player comes back, that the next mission is a different
    /// run with a different map, and that permanent growth from the first one is still there for
    /// the second. Until the hub existed the mission began in <c>Awake</c> and nothing ever
    /// returned, so the extraction the save committed was the last thing that happened.
    /// </para>
    /// </summary>
    public sealed class HubPlayModeTests
    {
        private const int DwellTicks = 2;
        private const float PortalRadius = 3f;
        private const float RingRadius = 9f;
        private const float HubReach = 3f;
        private const uint SessionSeed = 20_261_121u;

        private static readonly Vector3 HubAt = new Vector3(-900f, 0f, -900f);
        private static readonly Vector3 BoardAt = new Vector3(-400f, 0f, -400f);
        private static readonly string[] NoLearns = new string[0];

        private string _root;
        private PrototypeArena _arena;
        private GameObject _saveObject;
        private GameObject _boardObject;
        private GameObject _growthObject;
        private GameObject _hubObject;
        private GameObject _hudObject;
        private GameObject _rewardObject;
        private MotherboardDirector _motherboard;
        private HubRuntime _hub;
        private VaccineGrowthDirector _growth;
        private SaveStore _store;

        [SetUp]
        public void SetUp()
        {
            // docs/04 section 4: a test that reached the player's save directory is a failed
            // test. Everything here goes into a directory made for this one test.
            _root = Path.Combine(Path.GetTempPath(), "neonvoid-playhub-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown()
        {
            if (_hudObject != null)
                UnityEngine.Object.Destroy(_hudObject);
            _hudObject = null;

            if (_rewardObject != null)
                UnityEngine.Object.Destroy(_rewardObject);
            _rewardObject = null;

            if (_hubObject != null)
                UnityEngine.Object.Destroy(_hubObject);
            if (_boardObject != null)
                UnityEngine.Object.Destroy(_boardObject);
            if (_growthObject != null)
                UnityEngine.Object.Destroy(_growthObject);
            if (_saveObject != null)
                UnityEngine.Object.Destroy(_saveObject);

            _arena?.Dispose();
            _arena = null;
            _motherboard = null;
            _hub = null;
            _growth = null;
            _store = null;

            if (_root != null && Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }

        private MissionFlow Flow => _arena.Mission.Flow;

        /// <summary>
        /// Writes an in-memory fixture edit to disk. Since 14f4660 the store refuses to commit over
        /// a snapshot that differs from what is on disk, so an edit that only lived in memory made
        /// every later commit halt with "committed snapshot changed or disappeared".
        /// </summary>
        private void PersistFixture()
        {
            _store.Snapshot.Validate();
            File.WriteAllText(_store.Layout.SnapshotPath, SaveSerialization.Stamp(_store.Snapshot));
        }

        private void ConnectSave()
        {
            _store = new SaveStore(new DiskSaveFileSystem(), SaveSlotLayout.Under(_root));

            _saveObject = new GameObject("Vaccine Save Director");
            _saveObject.SetActive(false);
            VaccineSaveDirector director = _saveObject.AddComponent<VaccineSaveDirector>();
            typeof(VaccineSaveDirector)
                .GetField("writeToRealSaveDirectory", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(director, true);
            director.UseStore(_store, sessionNonce: "playmode-hub");
            _saveObject.SetActive(true);

            Assert.IsTrue(director.CanCommit, director.Result.Detail);
        }

        /// <summary>
        /// A hub, a motherboard far from it, and an arena whose mission has not begun. Built in
        /// that order because the save gate is resolved in the mission director's Awake, and the
        /// hub needs the mission and the player to already exist.
        /// </summary>
        private IEnumerator Hub(bool connectSave = true)
        {
            if (connectSave)
                ConnectSave();

            _arena = PrototypeArena.BuildWaitingInTheHub(SessionSeed);

            // A mission is 8~12 minutes of combat in one test; the point here is the loop.
            CombatStats stats = PrototypeArena.PlayerStats();
            stats.MaxHealth = 1_000_000f;
            _arena.Player.Configure(PrototypeArena.PlayerTeam, stats);

            _boardObject = new GameObject("Motherboard");
            _boardObject.SetActive(false);
            _boardObject.transform.position = BoardAt;
            _motherboard = _boardObject.AddComponent<MotherboardDirector>();
            _motherboard.Configure(_arena.Mission, null, _arena.PlayerObject.transform);
            _boardObject.SetActive(true);
            _motherboard.ConfigurePortals(RingRadius, PortalRadius, DwellTicks);

            // 백신 성장, added after the player's stats are set so the block it captures as
            // "uninvested" is the one this test configured.
            var growthObject = new GameObject("Vaccine Growth Director");
            growthObject.SetActive(false);
            _growth = growthObject.AddComponent<VaccineGrowthDirector>();
            _growth.Configure(
                _arena.Player,
                _saveObject != null ? _saveObject.GetComponent<VaccineSaveDirector>() : null);
            growthObject.SetActive(true);
            _growthObject = growthObject;

            _hubObject = new GameObject("Defender Hub");
            _hubObject.SetActive(false);
            _hubObject.transform.position = HubAt;
            _hub = _hubObject.AddComponent<HubRuntime>();
            _hub.Configure(_arena.Mission, _motherboard, _arena.PlayerObject.transform);
            _hubObject.SetActive(true);
            _hub.ConfigureGeometry(RingRadius, HubReach);

            StandOn(HubAt);
            yield return _arena.Tick(1);
        }

        private void StandOn(Vector3 destination)
        {
            Transform player = _arena.PlayerObject.transform;
            float y = destination.y + AreaWorldBuilder.PlayerStandingLiftUnits;
            player.position = new Vector3(player.position.x, y, player.position.z);
            _arena.Driver.TeleportTo(new Vector2(destination.x, destination.z));
        }

        private static Vector3 Flat(Vector3 at) => new Vector3(at.x, 0f, at.z);

        private Vector3 PlayerFlat => Flat(_arena.PlayerObject.transform.position);

        /// <summary>Objectives, boss and 정화, from inside whatever area is standing.</summary>
        private IEnumerator ClearTheStandingArea()
        {
            AreaBuildResult area = _motherboard.CurrentArea;
            Assert.IsNotNull(area, "no area is standing");

            // Whatever this hardware's objectives are: the player chose the area, so the
            // shapes are not known here.
            _arena.MakePlayerUnkillable();
            yield return _arena.ClearObjectives(area);
            Assert.AreEqual(AreaProgressPhase.Boss, Flow.AreaPhase, Flow.LastRefusal);

            PrototypeArena.Kill(area.BossGate.Boss);
            yield return _arena.Tick(1);
            Assert.AreEqual(AreaProgressPhase.Purification, Flow.AreaPhase);

            area.Runtime.ConfigureDwell(PortalRadius, DwellTicks, PortalRadius, DwellTicks);
            StandOn(_motherboard.CurrentArea.PurificationConsole.position);
            yield return _arena.Tick(DwellTicks + 1);

            Assert.AreEqual(AreaProgressPhase.Purified, Flow.AreaPhase, Flow.LastRefusal);
        }

        /// <summary>Walks into a portal and into the area behind it.</summary>
        private IEnumerator EnterArea(HardwareId hardware)
        {
            StandOn(_motherboard.Portal(hardware).position);
            yield return _arena.Tick(DwellTicks + 2);
            Assert.IsNotNull(_motherboard.CurrentArea, $"{hardware}'s portal never opened");
        }

        /// <summary>
        /// The same hub, with a save director that is deliberately not writing anything.
        /// <para>
        /// This is a supported way to play - the scene says so on the component - and it is how
        /// anyone measuring the 8~12분 target will run it, because an exploratory death must not
        /// cost a clone that [확정] docs/04 section 2 says can never be recovered.
        /// </para>
        /// </summary>
        private IEnumerator HubWithoutPermanentWrites()
        {
            _saveObject = new GameObject("Vaccine Save Director");
            _saveObject.SetActive(false);
            VaccineSaveDirector director = _saveObject.AddComponent<VaccineSaveDirector>();
            typeof(VaccineSaveDirector)
                .GetField("writeToRealSaveDirectory", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(director, false);

            // The 샌드박스 too, which is on by default so a 의뢰 can be finished in play. A test
            // must be handed a temporary directory ([확정] docs/04 section 4), and the sandbox is
            // a real path under Application.persistentDataPath - and this test is about the mode
            // where nothing is written at all.
            typeof(VaccineSaveDirector)
                .GetField("useSandboxSaveWhenRealWritesAreOff", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(director, false);

            _saveObject.SetActive(true);
            Assert.IsFalse(director.CanCommit);

            _arena = PrototypeArena.BuildWaitingInTheHub(SessionSeed);

            // Before the hub, which resolves it in its own Awake.
            _growthObject = new GameObject("Vaccine Growth Director");
            _growthObject.SetActive(false);
            _growth = _growthObject.AddComponent<VaccineGrowthDirector>();
            _growth.Configure(_arena.Player, director);
            _growthObject.SetActive(true);

            _hubObject = new GameObject("Defender Hub");
            _hubObject.SetActive(false);
            _hubObject.transform.position = HubAt;
            _hub = _hubObject.AddComponent<HubRuntime>();
            _hub.Configure(_arena.Mission, null, _arena.PlayerObject.transform);
            _hubObject.SetActive(true);
            _hub.ConfigureGeometry(RingRadius, HubReach);

            StandOn(HubAt);
            yield return _arena.Tick(1);
        }

        [UnityTest]
        public IEnumerator AMissionStillBeginsWhenPermanentWritesAreSwitchedOff()
        {
            // Found by playing the generated scene: with writes off the save director took no
            // session nonce, and the first mission threw on the key it would have retried a run
            // id allocation under. The one mode that exists so a run can be walked without
            // consequences was the one mode that crashed.
            yield return HubWithoutPermanentWrites();

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("motherboard"));
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission), "the mission did not begin");
            yield return _arena.Tick(1);

            Assert.AreEqual(MissionFlowPhase.Motherboard, Flow.Phase);
            Assert.Greater(Flow.Run.Identity.RunId, 0L, "a mission began with no run id at all");

            // And nothing permanent is claimed: the prototype gate refuses 철수, whose whole
            // product is permanent. docs/04 section 7: 저장 실패 → 보상 미확정.
            Assert.IsTrue(Flow.TryEnterArea(HardwareId.Cpu, 2));
            Assert.IsTrue(Flow.TryCompleteObjective());
            Assert.IsTrue(Flow.TryCompleteObjective());
            Assert.IsTrue(Flow.TryDefeatBoss());
            Assert.IsTrue(Flow.TryPurify(), Flow.LastRefusal);
            Assert.IsFalse(Flow.TryExtract(NoLearns), "an uncommitted session settled an extraction");
        }

        [UnityTest]
        public IEnumerator TwoMissionsWithoutASaveStillGetDifferentRunIds()
        {
            // Nothing is committed under a fallback id, so the only thing it has to do is
            // differ - a repeated one would make the in-memory flow look like a 중복 시작.
            yield return HubWithoutPermanentWrites();

            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            long first = Flow.Run.Identity.RunId;

            Assert.IsTrue(Flow.TryEnterArea(HardwareId.Cpu, 1));
            Assert.IsTrue(Flow.TryCompleteObjective());
            Assert.IsTrue(Flow.TryDefeatBoss());
            Assert.IsTrue(Flow.TryPurify());
            Assert.IsTrue(Flow.TryFail());
            yield return _arena.Tick(2);

            Assert.AreEqual(MissionFlowPhase.Hub, Flow.Phase);
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            Assert.AreNotEqual(first, Flow.Run.Identity.RunId);
        }

        // --- standing in the hub ------------------------------------------------------------

        [UnityTest]
        public IEnumerator TheHubStartsNoMissionAndPlacesAllFourTerminals()
        {
            yield return Hub();

            // [확정] docs/00: 허브에서 의뢰 시작. A mission begun on Awake is one the player
            // never asked for.
            Assert.AreEqual(MissionFlowPhase.Hub, Flow.Phase);
            Assert.AreEqual(0, _arena.Mission.MissionsBegun, "a mission began without the terminal");
            Assert.IsFalse(Flow.Run.IsRunning);
            Assert.IsNull(_motherboard.CurrentArea);

            var material = Resources.Load<Material>("NV_Wall");
            Assert.IsNotNull(material, "the runtime console material must be shipped");
            Assert.IsNotNull(Resources.Load<Material>("NV_Floor"), "the deck material must be shipped");
            foreach (HubTerminalKind kind in HubTerminals.All)
                AssertBeacon(_hub.Terminal(kind), material, kind.ToString());
            foreach (HardwareId hardware in HardwareIds.All)
                AssertBeacon(_motherboard.Portal(hardware), material, hardware.ToString());
        }

        private static void AssertBeacon(Transform anchor, Material material, string name)
        {
            Assert.IsNotNull(anchor, name + " is missing");
            Assert.IsNotNull(anchor.GetComponent<NeonVoid.Presentation.FloorBeacon>(), name);
            Transform console = anchor.Find("Console");
            Assert.IsNotNull(console, name + " has no console");
            Assert.AreSame(material, console.GetComponent<Renderer>().sharedMaterial, name);
            Assert.GreaterOrEqual(anchor.GetComponentsInChildren<LineRenderer>(true).Length, 4, name);
            foreach (var collider in anchor.GetComponentsInChildren<Collider>(true))
                Assert.IsFalse(collider.enabled, name + " has a blocking decoration");
        }

        [UnityTest]
        public IEnumerator EveryTerminalAnswersNow()
        {
            // 보관 DB was the last one waiting (플러그인 획득 이후) and was connected on
            // 2026-11-23. There is no terminal left that a player can walk up to and get
            // nothing from, which is what the hub was missing rather than a fourth pillar.
            yield return Hub();

            for (int i = 0; i < HubTerminals.All.Length; ++i)
            {
                HubTerminalKind kind = HubTerminals.All[i];
                Assert.IsTrue(HubTerminals.IsConnected(kind), HubTerminals.NameOf(kind));
            }

            // The database answers by raising its event; using it must not start a mission or
            // move the flow anywhere.
            bool opened = false;
            _hub.DatabaseTerminalUsed += () => opened = true;

            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Database));
            Assert.IsTrue(opened, "the 보관 DB terminal did nothing");
            Assert.AreEqual(MissionFlowPhase.Hub, Flow.Phase, "the database terminal started something");
        }

        [UnityTest]
        public IEnumerator ThePluginDatabaseMovesAnInstanceAndItLeavesWhereItWas()
        {
            // [확정] docs/04 section 3.4: 보관 DB에서 출전 목록으로 꺼내면 DB에서 사라진다 -
            // 복사가 아니라 동일 소유 인스턴스의 이동. The forbidden result docs/04 section 7
            // names is DB+소지 중복 잔존, so what this test watches is the disappearance as much
            // as the arrival.
            yield return Hub();

            string instance = NeonVoid.Plugins.PluginInstanceId
                .Mint(NeonVoid.Plugins.PluginDocumentKeys.KeyFor("R02"), "hub-test").Value;
            _store.Snapshot.vaccine.archivePluginInstanceIds.Add(instance);
            PersistFixture();

            var dbObject = new GameObject("Plugin Database Director");
            dbObject.SetActive(false);
            var database = dbObject.AddComponent<NeonVoid.Progression.PluginDatabaseDirector>();
            database.Configure(_saveObject.GetComponent<VaccineSaveDirector>());
            dbObject.SetActive(true);

            try
            {
                NeonVoid.UI.PluginDatabaseSheet sheet = database.Sheet;
                Assert.AreEqual(1, sheet.Rows.Count, "the owned instance was not listed");
                Assert.AreEqual(PluginHolding.Archive, sheet.Rows[0].Holding);
                Assert.AreEqual("R02", sheet.Rows[0].ProposalId, "the row cannot say what it is");
                Assert.IsTrue(sheet.CanMove, sheet.Unavailable);

                // 보관 DB → 출전.
                Assert.IsTrue(database.TryMove(sheet.Rows[0]), database.LastRefusal);

                var reopened = new SaveStore(new DiskSaveFileSystem(), SaveSlotLayout.Under(_root));
                reopened.Open();
                Assert.IsFalse(
                    reopened.Snapshot.vaccine.archivePluginInstanceIds.Contains(instance),
                    "it stayed in the 보관 DB as well: that is the forbidden 중복 잔존");
                Assert.IsTrue(reopened.Snapshot.vaccine.carriedPluginInstanceIds.Contains(instance));

                // And back, which is a different move and must not be answered by the first
                // one's receipt.
                NeonVoid.UI.PluginDatabaseRow carried = database.Sheet.Rows[0];
                Assert.AreEqual(PluginHolding.Loadout, carried.Holding);
                Assert.IsTrue(database.TryMove(carried), database.LastRefusal);

                Assert.AreEqual(1, database.Sheet.ArchiveCount);
                Assert.AreEqual(0, database.Sheet.LoadoutCount);
            }
            finally
            {
                UnityEngine.Object.Destroy(dbObject);
            }
        }

        [UnityTest]
        public IEnumerator AMissionStartsWithWhatIsInTheDeployList()
        {
            // [확정] docs/00 section 5: 출전 소지 플러그인은 사망 시 소실되므로 '들고 간 영구
            // 자산'도 위험 자산이다. Until the 의뢰 actually started with the 출전 list, the
            // hub's database terminal moved cards that changed nothing.
            yield return Hub();

            string carried = NeonVoid.Plugins.PluginInstanceId
                .Mint(NeonVoid.Plugins.PluginDocumentKeys.KeyFor("R02"), "deploy-test").Value;
            _store.Snapshot.vaccine.carriedPluginInstanceIds.Add(carried);
            PersistFixture();

            var deployObject = new GameObject("Deployed Loadout Director");
            deployObject.SetActive(false);
            var deployed = deployObject.AddComponent<DeployedLoadoutDirector>();

            try
            {
                deployed.Configure(_saveObject.GetComponent<VaccineSaveDirector>(), _arena.Procs);
                deployObject.SetActive(true);

                Assert.IsTrue(deployed.Available, "the save could not be read");
                Assert.AreEqual(1, deployed.DeployedInstanceIds.Count);
                Assert.IsTrue(_arena.Procs.StartsFromDeployedList);

                // The arena's proc director has already run its Start, so the deployment is
                // asserted through the resolution rather than by replaying the scene: what the
                // director would carry is exactly what this resolves.
                NeonVoid.Plugins.DeployedPlugins.Resolution resolved =
                    NeonVoid.Plugins.DeployedPlugins.Resolve(deployed.DeployedInstanceIds);

                Assert.AreEqual(1, resolved.Cards.Count);
                Assert.AreEqual("R02", resolved.Cards[0].ProposalId);
                Assert.AreEqual(0, resolved.Missing);
            }
            finally
            {
                UnityEngine.Object.Destroy(deployObject);
            }
        }

        [UnityTest]
        public IEnumerator TheSecondMissionDoesNotKeepTheFirstOnesCards()
        {
            // A session plays more than one 의뢰, and the loadout used to be seeded once per
            // scene. So the second mission kept the first one's cards - including ones a death
            // had just taken, with the save reading 출전 0 while the player still fired them.
            // [확정] docs/00 section 5: 성공 귀환해도 자동 DB 보관 없음.
            yield return Hub();

            string deployed = NeonVoid.Plugins.PluginInstanceId
                .Mint(NeonVoid.Plugins.PluginDocumentKeys.KeyFor("R02"), "reseed-test").Value;
            _store.Snapshot.vaccine.carriedPluginInstanceIds.Add(deployed);
            PersistFixture();

            var deployObject = new GameObject("Deployed Loadout Director");
            deployObject.SetActive(false);
            var source = deployObject.AddComponent<DeployedLoadoutDirector>();

            try
            {
                source.Configure(_saveObject.GetComponent<VaccineSaveDirector>(), _arena.Procs);
                deployObject.SetActive(true);

                // First mission: the 출전 card, plus one picked up inside the run.
                Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission), "the first mission did not begin");
                yield return _arena.Tick(1);

                Assert.IsTrue(_arena.Procs.Loadout.Carries("R02"), "the 출전 card was not deployed");
                _arena.Procs.Grant(NeonVoid.Plugins.PluginCatalog.Lightweight(), out string why);
                Assert.IsTrue(_arena.Procs.Loadout.Carries("G02"), why);

                // The mission ends badly, which is the case that matters.
                Assert.IsTrue(Flow.TryEnterArea(HardwareId.Cpu, 1));
                Assert.IsTrue(Flow.TryFail());
                yield return _arena.Tick(1);

                Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission), "the second mission did not begin");
                yield return _arena.Tick(1);

                Assert.IsFalse(
                    _arena.Procs.Loadout.Carries("G02"),
                    "the second 의뢰 began with a card picked up in the first");
                Assert.IsTrue(
                    _arena.Procs.Loadout.Carries("R02"),
                    "the 출전 card was dropped: only the in-run pickups should go");
                Assert.AreEqual(1, _arena.Procs.Loadout.Count);
            }
            finally
            {
                UnityEngine.Object.Destroy(deployObject);
            }
        }

        [UnityTest]
        public IEnumerator WithNoSaveThereIsNoDeployListAndThePrototypeSetStands()
        {
            // A source that answered "nothing" when it simply could not read would start every
            // mission empty and look like a rule. No save means no source at all.
            yield return Hub(connectSave: false);

            var deployObject = new GameObject("Deployed Loadout Director");
            var deployed = deployObject.AddComponent<DeployedLoadoutDirector>();

            try
            {
                Assert.IsFalse(deployed.Available);
                Assert.IsEmpty(deployed.DeployedInstanceIds);
                Assert.IsFalse(
                    _arena.Procs.StartsFromDeployedList,
                    "a mission with no save claimed to start from the 출전 목록");
            }
            finally
            {
                UnityEngine.Object.Destroy(deployObject);
            }
        }

        [UnityTest]
        public IEnumerator WithNoSaveTheDatabaseSaysSoRatherThanMovingNothing()
        {
            // A button that silently did nothing would read as broken. The screen greys out and
            // the reason is the save, which is the honest answer.
            yield return Hub(connectSave: false);

            var dbObject = new GameObject("Plugin Database Director");
            var database = dbObject.AddComponent<NeonVoid.Progression.PluginDatabaseDirector>();

            try
            {
                Assert.IsFalse(database.CanMove);
                Assert.IsFalse(database.Sheet.Shown, "a database with no save listed something");

                LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("이동 거부"));
                Assert.IsFalse(database.TryMove("anything", PluginHolding.Archive, PluginHolding.Loadout));
                Assert.IsNotEmpty(database.LastRefusal);
            }
            finally
            {
                UnityEngine.Object.Destroy(dbObject);
            }
        }

        [UnityTest]
        public IEnumerator InteractingOutOfReachOfEveryTerminalDoesNothing()
        {
            // The terminal is a place as well as a button. 상호작용 pressed in the middle of the
            // hub should not start a mission from across the room.
            yield return Hub();

            _hub.RequestInteract();
            yield return _arena.Tick(2);

            Assert.AreEqual(MissionFlowPhase.Hub, Flow.Phase);
            Assert.AreEqual(0, _arena.Mission.MissionsBegun);
        }

        [UnityTest]
        public IEnumerator WalkingToTheMissionTerminalAndInteractingBeginsTheMission()
        {
            yield return Hub();

            StandOn(_hub.Terminal(HubTerminalKind.Mission).position);
            yield return _arena.Tick(1);
            Assert.IsTrue(_hub.IsInReach(HubTerminalKind.Mission), "the terminal is out of reach of itself");

            _hub.RequestInteract();
            yield return _arena.Tick(2);

            // 의뢰 시작 → 메인보드 도착 ([확정] docs/00 section 1).
            Assert.AreEqual(MissionFlowPhase.Motherboard, Flow.Phase);
            Assert.AreEqual(1, _arena.Mission.MissionsBegun);
            Assert.IsTrue(Flow.Run.IsRunning);
            Assert.Less(
                Vector3.Distance(PlayerFlat, BoardAt), 5f,
                "the mission began but the player is not on the motherboard");

            // The first mission plays the seed that was typed in, so a report can be reproduced.
            Assert.AreEqual(SessionSeed, Flow.Run.Identity.Seed);
            Assert.Greater(Flow.Run.Identity.RunId, 0L, "the mission began without a run id");
        }

        [UnityTest]
        public IEnumerator TheMissionTerminalDoesNothingWhileAMissionIsRunning()
        {
            yield return Hub();
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            yield return _arena.Tick(1);

            long first = Flow.Run.Identity.RunId;
            Assert.IsFalse(_hub.TryUseTerminal(HubTerminalKind.Mission), "a second mission began on top of one");
            Assert.AreEqual(first, Flow.Run.Identity.RunId);
            Assert.AreEqual(1, _arena.Mission.MissionsBegun);
            long allocated = _store.Snapshot.runsStarted;
            Assert.IsFalse(_arena.Mission.TryBeginNextMission(), "direct duplicate start bypassed the hub guard");
            Assert.AreEqual(allocated, _store.Snapshot.runsStarted);
            Assert.AreEqual(first, Flow.Run.Identity.RunId);
            Assert.AreEqual(1, _arena.Mission.MissionsBegun);
        }

        // --- 백신 성장 ------------------------------------------------------------------

        [UnityTest]
        public IEnumerator SpendingAPointRaisesTheStatAndSurvivesAReload()
        {
            // [확정] GDD v1 section 4.3: 레벨업마다 영구 포인트를 지급하고 허브에서 투자한다.
            // Until the terminal existed every level-up added to a number that did nothing.
            yield return Hub();
            _store.Snapshot.vaccine.unusedStatPoints = 6;
            PersistFixture();

            float before = _arena.Player.Stats.MaxHealth;
            Assert.IsTrue(_growth.TryInvest(InvestableStat.MaxHealth, 4), _growth.LastRefusal);
            yield return _arena.Tick(1);

            Assert.AreEqual(
                before + (StatInvestments.DraftMaxHealthPerStep * 4f), _arena.Player.Stats.MaxHealth, 0.01f,
                "the investment never reached the player");
            Assert.AreEqual(2, _growth.UnusedStatPoints);

            // Read back from a second store, so this is what is on disk and not what the one
            // that wrote it remembers.
            var reopened = new SaveStore(new DiskSaveFileSystem(), SaveSlotLayout.Under(_root));
            reopened.Open();
            Assert.AreEqual(SaveStoreState.Ready, reopened.State, reopened.HaltReason);
            Assert.AreEqual(4, VaccineInvestments.PointsSpent(reopened.Snapshot.vaccine));
        }

        [UnityTest]
        public IEnumerator RedistributingIsFreeAndPutsThePlayerBackWhereTheyStarted()
        {
            // [확정] 재분배 비용 없이 언제든 초기화·재투자.
            yield return Hub();
            _store.Snapshot.vaccine.unusedStatPoints = 9;
            PersistFixture();

            float before = _arena.Player.Stats.MaxHealth;
            Assert.IsTrue(_growth.TryInvest(InvestableStat.MaxHealth, 5), _growth.LastRefusal);
            Assert.IsTrue(_growth.TryInvest(InvestableStat.Tenacity, 2), _growth.LastRefusal);
            yield return _arena.Tick(1);
            Assert.AreNotEqual(before, _arena.Player.Stats.MaxHealth);

            Assert.IsTrue(_growth.TryRedistribute(), _growth.LastRefusal);
            yield return _arena.Tick(1);

            Assert.AreEqual(before, _arena.Player.Stats.MaxHealth, 0.01f, "the stat did not come back down");
            Assert.AreEqual(9, _growth.UnusedStatPoints, "재분배가 무료가 아니다");
            Assert.AreEqual(0, _growth.PointsSpent);
        }

        [UnityTest]
        public IEnumerator NewInvestmentsReachRuntimeAndRedistributionRestoresBaselines()
        {
            yield return Hub();
            _store.Snapshot.vaccine.unusedStatPoints = 10;
            PersistFixture();
            float walk=_arena.Driver.EffectiveWalkBaseSpeed;
            float speed=_arena.Attacker.EffectiveProjectileSpeed;
            float radius=_arena.Attacker.EffectiveProjectileRadius;
            int interval=_arena.Attacker.IntervalTicks;
            float mana=_arena.Player.Mana.Max;
            float regen=_arena.Player.Mana.RegenPerSecond;
            foreach(var stat in new[]{InvestableStat.MoveSpeed,InvestableStat.AttacksPerSecond,
                InvestableStat.ProjectileSpeed,InvestableStat.ProjectileSize,InvestableStat.Luck,
                InvestableStat.MaxMana,InvestableStat.ManaRegen})
                Assert.IsTrue(_growth.TryInvest(stat),_growth.LastRefusal);
            yield return _arena.Tick(1);
            Assert.AreEqual(2,_growth.UnusedStatPoints);
            Assert.AreEqual(walk+0.05f,_arena.Driver.EffectiveWalkBaseSpeed,0.001f);
            Assert.LessOrEqual(_arena.Attacker.IntervalTicks,interval);
            Assert.AreEqual(speed*1.02f,_arena.Attacker.EffectiveProjectileSpeed,0.001f);
            Assert.AreEqual(radius*1.1f,_arena.Attacker.EffectiveProjectileRadius,0.001f);
            Assert.AreEqual(0.5f,_arena.Player.BaseStats.LuckPercentPoints);
            Assert.AreEqual(mana+5,_arena.Player.Mana.Max);
            Assert.AreEqual(regen+0.25f,_arena.Player.Mana.RegenPerSecond);
            _growth.Refresh();
            Assert.AreEqual(mana+5,_arena.Player.Mana.Max);
            Assert.IsTrue(_growth.TryRedistribute(),_growth.LastRefusal);
            Assert.AreEqual(10,_growth.UnusedStatPoints);
            Assert.AreEqual(walk,_arena.Driver.EffectiveWalkBaseSpeed,0.001f);
            Assert.AreEqual(speed,_arena.Attacker.EffectiveProjectileSpeed,0.001f);
            Assert.AreEqual(radius,_arena.Attacker.EffectiveProjectileRadius,0.001f);
            Assert.AreEqual(interval,_arena.Attacker.IntervalTicks);
            Assert.AreEqual(mana,_arena.Player.Mana.Max);
            Assert.AreEqual(regen,_arena.Player.Mana.RegenPerSecond);
            Assert.AreEqual(0f,_arena.Player.BaseStats.LuckPercentPoints);
        }

        [UnityTest]
        public IEnumerator TheGrowthTerminalIsReachableFromTheHubAndNotFromAMission()
        {
            yield return Hub();

            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Growth), "the growth terminal did nothing");

            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            yield return _arena.Tick(1);
            Assert.IsFalse(
                _hub.TryUseTerminal(HubTerminalKind.Growth),
                "the hub's terminal answered from the motherboard");
        }

        [UnityTest]
        public IEnumerator GeneratedEnemiesShareAttackPressureAndReleaseItAcrossLifecycle()
        {
            yield return Hub();
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            yield return EnterArea(HardwareId.Cpu);
            var area = _motherboard.CurrentArea;
            var agents = new List<EnemyAgent>();
            var ordinals = new HashSet<int>();
            EnemyAttackPressure pressure = null;
            foreach (var gate in area.RoomGates)
            {
                gate.Open();
                for (int i = 0; i < gate.HeldCount; ++i)
                {
                    var occupant = gate.OccupantAt(i);
                    Assert.IsNotNull(occupant.Agent);
                    var agent = occupant.Agent;
                    Assert.IsNotNull(agent.AttackPressure);
                    if (pressure == null) pressure = agent.AttackPressure;
                    Assert.AreSame(pressure, agent.AttackPressure, "rooms must share the area budget");
                    int ordinal = agent.TacticalOrdinal;
                    Assert.That(ordinal, Is.InRange(0, area.Layout.Enemies.Count - 1));
                    Assert.IsTrue(ordinals.Add(ordinal), "spawn ordinal must be unique");
                    agents.Add(agent);
                    agent.enabled = false;
                }
            }
            Assert.AreEqual(area.EnemyCount, ordinals.Count);
            Assert.GreaterOrEqual(agents.Count, 3);
            Assert.AreEqual(2, pressure.Capacity);
            Assert.AreEqual(0, pressure.ActiveCount);
            Assert.AreEqual(0, pressure.WaitingCount);

            // Exercise the actual spawned components with a controlled encounter, rather
            // than hoping the generator happens to place three eligible enemies in range.
            // Use a clear room around the entrance; no test-only enemy or coordinator.
            Vector3 centre = area.Origin + area.Layout.WorldPositionOf(area.Layout.Start);
            StandOn(centre);
            _arena.MakePlayerUnkillable();
            var navigation = new AreaNavigation(area.Layout, area.Origin);
            var offsets = new[] { Vector3.right * 2.5f, Vector3.left * 2.5f, Vector3.forward * 2.5f };
            for (int i = 0; i < 3; ++i)
            {
                var agent = agents[i];
                var body = agent.GetComponent<CharacterController>();
                Vector3 position = centre + offsets[i] + Vector3.up * 0.72f;
                Assert.IsTrue(navigation.CanOccupy(position, body.radius));
                body.enabled = false;
                agent.transform.position = position;
                body.enabled = true;
                var archetype = EnemyArchetypeCatalog.Ranged();
                archetype.MoveSpeedUnitsPerSecond = 0f;
                archetype.WindupTicks = 90;
                archetype.Brain.AttackIntervalTicks = 180;
                agent.ApplyArchetype(archetype);
                agent.enabled = true;
            }
            Physics.SyncTransforms();
            for (int i = 0; i < 3; ++i)
                Assert.IsTrue(CombatPhysicsQuery.HasClearPath(
                    agents[i].transform.position, _arena.Player.transform.position));

            // Wait for two commitments, each well inside its extended telegraph.
            for (int tick = 0; tick < 40 && pressure.ActiveCount < 2; ++tick)
            {
                yield return _arena.Tick(1);
                Assert.LessOrEqual(pressure.ActiveCount, pressure.Capacity);
            }
            Assert.AreEqual(2, pressure.ActiveCount);
            Assert.AreEqual(1, pressure.WaitingCount);
            EnemyAgent doomed = null, waiting = null;
            int warnings = 0;
            for (int i = 0; i < 3; ++i)
            {
                if (agents[i].AttackWarning) { ++warnings; doomed = agents[i]; }
                else waiting = agents[i];
            }
            Assert.AreEqual(2, warnings);
            Assert.IsNotNull(doomed);
            Assert.IsNotNull(waiting);
            PrototypeArena.Kill(doomed.GetComponent<CombatActor>());
            Assert.IsFalse(doomed.AttackWarning, "death must cancel the warning synchronously");
            Assert.AreEqual(1, pressure.ActiveCount, "death must release its slot without waiting for a tick");
            for (int tick = 0; tick < 40 && !waiting.AttackWarning; ++tick)
                yield return _arena.Tick(1);
            Assert.IsTrue(waiting.AttackWarning, "waiting enemy never received the freed slot");
            Assert.AreEqual(2, pressure.ActiveCount);

            waiting.enabled = false;
            Assert.AreEqual(1, pressure.ActiveCount);
            Assert.IsTrue(Flow.TryFail());
            yield return _arena.Tick(3);
            Assert.IsNull(_motherboard.CurrentArea);
            Assert.AreEqual(0, pressure.ActiveCount, "retired area leaked committed attacks");
            Assert.AreEqual(0, pressure.WaitingCount, "retired area leaked queued attacks");
        }

        // --- and back again ----------------------------------------------------------------

        [UnityTest]
        public IEnumerator AnExtractionEndsInTheHubWithTheGrowthItEarned()
        {
            yield return Hub();
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            yield return _arena.Tick(1);

            yield return EnterArea(HardwareId.Cpu);
            yield return ClearTheStandingArea();

            Assert.IsTrue(Flow.TryExtract(NoLearns), Flow.LastRefusal);
            yield return _arena.Tick(3);

            // 철수 정산 → 허브 복귀, and the player is standing in it.
            Assert.AreEqual(MissionFlowPhase.Hub, Flow.Phase);
            Assert.AreEqual(MissionPhase.Completed, Flow.Run.Phase);
            Assert.IsNull(_motherboard.CurrentArea, "the area is still standing");
            Assert.Less(
                Vector3.Distance(PlayerFlat, HubAt), 5f, "the player did not come back to the hub");

            // And what the extraction banked is in permanent state, read back from a second
            // store rather than from the one that wrote it.
            var reopened = new SaveStore(new DiskSaveFileSystem(), SaveSlotLayout.Under(_root));
            reopened.Open();
            Assert.Greater(reopened.Snapshot.vaccine.permanentXp, 0L, "the extraction banked nothing");
        }

        [UnityTest]
        public IEnumerator TheNextMissionIsANewRunOnANewMapAndKeepsWhatWasEarned()
        {
            // The whole point of a hub. [확정] docs/04 section 5 forbids 같은 runId 중복 시작 -
            // a second mission on the first one's id would have its first death refused as a
            // death already settled, and no clone would ever be charged again.
            yield return Hub();
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            yield return _arena.Tick(1);

            long firstRun = Flow.Run.Identity.RunId;
            uint firstSeed = Flow.Run.Identity.Seed;

            yield return EnterArea(HardwareId.Cpu);
            uint firstCpuSeed = _motherboard.CurrentArea.Layout.Spec.Seed;
            yield return ClearTheStandingArea();
            Assert.IsTrue(Flow.TryExtract(NoLearns), Flow.LastRefusal);
            yield return _arena.Tick(3);

            long bankedXp = _store.Snapshot.vaccine.permanentXp;
            Assert.Greater(bankedXp, 0L);

            // Second mission, from the same terminal.
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission), "the hub would not start a second mission");
            yield return _arena.Tick(1);

            Assert.AreEqual(2, _arena.Mission.MissionsBegun);
            Assert.AreEqual(MissionFlowPhase.Motherboard, Flow.Phase);
            Assert.AreNotEqual(firstRun, Flow.Run.Identity.RunId, "the second mission reused the first run id");
            Assert.AreNotEqual(firstSeed, Flow.Run.Identity.Seed, "the second mission replays the first map");

            // 새 의뢰 Lv.1: the mission level is temporary and starts over.
            Assert.AreEqual(MissionRunState.DesignStartingMissionLevel, Flow.Run.MissionLevel);
            Assert.AreEqual(0L, Flow.Run.MissionXp);
            Assert.AreEqual(0, Flow.PurifiedAreas.Count, "the first mission's purification carried over");

            // CPU is a legal choice again - 정화 is per mission - and it is a different map.
            yield return EnterArea(HardwareId.Cpu);
            Assert.AreNotEqual(
                firstCpuSeed, _motherboard.CurrentArea.Layout.Spec.Seed,
                "[확정] 다시 시작한 의뢰의 맵과 적은 새로 생성");

            // And the permanent growth the first mission banked is still there.
            Assert.AreEqual(bankedXp, _store.Snapshot.vaccine.permanentXp, "approved permanent XP was taken back");
        }

        [UnityTest]
        public IEnumerator RepeatedAreaFailureAndRetryRetiresEffectsAndReusesPools()
        {
            yield return Hub();
            _arena.Attacker.enabled = false;
            var runner = _arena.Runner;
            int baselineActors = runner.CountReceivers<CombatActor>();
            int baselineAgents = runner.CountReceivers<NeonVoid.Combat.AI.EnemyAgent>();
            int baselinePlaces = NeonVoid.Player.CameraPlaceBounds.Count;
            const int cycles = 4, shotsPerCycle = 24, effectsPerCycle = 4;
            int releases = 0;
            int initialCreatedShots = 0, initialCreatedLasers = 0;
            long previousRun = 0;
            var damage = new DamageRequest { Flat = 1f, Type = DamageType.True };

            for (int cycle = 0; cycle < cycles; cycle++)
            {
                Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
                long run = Flow.Run.Identity.RunId;
                Assert.AreNotEqual(previousRun, run);
                previousRun = run;
                yield return EnterArea(HardwareId.Cpu);
                var area = _motherboard.CurrentArea;
                var root = area.Root;
                Assert.Greater(runner.CountReceivers<CombatActor>(), baselineActors);
                Assert.Greater(NeonVoid.Player.CameraPlaceBounds.Count, baselinePlaces);
                var procs = _arena.Procs;
                procs.Loadout.Clear();
                procs.PushPassivesToOwner();
                procs.Grant(NeonVoid.Plugins.PluginCatalog.CorrosionMark(), out _);

                // Use a real occupant from the generated area for an unresolved on-hit effect.
                CombatActor target = null;
                foreach (var gate in area.RoomGates)
                    for (int i = 0; i < gate.HeldCount; i++)
                    {
                        var candidate = gate.OccupantAt(i).Actor;
                        if (candidate != null && candidate.IsAlive) { target = candidate; break; }
                    }
                Assert.IsNotNull(target);
                int targetId = target.ActorId;
                Assert.IsTrue(CombatActor.TryFindActive(targetId, out _));

                // Retire any shots emitted during portal-entry ticks before the controlled batch.
                CombatEffectPool.ClearActiveForTransition(runner);
                // Keep these long-lived effects away from the playable floor, to measure
                // retirement and reuse rather than incidental hits or early expiry.
                Vector3 origin = _arena.Player.transform.position + Vector3.up * 20f;
                for (int i = 0; i < shotsPerCycle; i++)
                {
                    var shot = ProjectilePool.Rent(runner, "soak shot", origin, 0.3f, null);
                    shot.Launch(_arena.Player, damage, Vector3.right, 1f, 120, 1);
                }
                for (int i = 0; i < effectsPerCycle; i++)
                {
                    var disc = CombatEffectPool.RentBoomerang(runner, origin, null);
                    disc.Throw(_arena.Player, damage, Vector3.right, 1f, 120, 0.1f, 1f, () => releases++);
                    var field = CombatEffectPool.RentField(runner, "soak field", origin, 1f, null);
                    field.Begin(_arena.Player, damage, SkillStatusEffect.None, 1f, FieldSchedule.Of(120, 60));
                    LaserBeam.Fire(_arena.Player, damage, origin, Vector3.right, 2f, 0.1f, 1, 1f, null, runner);
                }

                Assert.AreEqual(shotsPerCycle, runner.CountReceivers<CombatProjectile>());
                Assert.AreEqual(effectsPerCycle, runner.CountReceivers<BoomerangProjectile>());
                Assert.AreEqual(effectsPerCycle, runner.CountReceivers<PersistentDamageField>());
                Assert.AreEqual(effectsPerCycle, runner.CountReceivers<LaserBeam>());
                var shotPool = runner.GetComponent<ProjectilePool>();
                var effects = runner.GetComponent<CombatEffectPool>();
                var laserPool = runner.GetComponent<LaserVisualPool>();
                if (cycle == 0)
                {
                    initialCreatedShots = shotPool.CreatedCount;
                    initialCreatedLasers = laserPool.CreatedCount;
                }
                Assert.AreEqual(initialCreatedShots, shotPool.CreatedCount, "shot pool grew after warmup");
                Assert.AreEqual(initialCreatedLasers, laserPool.CreatedCount, "laser pool grew after warmup");

                var outcome = target.ReceiveDamage(damage, _arena.Player.Stats);
                _arena.Player.NotifyHitLanded(target, damage, outcome, HitOrigin.Projectile);
                Assert.Greater(procs.PendingEffectCount, 0);
                int resolved = procs.ResolvedCountOf(12);

                Assert.IsTrue(Flow.TryFail());
                Assert.AreEqual(0, procs.PendingEffectCount);
                yield return _arena.Tick(2);
                Assert.AreEqual(MissionFlowPhase.Hub, Flow.Phase);
                Assert.IsNull(_motherboard.CurrentArea);
                Assert.IsTrue(root == null);
                Assert.IsFalse(CombatActor.TryFindActive(targetId, out _));
                Assert.AreEqual(baselineActors, runner.CountReceivers<CombatActor>());
                Assert.AreEqual(baselineAgents, runner.CountReceivers<NeonVoid.Combat.AI.EnemyAgent>());
                Assert.AreEqual(baselinePlaces, NeonVoid.Player.CameraPlaceBounds.Count);
                Assert.AreEqual(0, runner.CountReceivers<CombatProjectile>());
                Assert.AreEqual(0, runner.CountReceivers<BoomerangProjectile>());
                Assert.AreEqual(0, runner.CountReceivers<PersistentDamageField>());
                Assert.AreEqual(0, runner.CountReceivers<LaserBeam>());
                Assert.AreEqual((cycle + 1) * effectsPerCycle, releases);
                Assert.AreEqual(shotsPerCycle, shotPool.RetainedCount);
                Assert.AreEqual(effectsPerCycle, effects.RetainedBoomerangs);
                Assert.AreEqual(effectsPerCycle, effects.RetainedFields);
                Assert.AreEqual(effectsPerCycle, laserPool.RetainedCount);
                Assert.AreEqual(resolved, procs.ResolvedCountOf(12), "retired effects resolved in the hub");
                Assert.AreEqual(0, procs.PendingEffectCount);
                Assert.AreEqual(shotsPerCycle, runner.GetComponentsInChildren<CombatProjectile>(true).Length);
                Assert.AreEqual(effectsPerCycle, runner.GetComponentsInChildren<BoomerangProjectile>(true).Length);
                Assert.AreEqual(effectsPerCycle, runner.GetComponentsInChildren<PersistentDamageField>(true).Length);
                Assert.AreEqual(effectsPerCycle, runner.GetComponentsInChildren<LaserBeam>(true).Length);
            }
        }

        [UnityTest]
        public IEnumerator CommittedExtractionClearsPeriodicDamageBeforeReturningToHub()
        {
            yield return Hub();
            _arena.Attacker.enabled = false;
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            yield return EnterArea(HardwareId.Cpu);
            yield return ClearTheStandingArea();
            var actor = _arena.Player;
            actor.ApplyStatus(StatusEffectId.IntegrityAttack, actor.Health.Max * 2f,
                durationTicksOverride: 900);
            actor.Shields.Grant("extraction-test", 5f, _arena.Runner.TickIndex, 900);
            Assert.IsTrue(actor.Status.Has(StatusEffectId.IntegrityAttack));
            Assert.Greater(actor.Shields.Total, 0f);

            Assert.IsTrue(Flow.TryExtract(NoLearns), Flow.LastRefusal);
            Assert.IsEmpty(actor.Status.Instances, "cleanup must be synchronous with accepted extraction");
            Assert.AreEqual(0, actor.Shields.LayerCount);
            float health = actor.Health.Current;
            yield return _arena.Tick(StatusCatalog.Draft()[StatusEffectId.IntegrityAttack].PeriodicIntervalTicks + 2);
            Assert.AreEqual(MissionFlowPhase.Hub, Flow.Phase);
            Assert.IsTrue(actor.IsAlive);
            Assert.GreaterOrEqual(actor.Health.Current, health);
            Assert.AreEqual(0, _store.Snapshot.vaccine.deathCount);
        }

        [UnityTest]
        public IEnumerator RefusedExtractionKeepsCombatStatusUntilMissionActuallyEnds()
        {
            yield return HubWithoutPermanentWrites();
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("motherboard"));
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            Assert.IsTrue(Flow.TryEnterArea(HardwareId.Cpu, 1));
            Assert.IsTrue(Flow.TryCompleteObjective());
            Assert.IsTrue(Flow.TryDefeatBoss());
            Assert.IsTrue(Flow.TryPurify());
            var actor = _arena.Player;
            actor.ApplyStatus(StatusEffectId.Empower, 0.1f, durationTicksOverride: 900);
            actor.Shields.Grant("refused-extraction-test", 5f, _arena.Runner.TickIndex, 900);
            Assert.IsFalse(Flow.TryExtract(NoLearns));
            Assert.IsTrue(actor.Status.Has(StatusEffectId.Empower));
            Assert.AreEqual(5f, actor.Shields.Total, 0.001f);
            Assert.AreEqual(AreaProgressPhase.Purified, Flow.AreaPhase);
            Assert.IsTrue(Flow.TryFail());
            Assert.IsEmpty(actor.Status.Instances);
            Assert.AreEqual(0, actor.Shields.LayerCount);
        }

        [UnityTest]
        public IEnumerator NewMissionClearsTransientCombatStateButKeepsEquippedSkills()
        {
            yield return Hub();
            _arena.Attacker.enabled = false;
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            yield return EnterArea(HardwareId.Cpu);
            var actor = _arena.Player;
            actor.Skills.Equip(0, new SkillDefinition
            {
                SkillId = 9001, ManaCost = 0f, BaseCooldownTicks = 900,
                Damage = new DamageRequest { Flat = 1f, Type = DamageType.True },
            });
            Assert.IsTrue(actor.TryCastSkill(0).Succeeded);
            actor.ApplyStatus(StatusEffectId.Empower, 0.1f, durationTicksOverride: 900);
            actor.Shields.Grant("transient-test", 5f, _arena.Runner.TickIndex, 900);
            _arena.Attacker.QueueBurst(3, 0.7f);
            Assert.Greater(actor.Skills.CooldownRemaining(0), 0);
            Assert.IsTrue(actor.Status.Has(StatusEffectId.Empower));
            Assert.AreEqual(3, _arena.Attacker.PendingBurstShots);

            _arena.Procs.Grant(NeonVoid.Plugins.PluginCatalog.PeriodicBarrier(), out _);
            yield return _arena.Tick(2);
            Assert.Greater(_arena.Procs.TimerTicks("G05"), 0);

            // Leave the area through a failed mission, but without killing/reviving the
            // actor: the reset must not rely on the death path to clear these values.
            Assert.IsTrue(Flow.TryFail());
            Assert.IsEmpty(actor.Status.Instances, "status effects must end before hub relocation");
            Assert.AreEqual(0, actor.Shields.LayerCount);
            yield return _arena.Tick(2);
            Assert.AreEqual(MissionFlowPhase.Hub, Flow.Phase);
            Assert.AreEqual(0, _arena.Attacker.PendingBurstShots);
            Assert.IsFalse(actor.Status.Has(StatusEffectId.Empower));
            Assert.Greater(actor.Skills.CooldownRemaining(0), 0);
            Assert.AreEqual(0, _arena.Procs.TimerTicks("G05"));
            yield return _arena.Tick(2);
            Assert.AreEqual(0, _arena.Procs.TimerTicks("G05"),
                "mission-only timers must not restart while in the hub");
            _arena.Driver.RequestDash(Vector2.right);
            _arena.Attacker.QueueBurst(2, 0.7f);
            float health = actor.Health.Current, mana = actor.Mana.Current;
            var baseStats = actor.BaseStats;
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            Assert.AreEqual(9001, actor.Skills.SlotAt(0).SkillId);
            Assert.AreEqual(0, actor.Skills.CooldownRemaining(0));
            Assert.AreEqual(0, actor.Status.Instances.Count);
            Assert.AreEqual(0, actor.Shields.LayerCount);
            Assert.AreEqual(0, _arena.Procs.TimerTicks("G05"));
            Assert.AreEqual(0, _arena.Attacker.PendingBurstShots);
            Assert.AreEqual(0, _arena.Driver.State.DashCooldownTicksRemaining);
            Assert.IsFalse(_arena.Driver.IsDashing);
            Assert.AreEqual(health, actor.Health.Current);
            Assert.AreEqual(mana, actor.Mana.Current);
            Assert.AreEqual(baseStats.MaxHealth, actor.BaseStats.MaxHealth);
            yield return _arena.Tick(1);
            Assert.IsFalse(_arena.Driver.IsDashing, "banked dash crossed a mission boundary");
        }

        [UnityTest]
        public IEnumerator ADeathEndsInTheHubAndTheMissionCanBeRetried()
        {
            // [확정] docs/04 section 2: 1~3번째 사망은 잔여 복제를 차감하고 허브에서 재시도.
            yield return Hub();
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            yield return _arena.Tick(1);

            long firstRun = Flow.Run.Identity.RunId;
            yield return EnterArea(HardwareId.Cpu);
            GameObject areaRoot = _motherboard.CurrentArea.Root;
            var retiredActors = areaRoot.GetComponentsInChildren<CombatActor>(true);
            Assert.IsNotEmpty(retiredActors);
            _arena.Attacker.enabled = false;
            var shot = ProjectilePool.Rent(_arena.Runner, "old area shot",
                _arena.Player.transform.position + Vector3.up * 20f, 0.3f, null);
            shot.Launch(_arena.Player, new DamageRequest { Flat = 1f, Type = DamageType.True },
                Vector3.right, 0f, 120, 1);
            bool left = false;
            _motherboard.AreaLeft += hardware =>
            {
                Assert.AreEqual(HardwareId.Cpu, hardware);
                Assert.IsFalse(areaRoot.activeSelf, "area remained active until deferred destruction");
                Assert.IsNull(_motherboard.CurrentArea);
                Assert.IsFalse(shot.gameObject.activeSelf, "old area projectile survived the transition");
                Assert.AreEqual(0, _arena.Runner.CountReceivers<CombatProjectile>());
                foreach (var actor in retiredActors)
                {
                    Assert.IsFalse(actor.isActiveAndEnabled, "retired actor can still receive ticks");
                    Assert.IsFalse(CombatActor.TryFindActive(actor.ActorId, out _),
                        "retired actor remains in the shared combat roster");
                }
                left = true;
            };

            PrototypeArena.Kill(_arena.Player);
            yield return _arena.Tick(4);

            Assert.IsTrue(left, "the area retirement event was not emitted");
            Assert.AreEqual(MissionFlowPhase.Hub, Flow.Phase);
            Assert.AreEqual(MissionPhase.Failed, Flow.Run.Phase);
            Assert.IsTrue(areaRoot == null, "the failed mission's area is still in the scene");
            Assert.Less(Vector3.Distance(PlayerFlat, HubAt), 5f, "the player did not come back to the hub");

            // One clone spent, and the retry is a new run.
            Assert.AreEqual(
                VaccineSaveState.DesignStartingCopies - 1, _store.Snapshot.vaccine.copiesRemaining,
                "the death did not cost a clone");

            var hud = AddHud();
            hud.Configure(_arena.Player, _motherboard, null, _hub,
                _saveObject.GetComponent<VaccineSaveDirector>(), _arena.DeathDirector);
            Assert.AreEqual(NeonVoid.UI.DeathScreenPhase.Settled, hud.GatherDeath().Phase);
            Assert.IsTrue(_arena.Player.IsAlive);
            Assert.IsTrue(_arena.PlayerObject.GetComponent<CharacterController>().enabled);
            // Escape under the result card used to open a menu nobody could see, which then
            // swallowed the card's only button.
            hud.ToggleSettings();
            Assert.IsFalse(hud.SettingsOpen, "the menu opened underneath the death card");
            hud.ContinueAfterDeath();
            Assert.IsFalse(hud.GatherDeath().Shown);
            hud.ContinueAfterDeath();
            Assert.IsFalse(hud.GatherDeath().Shown);
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission), "the hub would not allow a retry");
            yield return _arena.Tick(1);
            Assert.AreNotEqual(firstRun, Flow.Run.Identity.RunId, "the retry reused the failed run's id");
            Assert.AreEqual(RunDeathPhase.Alive, _arena.DeathDirector.Ledger.Phase);
            Assert.AreEqual(1, Flow.Run.MissionLevel);
            Assert.AreEqual(0L, Flow.Run.MissionXp);
            Assert.IsFalse(hud.GatherDeath().Shown);
            Assert.IsTrue(_arena.PlayerObject.GetComponent<CharacterController>().enabled);
        }

        [UnityTest]
        public IEnumerator FailedRunAllocationKeepsCommittedDeathAndDoesNotStartFallbackMission()
        {
            yield return Hub();
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            yield return EnterArea(HardwareId.Cpu);
            PrototypeArena.Kill(_arena.Player);
            yield return _arena.Tick(4);
            Assert.AreEqual(MissionFlowPhase.Hub, Flow.Phase);
            var deaths = _arena.DeathDirector;
            Assert.AreEqual(RunDeathPhase.Committed, deaths.Ledger.Phase);
            var receipt = deaths.Ledger.RegisteredDeathId;
            long priorRun = Flow.Run.Identity.RunId;
            long allocated = _store.Snapshot.runsStarted;
            int remaining = _store.Snapshot.vaccine.copiesRemaining;
            var lastVerified = _store.Snapshot;
            string backupBefore = File.ReadAllText(_store.Layout.BackupPath);

            // Fault injection into this test's temporary store only, not a real player save.
            // A connected store must detect the on-disk change and refuse the next allocation.
            File.WriteAllText(_store.Layout.SnapshotPath, "invalid snapshot after death");
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("no run id could be allocated"));
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("has no run id"));
            Assert.IsFalse(_hub.TryUseTerminal(HubTerminalKind.Mission));
            Assert.AreEqual(MissionFlowPhase.Hub, Flow.Phase);
            Assert.AreEqual(priorRun, Flow.Run.Identity.RunId);
            Assert.AreEqual(1, _arena.Mission.MissionsBegun);
            Assert.IsNull(_store.Snapshot, "halted store must not expose an unverified snapshot");
            Assert.AreEqual(allocated, lastVerified.runsStarted);
            Assert.AreEqual(remaining, lastVerified.vaccine.copiesRemaining);
            Assert.AreEqual("invalid snapshot after death", File.ReadAllText(_store.Layout.SnapshotPath));
            Assert.AreEqual(backupBefore, File.ReadAllText(_store.Layout.BackupPath));
            var hud = AddHud();
            hud.Configure(_arena.Player, _motherboard, null, _hub,
                _saveObject.GetComponent<VaccineSaveDirector>(), deaths);
            var death = hud.GatherDeath();
            Assert.AreEqual(NeonVoid.UI.DeathScreenPhase.Settled, death.Phase);
            Assert.IsFalse(death.NumbersKnown, "unavailable save must not be presented as zero clones");
            Assert.IsFalse(death.LastChance);
            Assert.AreEqual(RunDeathPhase.Committed, deaths.Ledger.Phase);
            Assert.AreEqual(receipt, deaths.Ledger.RegisteredDeathId);
            Assert.IsTrue(deaths.VaccineSurvivedCommit);
            Assert.IsFalse(deaths.ResultDismissed);
            Assert.IsTrue(_arena.Player.IsAlive);
            Assert.AreEqual(SaveStoreState.Halted, _store.State);
        }

        [UnityTest]
        public IEnumerator EachMissionGetsItsOwnBoard()
        {
            // The board is the run's, not the scene's. Taken in Awake it would have been the
            // board of the absent run - 쉬움 보장 included - and every mission would inherit it.
            yield return Hub();
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            yield return _arena.Tick(2);

            MissionBoardPlan first = _motherboard.Board;
            Assert.GreaterOrEqual(first.EasyCount, 1, "[확정] 최소 하나 Easy");

            yield return EnterArea(HardwareId.Cpu);
            yield return ClearTheStandingArea();
            Assert.IsTrue(Flow.TryExtract(NoLearns), Flow.LastRefusal);
            yield return _arena.Tick(3);

            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            yield return _arena.Tick(2);

            Assert.GreaterOrEqual(_motherboard.Board.EasyCount, 1, "[확정] 최소 하나 Easy, every mission");
            Assert.AreEqual(
                NeonVoid.Core.DesignConstants.HardwareCount, _motherboard.Board.Count,
                "the second mission's board is not a whole board");
        }
    
        // --- 세션의 두 번째 사망 ---------------------------------------------------------

        /// <summary>
        /// Puts the player back on their feet by hand.
        /// <para>
        /// Only for the test where nothing can commit: the game revives the vaccine after the
        /// write that spends the clone, so a death that never commits leaves it down - which is
        /// correct, and is the state that test is about.
        /// </para>
        /// </summary>
        private void PutThePlayerBackOnTheirFeet()
        {
            CombatStats stats = PrototypeArena.PlayerStats();
            stats.MaxHealth = 1_000_000f;
            _arena.Player.Configure(PrototypeArena.PlayerTeam, stats);

            // ActorDeathReaction parks the body: controller off, colliders off. A revive has to
            // undo that, and listing it here is also the clearest statement of what the missing
            // one will have to do.
            var controller = _arena.PlayerObject.GetComponent<CharacterController>();
            if (controller != null)
                controller.enabled = true;

            Collider[] colliders = _arena.PlayerObject.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; ++i)
                colliders[i].enabled = true;

            Assert.IsTrue(_arena.Player.IsAlive, "the player is still down");
        }

        [UnityTest]
        public IEnumerator ASecondDeathInTheSameSessionCostsASecondClone()
        {
            // [확정] docs/04 section 2: 1~3번째 사망은 잔여 복제를 차감. The ledger holds the one
            // death that ends a run, and a session is a series of runs now - so a ledger that
            // was never cleared answered the second mission's death with RejectedRunAlreadyEnded
            // and charged nothing for it.
            yield return Hub();

            for (int mission = 1; mission <= 2; ++mission)
            {
                Assert.IsTrue(
                    _hub.TryUseTerminal(HubTerminalKind.Mission), $"mission {mission} would not begin");
                yield return _arena.Tick(1);
                yield return EnterArea(HardwareId.Cpu);

                PrototypeArena.Kill(_arena.Player);
                yield return _arena.Tick(4);

                Assert.AreEqual(MissionPhase.Failed, Flow.Run.Phase, $"mission {mission} did not fail");
                Assert.AreEqual(
                    VaccineSaveState.DesignStartingCopies - mission, _store.Snapshot.vaccine.copiesRemaining,
                    $"death {mission} did not cost a clone");
                Assert.AreEqual(
                    mission, _store.Snapshot.vaccine.deathCount, $"death {mission} was not recorded");

                // [확정] docs/04 section 2: 허브에서 재시도. The retry is the vaccine standing up
                // again, and it happens on the commit that spent the clone - not on the return
                // to the hub, which has not been paid for yet.
                Assert.IsTrue(
                    _arena.Player.IsAlive,
                    $"after death {mission} the vaccine was not revived, so the retry begins with a corpse");
                Assert.AreEqual(
                    _arena.Player.Health.Max, _arena.Player.Health.Current,
                    $"after death {mission} the vaccine stood up on partial health");
            }
        }

        [UnityTest]
        public IEnumerator TheFourthDeathLeavesTheVaccineDown()
        {
            // [확정] docs/04 section 2: 4번째 사망은 영구 파기. Whether this death was the fourth
            // is in permanent state and nowhere else, so the revive is decided by the
            // acknowledgement rather than by anything the scene can see.
            yield return Hub();

            int deaths = 0;
            while (_store.Snapshot.vaccine.alive)
            {
                ++deaths;
                Assert.IsTrue(
                    _hub.TryUseTerminal(HubTerminalKind.Mission), $"mission {deaths} would not begin");
                yield return _arena.Tick(1);
                yield return EnterArea(HardwareId.Cpu);

                PrototypeArena.Kill(_arena.Player);
                yield return _arena.Tick(4);

                Assert.Less(deaths, 10, "the vaccine never ran out of clones");
            }

            Assert.AreEqual(
                VaccineSaveState.DesignStartingCopies + 1, deaths,
                "the vaccine was destroyed on a different death than the fourth");
            Assert.AreEqual(0, _store.Snapshot.vaccine.copiesRemaining);
            Assert.IsFalse(
                _arena.Player.IsAlive, "a destroyed vaccine was put back on its feet");
            long allocated = _store.Snapshot.runsStarted;
            long finalRun = Flow.Run.Identity.RunId;
            Assert.IsFalse(_hub.TryUseTerminal(HubTerminalKind.Mission), "destroyed vaccine restarted");
            Assert.AreEqual(allocated, _store.Snapshot.runsStarted);
            Assert.AreEqual(finalRun, Flow.Run.Identity.RunId);
            Assert.AreEqual(RunDeathPhase.Committed, _arena.DeathDirector.Ledger.Phase);
            Assert.IsFalse(_arena.DeathDirector.VaccineSurvivedCommit);
        }

        [UnityTest]
        public IEnumerator NoMissionBeginsWhileADeathIsStillUnsettled()
        {
            // [확정] CLAUDE.md: 보상/사망/철수는 저장 커밋 승인 후 UI 및 게임 상태 확정. With no
            // save connected the death stays in AwaitingCommit forever, which is exactly the
            // state a failed or slow write produces - and the hub used to hand out the next
            // mission on top of it.
            yield return Hub(connectSave: false);

            RunDeathDirector deaths = _arena.DeathDirector;
            Assert.IsFalse(deaths.HasCommitService, "this test needs a death nothing can commit");

            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission), "the first mission would not begin");
            yield return _arena.Tick(1);
            yield return EnterArea(HardwareId.Cpu);

            PrototypeArena.Kill(_arena.Player);
            yield return _arena.Tick(4);

            Assert.AreEqual(RunDeathPhase.AwaitingCommit, deaths.Ledger.Phase);
            Assert.AreEqual(MissionFlowPhase.Hub, Flow.Phase, "the failed mission did not end in the hub");

            PutThePlayerBackOnTheirFeet();

            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("still AwaitingCommit"));
            Assert.IsFalse(
                _hub.TryUseTerminal(HubTerminalKind.Mission),
                "a new mission began on top of a death nobody had paid for");
        }
    
        // --- what the HUD says you are standing next to -----------------------------------

        [UnityTest]
        public IEnumerator ThePromptNamesTheTerminalInReachAndSaysWhenOneIsNotReady()
        {
            // The prompt is the only thing in the build that tells a player what a pillar is.
            // Asserted on the controller's own model rather than the panel, which
            // HudPlayModeTests covers - here the question is whether it reads the hub right.
            yield return Hub();

            // Left inactive on purpose: this test is about what the controller READS, and an
            // active one would also try to draw, which needs the real document. The panel half
            // is HudPlayModeTests, which loads it.
            var hudObject = new GameObject("HUD Model");
            hudObject.SetActive(false);
            hudObject.AddComponent<UnityEngine.UIElements.UIDocument>();
            var hud = hudObject.AddComponent<NeonVoid.UI.HudController>();
            hud.Configure(_arena.Player, _motherboard, null, _hub);

            try
            {
                StandOn(HubAt);
                yield return _arena.Tick(1);
                Assert.IsFalse(
                    hud.GatherPrompt().HasSubject,
                    "the middle of the hub offered something to use");

                StandOn(_hub.Terminal(HubTerminalKind.Mission).position);
                yield return _arena.Tick(1);

                NeonVoid.UI.HudPrompt mission = hud.GatherPrompt();
                Assert.AreEqual(HubTerminals.NameOf(HubTerminalKind.Mission), mission.Subject);
                Assert.IsTrue(mission.Available, "the 의뢰 터미널 works and the prompt said otherwise");

                // 스킬 장착 works now ([확정] D-009), so the prompt must say so.
                StandOn(_hub.Terminal(HubTerminalKind.Skills).position);
                yield return _arena.Tick(1);

                NeonVoid.UI.HudPrompt skills = hud.GatherPrompt();
                Assert.AreEqual(HubTerminals.NameOf(HubTerminalKind.Skills), skills.Subject);
                Assert.IsTrue(skills.Available, "스킬 장착 is connected and the prompt said otherwise");

                // 보관 DB works since 2026-11-23, so the prompt offers it like the others.
                StandOn(_hub.Terminal(HubTerminalKind.Database).position);
                yield return _arena.Tick(1);

                NeonVoid.UI.HudPrompt database = hud.GatherPrompt();
                Assert.AreEqual(HubTerminals.NameOf(HubTerminalKind.Database), database.Subject);
                Assert.IsTrue(database.Available, "보관 DB is connected and the prompt said otherwise");
                Assert.IsEmpty(HubTerminals.PendingLabel(HubTerminalKind.Database));
            }
            finally
            {
                UnityEngine.Object.Destroy(hudObject);
            }
        }
    
        // --- 백신 성장 터미널 화면 ----------------------------------------------------------

        /// <summary>Inactive model for direct reads; an active HUD requires the shipped assets.</summary>
        private NeonVoid.UI.HudController AddHud(bool active = false, NeonVoid.Plugins.RewardDirector rewards = null)
        {
            _hudObject = new GameObject("HUD Model");
            _hudObject.SetActive(false);
            var document = _hudObject.AddComponent<UnityEngine.UIElements.UIDocument>();
#if UNITY_EDITOR
            if (active)
            {
                const string uxmlPath = "Assets/_NeonVoid/Runtime/UI/NeonVoidHud.uxml";
                const string panelPath = "Assets/_NeonVoid/UI/NeonVoidPanelSettings.asset";
                document.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.VisualTreeAsset>(uxmlPath);
                document.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(panelPath);
                Assert.IsNotNull(document.visualTreeAsset, uxmlPath);
                Assert.IsNotNull(document.panelSettings, panelPath);
            }
#endif
            var hud = _hudObject.AddComponent<NeonVoid.UI.HudController>();
            hud.Configure(_arena.Player, _motherboard, null, _hub, rewardDirector: rewards);
            if (active) _hudObject.SetActive(true);
            return hud;
        }

#if UNITY_EDITOR
        // Like HudPlayModeTests, these cases exercise the shipped editor-loaded UI assets.
        [UnityTest]
        public IEnumerator TheGrowthTerminalScreenOpensAtTheTerminalAndNowhereElse()
        {
            // docs/00 section 6 makes the hub 실제 3D 공간, so this is what a terminal shows the
            // player standing at it, not a menu that can be opened anywhere.
            yield return Hub();
            NeonVoid.UI.HudController hud = AddHud(active: true);

            Assert.IsFalse(
                hud.GatherGrowth().Shown,
                "the terminal's screen was up in the middle of the hub");

            StandOn(_hub.Terminal(HubTerminalKind.Growth).position);
            yield return _arena.Tick(1);
            Assert.IsFalse(hud.GatherGrowth().Shown, "approaching should only show the interaction prompt");
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Growth));

            NeonVoid.UI.GrowthSheet sheet = hud.GatherGrowth();
            Assert.IsTrue(sheet.Shown, "using the terminal showed nothing");
            Assert.AreEqual(StatInvestments.All.Length, sheet.Rows.Count);
            Assert.IsTrue(sheet.CanInvest, "the save is connected in this fixture");

            // With no points earned yet nothing is offered, which is its own correct answer.
            Assert.AreEqual(0, sheet.UnusedPoints);
            for (int i = 0; i < sheet.Rows.Count; ++i)
                Assert.IsFalse(sheet.Rows[i].Affordable, $"{sheet.Rows[i].Name} offered a free point");

            hud.CloseGrowthScreen();
            Assert.IsFalse(hud.GatherGrowth().Shown, "closing left the growth screen active");
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Growth));

            // An external move away also invalidates the terminal session.
            StandOn(HubAt);
            yield return _arena.Tick(1);
            Assert.IsFalse(hud.GatherGrowth().Shown);
        }

        [UnityTest]
        public IEnumerator ThePreviewOnTheTerminalIsWhatThePurchaseActuallyProduces()
        {
            // [확정] docs/05 section 2 asks for 구매 전후 값 and forbids 저장 전 값 확정 표시.
            // The test the screen has to pass is that the 구매 후 값 it showed is the number the
            // player ends up with - read back from the file, not from the panel.
            yield return Hub();
            _store.Snapshot.vaccine.unusedStatPoints = 6;
            PersistFixture();
            NeonVoid.UI.HudController hud = AddHud(active: true);

            StandOn(_hub.Terminal(HubTerminalKind.Growth).position);
            yield return _arena.Tick(1);
            Assert.IsFalse(hud.GatherGrowth().Shown, "approaching should only show the interaction prompt");
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Growth));

            NeonVoid.UI.GrowthSheet before = hud.GatherGrowth();
            Assert.IsTrue(before.Shown);
            NeonVoid.UI.GrowthSheetRow row = default;
            for (int i = 0; i < before.Rows.Count; ++i)
            {
                if (before.Rows[i].Stat == InvestableStat.PhysicalArmor)
                    row = before.Rows[i];
            }

            Assert.IsTrue(row.Affordable, "방어력 could not be bought in this fixture");
            Assert.IsNotEmpty(row.CurrentReduction, "방어력 showed no 실제 방어감소율");
            string promised = row.Preview;
            string promisedReduction = row.PreviewReduction;

            Assert.IsTrue(
                _growth.TryInvest(InvestableStat.PhysicalArmor), _growth.LastRefusal);
            yield return _arena.Tick(1);

            NeonVoid.UI.GrowthSheet after = hud.GatherGrowth();
            Assert.IsTrue(after.Shown);
            bool foundPurchasedRow = false;
            for (int i = 0; i < after.Rows.Count; ++i)
            {
                if (after.Rows[i].Stat != InvestableStat.PhysicalArmor)
                    continue;

                foundPurchasedRow = true;
                Assert.AreEqual(
                    promised, after.Rows[i].Current,
                    "the terminal promised a value the purchase did not produce");
                Assert.AreEqual(
                    promisedReduction, after.Rows[i].CurrentReduction,
                    "the 실제 방어감소율 the terminal promised is not what was bought");
                Assert.AreEqual(1, after.Rows[i].Steps);
            }

            Assert.IsTrue(foundPurchasedRow, "the purchased armour row disappeared from the sheet");

            // And the player actually carries it, which is the point of the purchase.
            Assert.AreEqual(
                StatInvestments.ValueOf(_arena.Player.Stats, InvestableStat.PhysicalArmor),
                StatInvestments.ValueOf(
                    StatInvestments.Apply(_growth.Uninvested, _growth.Allocation),
                    InvestableStat.PhysicalArmor),
                0.001f);
        }

        [UnityTest]
        public IEnumerator WithNoPermanentWritesTheTerminalOffersNothingAndSaysWhy()
        {
            // The default since D-020. A terminal whose buttons silently did nothing would read
            // as broken; the actual reason is that the save is not committing.
            yield return HubWithoutPermanentWrites();
            NeonVoid.UI.HudController hud = AddHud(active: true);

            StandOn(_hub.Terminal(HubTerminalKind.Growth).position);
            yield return _arena.Tick(1);
            Assert.IsFalse(hud.GatherGrowth().Shown, "approaching should only show the interaction prompt");
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Growth));

            NeonVoid.UI.GrowthSheet sheet = hud.GatherGrowth();
            Assert.IsTrue(sheet.Shown, "the terminal showed nothing at all");
            Assert.IsFalse(sheet.CanInvest);
            Assert.IsNotEmpty(sheet.Unavailable);

            for (int i = 0; i < sheet.Rows.Count; ++i)
                Assert.IsFalse(sheet.Rows[i].Affordable, $"{sheet.Rows[i].Name} offered a purchase");
        }
    
#endif

        // --- 보상 화면 -------------------------------------------------------------------------

        /// <summary>A reward director over this test's mission, built after the flow exists.</summary>
        private NeonVoid.Plugins.RewardDirector Rewards()
        {
            _rewardObject = new GameObject("Reward Director");
            _rewardObject.SetActive(false);
            var rewards = _rewardObject.AddComponent<NeonVoid.Plugins.RewardDirector>();
            rewards.Configure(_arena.Mission, _motherboard, _arena.Procs);
            _rewardObject.SetActive(true);
            return rewards;
        }

        private static void DismissLevelRewards(NeonVoid.Plugins.RewardSession session)
        {
            while (session.IsOpen && session.RewardLevel > 0) session.Dismiss();
        }

        [UnityTest]
        public IEnumerator NewlyAcquiredFieldSkillCannotRepeatAndRestoresHubSlotsOnFailure()
        {
            yield return Hub();
            var first = PrototypeArena.SkillFrom("skill.test_original",
                new SkillDefinition { SkillId = 9901, BaseCooldownTicks = 120 },
                new SkillShape { Kind = SkillEffectKind.None }, default);
            var second = PrototypeArena.SkillFrom("skill.test_field",
                new SkillDefinition { SkillId = 9902, BaseCooldownTicks = 120 },
                new SkillShape { Kind = SkillEffectKind.None }, default);
            try
            {
                _arena.Caster.Equip(0, first);
                Assert.IsFalse(_arena.Caster.TryAcquireFieldSkill(_arena.Mission, second, 0));
                Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
                yield return EnterArea(HardwareId.Cpu);
                Assert.IsFalse(_arena.Caster.TryAcquireFieldSkill(_arena.Mission, first, 1));
                Assert.IsFalse(_arena.Caster.TryAcquireFieldSkill(_arena.Mission, second, -1));
                Assert.IsTrue(_arena.Caster.TryAcquireFieldSkill(_arena.Mission, second, 0));
                Assert.AreSame(second, _arena.Caster.SlotAsset(0));
                Assert.AreEqual(9902, _arena.Player.Skills.SlotAt(0).SkillId);
                Assert.IsFalse(_arena.Caster.TryAcquireFieldSkill(_arena.Mission, second, 1));
                Assert.IsFalse(_arena.Caster.TryAcquireFieldSkill(_arena.Mission, first, 1));
                Assert.IsTrue(Flow.TryFail());
                Assert.AreSame(first, _arena.Caster.SlotAsset(0));
                Assert.AreEqual(9901, _arena.Player.Skills.SlotAt(0).SkillId);
            }
            finally
            {
                UnityEngine.Object.Destroy(first);
                UnityEngine.Object.Destroy(second);
            }
        }

        [UnityTest]
        public IEnumerator MultiLevelXpQueuesEveryRewardBeforePurification()
        {
            yield return Hub();
            var rewards = Rewards();
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            yield return EnterArea(HardwareId.Cpu);
            _arena.Attacker.enabled = false;
            var run = Flow.Run;
            int previous = run.MissionLevel;
            int revision = _store.Snapshot.snapshotRevision;
            Assert.IsTrue(run.TryAwardMissionXp(run.MissionLevels.CumulativeXpForLevel(previous + 3) - run.MissionXp));
            Assert.AreEqual(previous + 1, rewards.Session.RewardLevel);
            Assert.AreEqual(2, rewards.Session.PendingCount);
            var first = rewards.Session.Screen;
            yield return ClearTheStandingArea();
            Assert.AreSame(first, rewards.Session.Screen);
            Assert.AreEqual(run.MissionLevel - previous, rewards.Session.PendingCount);
            for (int level = previous + 1; level <= run.MissionLevel; level++)
            {
                Assert.AreEqual(level, rewards.Session.RewardLevel);
                rewards.Session.Dismiss();
            }
            Assert.IsTrue(rewards.Session.IsOpen);
            Assert.AreEqual(0, rewards.Session.RewardLevel);
            Assert.AreEqual(0, rewards.Session.PendingCount);
            Assert.Greater(_store.Snapshot.snapshotRevision, revision, "purification commit remains separate");
            rewards.Session.Dismiss();
            Assert.IsFalse(rewards.Session.IsOpen);
        }

        [UnityTest]
        public IEnumerator PurifyingAnAreaOpensARewardScreen()
        {
            // [확정] docs/01 ties a 보상 화면 to a 정화, and MissionFlow raises it after the
            // purification is committed - never for one that was not written.
            yield return Hub();
            NeonVoid.Plugins.RewardDirector rewards = Rewards();
            yield return _arena.Tick(1);

            // A stale presentation session must reset synchronously when the run is accepted.
            rewards.Session.Open(999L, new NeonVoid.Plugins.RewardConditions(
                NeonVoid.Plugins.RewardDifficulty.Normal, 1, 0f), 123u);
            Assert.IsTrue(rewards.Session.IsOpen);
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission), "the mission did not begin");
            Assert.IsFalse(rewards.Session.IsOpen, "mission start must clear the old screen before the next frame");
            Assert.AreEqual(0, rewards.Session.ScreensThisMission);
            yield return _arena.Tick(1);

            Assert.IsFalse(rewards.Session.IsOpen, "a screen was open before anything was purified");

            yield return EnterArea(HardwareId.Cpu);
            yield return ClearTheStandingArea();
            yield return _arena.Tick(1);

            DismissLevelRewards(rewards.Session);
            Assert.IsTrue(rewards.Session.IsOpen, "정화를 끝냈는데 보상 화면이 안 열렸다");
            Assert.AreEqual(
                NeonVoid.Core.DesignConstants.RewardCardSlots, rewards.Session.Screen.Cards.Count);
            Assert.AreEqual(
                NeonVoid.Core.DesignConstants.InitialRewardRerolls, rewards.Session.RerollsLeft);
        }

        [UnityTest]
        public IEnumerator ChallengeRewardCannotReplaceAnotherScreenOrBeClaimedTwice()
        {
            yield return Hub();
            var rewards = Rewards();
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            yield return EnterArea(HardwareId.Cpu);
            Assert.IsFalse(rewards.TryOpenChallenge(HardwareId.Gpu));
            var conditions = new NeonVoid.Plugins.RewardConditions(
                NeonVoid.Plugins.RewardDifficulty.Normal, 0, 0f);
            rewards.Session.Open(Flow.Run.Identity.RunId, conditions, 123u);
            var original = rewards.Session.Screen;
            Assert.IsFalse(rewards.TryOpenChallenge(HardwareId.Cpu));
            Assert.AreSame(original, rewards.Session.Screen);
            rewards.Session.Dismiss();
            int rerolls = rewards.Session.RerollsLeft;
            int revision = _store.Snapshot.snapshotRevision;
            Assert.IsTrue(rewards.TryOpenChallenge(HardwareId.Cpu));
            Assert.IsTrue(rewards.Session.IsChallenge);
            Assert.AreEqual(rerolls, rewards.Session.RerollsLeft);
            int offered = rewards.Session.ScreensThisMission;
            int slot = -1;
            for (int i = 0; i < rewards.Session.Screen.Cards.Count; i++)
                if (!rewards.Session.Screen.Cards[i].IsEmpty) { slot = i; break; }
            Assert.GreaterOrEqual(slot, 0);
            Assert.IsTrue(rewards.Session.Pick(slot).Ok);
            Assert.IsFalse(rewards.Session.IsChallenge);
            Assert.IsFalse(rewards.TryOpenChallenge(HardwareId.Cpu));
            Assert.AreEqual(offered, rewards.Session.ScreensThisMission);
            Assert.AreEqual(revision, _store.Snapshot.snapshotRevision);
            yield return ClearTheStandingArea();
            Assert.IsTrue(rewards.Session.IsOpen);
            Assert.IsFalse(rewards.Session.IsChallenge);
            DismissLevelRewards(rewards.Session);
            Assert.AreEqual(offered + Flow.Run.MissionLevel - 1 + 1, rewards.Session.ScreensThisMission);
        }

        [UnityTest]
        public IEnumerator TakingACardPutsItOnThePlayerForTheRestOfTheMission()
        {
            // [확정] docs/04 section 1: 임시 플러그인 is 의뢰 상태. It reaches the loadout and
            // nothing is written to the save until 철수.
            yield return Hub();
            NeonVoid.Plugins.RewardDirector rewards = Rewards();
            yield return _arena.Tick(1);

            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            yield return _arena.Tick(1);
            yield return EnterArea(HardwareId.Cpu);
            yield return ClearTheStandingArea();
            yield return _arena.Tick(1);

            DismissLevelRewards(rewards.Session);
            int before = _arena.Procs.Loadout.Count;
            int revisionBefore = _store != null ? _store.Snapshot.snapshotRevision : 0;

            string taken = rewards.Session.Screen.Cards[0].Definition.ProposalId;
            int levelBefore = _arena.Procs.Loadout.LevelOf(taken);
            NeonVoid.Plugins.RewardResult result = rewards.Session.Pick(0);

            Assert.IsTrue(result.Ok, result.Detail);
            Assert.IsFalse(rewards.Session.IsOpen);
            Assert.IsTrue(_arena.Procs.Loadout.Carries(taken));

            // A duplicate upgrades the carried card in place. A new G15 may also add a rare.
            Assert.AreEqual(levelBefore + 1, _arena.Procs.Loadout.LevelOf(taken));
            int expected = before + (levelBefore == 0 ? 1 : 0) +
                (_arena.Procs.Loadout.LastRareBonus.Length > 0 ? 1 : 0);
            Assert.AreEqual(expected, _arena.Procs.Loadout.Count);

            if (_store != null)
            {
                Assert.AreEqual(
                    revisionBefore, _store.Snapshot.snapshotRevision,
                    "카드 하나 받는 것이 영구 저장을 건드렸다");
            }

            yield return _arena.Tick(1);
        }

        private static int FindRewardSlot(NeonVoid.Plugins.RewardSession session, long runId, string proposalId)
        {
            // Deterministically exercise the real director-owned session, without depending
            // on a particular random offer. These extra screens exist only in this fixture.
            var conditions = new NeonVoid.Plugins.RewardConditions(
                NeonVoid.Plugins.RewardDifficulty.Normal, 1, 0f);
            for (uint seed = 1; seed <= 256; ++seed)
            {
                var screen = session.Open(runId, conditions, seed);
                for (int i = 0; i < screen.Cards.Count; ++i)
                    if (!screen.Cards[i].IsEmpty && screen.Cards[i].Definition.ProposalId == proposalId)
                        return i;
            }
            Assert.Fail("could not offer " + proposalId);
            return -1;
        }

        [UnityTest]
        public IEnumerator RewardAcquisitionAndUpgradePublishMovementImmediately()
        {
            yield return Hub();
            var rewards = Rewards();
            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            _arena.Attacker.enabled = false;
            yield return _arena.Tick(1);
            yield return EnterArea(HardwareId.Cpu);
            yield return ClearTheStandingArea();
            yield return _arena.Tick(1);

            DismissLevelRewards(rewards.Session);
            var procs = _arena.Procs;
            // The prototype starts with G02. Isolate the acquisition before testing its upgrade.
            procs.Loadout.Clear();
            procs.PushPassivesToOwner();
            Assert.IsFalse(procs.Loadout.Carries("G02"));
            float initial = _arena.Player.MoveSpeedMultiplier;
            int revision = _store.Snapshot.snapshotRevision;
            long runId = Flow.Run.Identity.RunId;
            int slot = FindRewardSlot(rewards.Session, runId, "G02");
            Assert.IsTrue(rewards.Session.Pick(slot).Ok);
            Assert.AreEqual(1, procs.Loadout.LevelOf("G02"));
            float acquired = _arena.Player.MoveSpeedMultiplier;
            Assert.Greater(acquired, initial, "the accepted reward must publish stats before returning");
            Assert.IsFalse(rewards.Session.IsOpen);
            Assert.IsFalse(rewards.Session.Pick(slot).Ok, "the same screen must not grant twice");

            slot = FindRewardSlot(rewards.Session, runId, "G02");
            Assert.IsTrue(rewards.Session.Pick(slot).Ok);
            Assert.AreEqual(2, procs.Loadout.LevelOf("G02"));
            Assert.Greater(_arena.Player.MoveSpeedMultiplier, acquired, "upgrade must publish the new level");
            Assert.AreEqual(revision, _store.Snapshot.snapshotRevision);
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator RewardAndExtractionOwnInputAndPadCanRearmAfterCancel()
        {
            yield return Hub();
            var rewards = Rewards();
            // The missing input asset is deliberate: the test checks modal ownership,
            // while the real router's key/command sampling is covered by input tests.
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("InputActionAsset"));
            var router = _arena.PlayerObject.AddComponent<NeonVoid.Player.PlayerInputRouter>();
            var hud = AddHud(active: true, rewards: rewards);

            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            yield return _arena.Tick(1);
            yield return EnterArea(HardwareId.Cpu);
            yield return ClearTheStandingArea();
            yield return _arena.Tick(1);
            Assert.IsTrue(hud.RewardOpen);
            Assert.IsTrue(router.CombatInputSuspended);

            int shots = 0;
            _arena.Attacker.ShotFired += _ => shots++;
            _arena.Attacker.enabled = true;
            yield return _arena.Tick(4);
            Assert.AreEqual(0, shots, "a modal must block new automatic volleys");

            var area = _motherboard.CurrentArea;
            StandOn(area.ExtractionPad.position);
            yield return _arena.Tick(DwellTicks + 1);
            Assert.IsTrue(area.Runtime.IsExtractionArmed);
            Assert.IsFalse(hud.ExtractOpen, "reward must have priority over extraction");
            while (hud.RewardOpen) hud.DismissReward();
            Assert.IsTrue(hud.ExtractOpen);
            Assert.IsTrue(router.CombatInputSuspended, "closing one modal must not unlock another");
            hud.KeepExploring();
            Assert.IsFalse(hud.ExtractOpen);
            Assert.IsFalse(router.CombatInputSuspended);
            yield return _arena.Tick(_arena.Attacker.IntervalTicks + 2);
            Assert.Greater(shots, 0, "automatic attacks must resume");
            _arena.Attacker.enabled = false;
            Assert.IsFalse(hud.ExtractOpen, "remaining on the pad must not immediately reopen it");

            StandOn(area.ExtractionPad.position + Vector3.right * 20f);
            area.Runtime.RequestExtraction();
            yield return _arena.Tick(2);
            Assert.IsFalse(area.Runtime.IsExtractionArmed);
            Assert.IsFalse(area.Runtime.IsExtractionRequested);
            Assert.AreEqual(MissionFlowPhase.InArea, Flow.Phase);
            StandOn(area.ExtractionPad.position);
            yield return _arena.Tick(DwellTicks + 1);
            Assert.IsTrue(hud.ExtractOpen);
            Assert.IsTrue(router.CombatInputSuspended);
            hud.enabled = false;
            Assert.IsFalse(router.CombatInputSuspended, "disabling the HUD must release its block");
        }
#endif

        [UnityTest]
        public IEnumerator TheHudDrawsWhateverTheScreenOffers()
        {
            yield return Hub();
            NeonVoid.Plugins.RewardDirector rewards = Rewards();
            yield return _arena.Tick(1);

            _hudObject = new GameObject("HUD Model");
            _hudObject.SetActive(false);
            _hudObject.AddComponent<UnityEngine.UIElements.UIDocument>();
            var hud = _hudObject.AddComponent<NeonVoid.UI.HudController>();
            hud.Configure(_arena.Player, _motherboard, null, _hub, rewardDirector: rewards);

            Assert.IsFalse(hud.RewardOpen);

            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            yield return _arena.Tick(1);
            yield return EnterArea(HardwareId.Cpu);
            yield return ClearTheStandingArea();
            yield return _arena.Tick(1);

            Assert.IsTrue(hud.RewardOpen, "화면이 열렸는데 HUD가 모른다");

            DismissLevelRewards(rewards.Session);
            NeonVoid.Plugins.RewardResult taken = hud.TakeReward(0);
            Assert.IsTrue(taken.Ok, taken.Detail);
            Assert.IsFalse(hud.RewardOpen, "카드를 받았는데 화면이 안 닫혔다");
        }

        [UnityTest]
        public IEnumerator AMissionThatEndsTakesItsRewardScreenWithIt()
        {
            // A card picked from a screen that outlived its mission is a reward for a run that
            // is over.
            yield return Hub();
            NeonVoid.Plugins.RewardDirector rewards = Rewards();
            yield return _arena.Tick(1);

            Assert.IsTrue(_hub.TryUseTerminal(HubTerminalKind.Mission));
            yield return _arena.Tick(1);
            yield return EnterArea(HardwareId.Cpu);
            yield return ClearTheStandingArea();
            yield return _arena.Tick(1);

            Assert.IsTrue(rewards.Session.IsOpen);

            Assert.IsTrue(Flow.TryFail(), Flow.LastRefusal);
            yield return _arena.Tick(1);

            Assert.IsFalse(rewards.Session.IsOpen, "의뢰가 끝났는데 보상 화면이 남아 있다");
        }
    }
}
