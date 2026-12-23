using System.Collections.Generic;
using NeonVoid.Combat;
using NeonVoid.Combat.Skills;
using NeonVoid.Core;
using NeonVoid.Missions;
using NeonVoid.Player;
using NeonVoid.Plugins;
using NeonVoid.Presentation;
using NeonVoid.Progression;
using NeonVoid.Progression.Save;
using UnityEngine;
using UnityEngine.UIElements;

namespace NeonVoid.UI
{
    /// <summary>
    /// Draws the combat HUD from the simulation, once per 60 Hz tick.
    /// <para>
    /// <b>On the logic tick, not in Update.</b> Everything shown here is simulation state, and
    /// a panel refreshed on the render frame would show a different number on a 144 Hz machine
    /// than on a 30 Hz one halfway through a tick. It costs nothing to be right: the tick is
    /// where the values change.
    /// </para>
    /// <para>
    /// Values are pushed straight onto the elements rather than bound. UI Toolkit's data
    /// binding is for state that changes predictably and is read in several places; this
    /// changes every tick, which is the case its own documentation says to set directly.
    /// </para>
    /// <para>
    /// <b>What it draws is only what is [확정].</b> Health, mana, 보호막, the three skill slots
    /// ([확정] docs/03 section 6), objective progress, the boss, 정화 and 철수 are all settled.
    /// The card-pick screen and the skill-equip screen are not drawn, because D-006/D-007 and
    /// D-009 have not been decided and a screen is how an undecided rule becomes real.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UIDocument))]
    public sealed class HudController : MonoBehaviour, ISimulationTickReceiver, INeonCursorModeSource
    {
        [Header("What it reads")]
        [Tooltip("The vaccine. Found by its PlayerSimulationDriver when left empty.")]
        [SerializeField] private CombatActor player;

        [Tooltip("The motherboard, which knows which area is standing. Found when left empty.")]
        [SerializeField] private MotherboardDirector motherboard;

        [Tooltip("An area runtime to read directly, for a scene with no motherboard.")]
        [SerializeField] private HardwareAreaRuntime area;

        [Tooltip("The 디펜더 허브, whose terminals the prompt names. Found when left empty.")]
        [SerializeField] private HubRuntime hub;

        [Tooltip(
            "The save, so the HUD can say whether this session is being written down. " +
            "Found when left empty.")]
        [SerializeField] private VaccineSaveDirector save;

        [Tooltip("The death ledger the 사망 화면 reads. Found when left empty.")]
        [SerializeField] private RunDeathDirector deaths;

        [Tooltip("음량, for the 설정 screen's sliders. Found when left empty.")]
        [SerializeField] private GameAudio gameAudio;

        [Tooltip("The 보상 화면's cards. Found when left empty.")]
        [SerializeField] private RewardDirector rewards;

        [Tooltip("Every skill the 장착 터미널 can offer. Found when left empty.")]
        [SerializeField] private SkillLibrary skillLibrary;

        [Tooltip("The three slots the terminal writes to. Found when left empty.")]
        [SerializeField] private PlayerSkillCaster caster;

        [Tooltip(
            "The key bindings, so the HUD prints the key the player actually has. " +
            "Found when left empty.")]
        [SerializeField] private InputBindingDirector bindings;

        [Header("Fallback labels")]
        [Tooltip(
            "Used only when no InputBindingDirector is present. The asset's own keys are the " +
            "real source; these exist so a scene without one still prints something.")]
        [SerializeField] private string[] skillKeys = { "Q", "E", "R" };

        [Tooltip("Fallback for 상호작용 when no InputBindingDirector is present.")]
        [SerializeField] private string interactKey = "F";

        [SerializeField] private bool showSessionMenuOnStart;
        private bool _sessionMenuPending;
        public bool SessionMenuOpen { get; private set; }
        private VisualElement _sessionMenu;
        private Button _sessionEnter, _sessionSettings, _sessionQuit, _sessionReopen, _sessionTitle;
        private UIDocument _document;
        private readonly HudMotion _motion = new HudMotion();
        private readonly CombatDamageOverlay _damageOverlay = new CombatDamageOverlay();
        private readonly ActorVitalsOverlay _actorVitals = new ActorVitalsOverlay();
        private AreaMinimap _areaMap;
        private bool _growthOpen;
        private int _growthBatch = 1, _growthCategory;
        private bool _growthResetPending;
        private DropdownField _growthQuantity, _growthFilter;
        private Button _growthResetCancel;
        private Label _growthSummary;
        private ProgressBar _growthBudget;
        private string _previewSkillKey;
        private TextField _skillSearch;
        private DropdownField _skillFilter;
        private Label _skillCount, _skillChange;
        private Button _skillEquipSelected;
        private string _skillQuery = string.Empty;
        private int _skillCategory;
        private string _skillActionKey;
        private VisualElement _skillPreview, _databaseFilters;
        private TextField _databaseSearch;
        private string _databaseQuery = string.Empty;
        private string _databaseMoveNotice = string.Empty;
        private DropdownField _databaseRarity, _databaseSort;
        private VisualElement _databaseDetail;
        private Label _databaseResults, _databasePageLabel;
        private Button _databasePrev, _databaseNext, _databaseMove;
        private string _databaseSelectedId;
        private PluginDatabaseRow? _databaseSelected;
        private int _databaseGrade, _databaseOrder, _databasePage;
        private const int DatabasePageSize = 30;
        private bool CanEditDatabase => database != null && _databaseOpen &&
            (hub == null || (InHub && hub.IsInReach(HubTerminalKind.Database)));
        private VisualElement _actorVitalsLayer;

        private Button _deathContinue, _deathRetry, _deathTitleButton;
        private readonly GraphicsSettingsPanel _graphics = new GraphicsSettingsPanel();
        private bool _graphicsTab;
        private readonly HudCombatDetails _combatDetails = new HudCombatDetails();
        private MissionRunDirector _mission;
        private SimulationRunner _runner;
        private PlayerInputRouter _router;

        private VisualElement _bossPanel;
        private Label _bossName;
        private ProgressBar _bossHealthBar;

        private VisualElement _shieldRow;
        private Label _shieldValue;
        private ProgressBar _healthBar;
        private ProgressBar _manaBar;

        private readonly VisualElement[] _skillSlots = new VisualElement[HudSnapshot.SkillSlots];
        private readonly ProgressBar[] _skillBars = new ProgressBar[HudSnapshot.SkillSlots];
        private readonly Label[] _skillKeyLabels = new Label[HudSnapshot.SkillSlots];

        private Label _saveNotice;

        private VisualElement _skillScreen;
        private Label _skillSubtitle;
        private VisualElement _skillSlotRow;
        private ScrollView _skillPool;
        private Label _skillMessage;
        private Button _skillClose;
        private string _skillSignature = string.Empty;
        private int _chosenSlot;

        private VisualElement _rewardScreen;
        private Label _rewardSubtitle;
        private VisualElement _rewardSlots;
        private Label _rewardRefusal;
        private Label _rewardRerolls;
        private Button _rewardDismiss;
        private string _rewardSignature = string.Empty;

        private VisualElement _extractScreen;
        private Label _extractSubtitle;
        private VisualElement _extractSlots;
        private Label _extractNote;
        private Label _extractCount;
        private Button _extractConfirm;
        private Button _extractCancel;
        private string _extractSignature = string.Empty;
        private HardwareAreaRuntime _drawnExtractArea;

        /// <summary>
        /// Set when the player answers 계속 탐색, cleared when they step off the pad. Without it
        /// the screen would come straight back on the next tick, because the pad is still armed
        /// and being armed is what opens it.
        /// </summary>
        private bool _extractDismissed;

        [SerializeField] private NeonVoid.Progression.PluginDatabaseDirector database;

        private VisualElement _databaseScreen;
        private Label _databaseSubtitle;
        private VisualElement _databaseSlots;
        private Label _databaseNote;
        private Label _databaseCounts;
        private Button _databaseClose;
        private bool _databaseOpen;
        private PluginHolding? _databaseFilter;

        private VisualElement _settingsVolumes;
        private readonly SliderInt[] _volumeSliders = new SliderInt[4];
        private readonly Label[] _volumeValues = new Label[4];
        private readonly Toggle[] _volumeMutes = new Toggle[4];
        private readonly VisualElement[] _volumeRows = new VisualElement[4];

        private VisualElement _settingsScreen;
        private Label _settingsMessage;
        private Label _settingsConflicts;
        private ScrollView _settingsRows;
        private Button _settingsReset;
        private Button _settingsClose;
        private string _settingsSignature = string.Empty;

        private VisualElement _growthPanel;
        private Label _growthPoints;
        private Label _growthUnavailable;
        private Button _growthRedistribute;
        private ScrollView _growthRows;
        private Label _growthRefusal;

        private VisualElement _deathScreen;
        private Label _deathTitle;
        private Label _deathStatus;
        private Label _deathDetail;
        private VisualElement _deathCounts;
        private Label _deathClones;
        private Label _deathRemaining;
        private VisualElement _deathUnsettled;
        private Label _deathNext;
        private Label _deathId;
        private string _deathSignature = string.Empty;

        private VisualElement _boardPanel;
        private VisualElement _boardRows;

        /// <summary>The rows currently drawn, so an unchanged board is not rebuilt every tick.</summary>

        private VisualElement _promptPanel;
        private Label _promptSubject;
        private Label _promptDetail;
        private ProgressBar _promptBar;
        private VisualElement _supplyChoices;
        private Button _supplyHeal, _supplyReroll;
        private VisualElement _supplySkillPanel;
        private Label _supplySkillName;
        private readonly Button[] _supplySkillSlots = new Button[Core.DesignConstants.ActiveSkillSlots];
        private string _shownSupplySkill;
        private VisualElement _onboardingPanel;
        private Label _onboardingTitle, _onboardingDetail, _sessionControls;
        private KeyBindingTable _sessionControlTable;
        private string _sessionControlText;
        private static readonly string[] SkillActions = { "Skill1", "Skill2", "Skill3" };
        private Button _sessionGuide;
        public bool OnboardingEnabled { get; private set; } = true;

        private VisualElement _areaPanel;
        private Label _areaName;
        private Label _areaObjectives;
        private VisualElement _purificationGauge;
        private ProgressBar _purificationBar;
        private VisualElement _extractionGauge;
        private ProgressBar _extractionBar;

        private VisualElement _boundHud;
        private VisualElement _invalidHud;
        private readonly List<System.Action> _unbindControls = new List<System.Action>();
        private bool _hasDrawnSnapshot;
        private HudSnapshot _drawnSnapshot;
        private readonly List<HudBoardRow> _drawnBoard = new List<HudBoardRow>();
        private IReadOnlyList<GrowthSheetRow> _drawnGrowthRows;
        private IReadOnlyList<PluginDatabaseRow> _drawnDatabaseRows;
        private PluginHolding? _drawnDatabaseFilter;
        private string _drawnDatabaseNote;
        private bool _drawnDatabaseCanMove;

        private const string Hidden = "hidden";
        private const string SaveNoticeFailure = "save-notice--failure";
        private const string DeathPending = "death--pending";
        private const string DeathFailed = "death--failed";
        private const string DeathDestroyed = "death--destroyed";
        private const string SettingsMessageFailure = "settings__message--failure";
        private const string VolumeSilent = "volume-row--silent";
        private const string SkillSlotChosen = "skill-slot--chosen";

        private const string KeyCapChanged = "key-row__cap--changed";
        private const string KeyCapListening = "key-row__cap--listening";
        private const string SkillReady = "skill--ready";
        private const string SkillEmpty = "skill--empty";
        private const string GaugeArmed = "area__gauge--armed";
        private const string PromptUnavailable = "prompt--unavailable";
        private const string BoardRowDone = "board-row--done";

        /// <summary>The last snapshot drawn. For a test, and for the debug overlay.</summary>
        public HudSnapshot Last { get; private set; }

        /// <summary>What the player could act on when the HUD last drew. For a test.</summary>
        public HudPrompt Prompt { get; private set; }

        /// <summary>
        /// The 메인보드 as the HUD last read it, or empty when the player is not on it.
        /// docs/01 section 1: 현재 임무 위험도/환경 패널.
        /// </summary>
        public IReadOnlyList<HudBoardRow> Board => _board;

        /// <summary>
        /// What the HUD last said about whether this session is being saved. Public so it can
        /// be read without a panel to draw it on.
        /// </summary>
        public HudSaveNotice SaveNotice { get; private set; }

        /// <summary>
        /// The 사망/파기 화면 as the HUD last read it. Public so what it would say can be
        /// checked without a panel to draw it on.
        /// </summary>
        public DeathScreenSnapshot Death { get; private set; }

        /// <summary>
        /// The 백신 성장 터미널's screen as the HUD last read it. Public so what it would say
        /// can be checked without a panel to draw it on.
        /// </summary>
        public GrowthSheet Growth { get; private set; }

        /// <summary>Whether the 설정 screen is up. docs/05 section 2's 설정/오류 복구.</summary>
        public bool SettingsOpen { get; private set; }
        private int _settingsClosedFrame = -1;

        // Read the ledger, not the last drawn snapshot: panel binding can fail
        // or lag behind a synchronous death/save/revive within a tick.
        private bool DeathOwnsInput => deaths != null && deaths.Ledger.HasRegisteredDeath &&
            !deaths.ResultDismissed;

        /// <summary>What the 설정 screen is waiting for, and what it last said.</summary>
        public KeyCapture Capture { get; private set; } = KeyCapture.Idle;

        private readonly List<HudBoardRow> _board = new List<HudBoardRow>();

        int ISimulationTickReceiver.TickOrder => SimulationRunner.Order.Effects + 10;

        /// <summary>Names what the HUD reads. The injection seam for a test.</summary>
        public void Configure(
            CombatActor vaccine,
            MotherboardDirector board = null,
            HardwareAreaRuntime areaRuntime = null,
            HubRuntime hubRuntime = null,
            VaccineSaveDirector saveDirector = null,
            RunDeathDirector deathDirector = null,
            InputBindingDirector bindingDirector = null,
            GameAudio gameAudio = null,
            RewardDirector rewardDirector = null,
            SkillLibrary library = null,
            PlayerSkillCaster skillCaster = null)
        {
            player = vaccine;
            motherboard = board;
            area = areaRuntime;
            hub = hubRuntime;
            save = saveDirector;
            deaths = deathDirector;
            bindings = bindingDirector;
            this.gameAudio = gameAudio;
            rewards = rewardDirector;
            skillLibrary = library;
            caster = skillCaster;
        }

        private void Awake()
        {
            _document = GetComponent<UIDocument>();
            // Coming from the title screen the slot was already chosen there, and the summary
            // this menu shows was on the slot card; opening it again would be the same question twice.
            _sessionMenuPending = showSessionMenuOnStart && !SaveSlotSelection.HasChoice;
            _mission = FindFirstObjectByType<MissionRunDirector>();

            if (player == null)
            {
                var driver = FindFirstObjectByType<Player.PlayerSimulationDriver>();
                player = driver != null ? driver.GetComponent<CombatActor>() : null;
            }

            if (motherboard == null)
                motherboard = FindFirstObjectByType<MotherboardDirector>();

            if (hub == null)
                hub = FindFirstObjectByType<HubRuntime>();

            if (save == null)
                save = FindFirstObjectByType<VaccineSaveDirector>();

            if (deaths == null)
                deaths = FindFirstObjectByType<RunDeathDirector>();

            if (bindings == null)
                bindings = FindFirstObjectByType<InputBindingDirector>();

            if (gameAudio == null)
                gameAudio = FindFirstObjectByType<GameAudio>();

            if (rewards == null)
                rewards = FindFirstObjectByType<RewardDirector>();

            if (database == null)
                database = FindFirstObjectByType<NeonVoid.Progression.PluginDatabaseDirector>();

            if (skillLibrary == null)
                skillLibrary = FindFirstObjectByType<SkillLibrary>();

            if (caster == null)
                caster = player != null ? player.GetComponent<PlayerSkillCaster>() : null;
        }

        private void OnEnable()
        {
            _graphics.Initialize(bindings != null ? bindings.Settings : null);
            _damageOverlay.Enable(gameObject.scene);
            if (hub != null)
            {
                hub.SkillTerminalUsed += OpenSkillScreen;
                hub.DatabaseTerminalUsed += OpenDatabaseScreen;
                hub.GrowthTerminalUsed += OpenGrowthScreen;
            }

            Bind();

            _runner = _runner != null ? _runner : FindFirstObjectByType<SimulationRunner>();
            if (_runner == null)
            {
                Debug.LogError($"{name}: no SimulationRunner, so the HUD would never update.", this);
                return;
            }

            _runner.Register(this);
            _runner.SetPaused(this, SettingsOpen);
            SuspendCombatInput(false);
        }

        private void OnDisable()
        {
            SessionMenuOpen = false;
            SettingsOpen = false;
            Capture = KeyCapture.Idle;
            if (_router != null) _router.CombatInputSuspended = false;
            // A disabled HUD must not leave the world frozen behind it.
            if (_runner != null) _runner.SetPaused(this, false);
            _graphics.Close();
            _damageOverlay.Disable();
            _actorVitals.Clear();
            _areaMap?.Render(null, null, true);
            UnbindHud();
            if (hub != null)
            {
                hub.SkillTerminalUsed -= OpenSkillScreen;
                hub.DatabaseTerminalUsed -= OpenDatabaseScreen;
                hub.GrowthTerminalUsed -= OpenGrowthScreen;
            }

            if (_runner != null)
                _runner.Unregister(this);
        }

        private void LateUpdate()
        {
            // 일시정지 (Python had one): the simulation stops while 설정 is open. The HUD
            // normally redraws on the tick, so while paused it redraws itself, or the settings
            // screen would stop responding along with the world.
            if (_runner != null)
            {
                _runner.SetPaused(this, SettingsOpen);
                if (_runner.IsPaused)
                    Redraw();
            }


            // Keyboard fallback for the result screen, even when the mouse cannot
            // reach the button. Never dismiss an uncommitted or final death.
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (!SettingsOpen && _settingsClosedFrame != Time.frameCount &&
                Death.Phase == DeathScreenPhase.Settled && keyboard != null &&
                (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
                ContinueAfterDeath();

            SuspendCombatInput(false);
            _graphics.Tick();
            var root = _document != null ? _document.rootVisualElement : null;
            ApplyAccessibility(root);
            bool covered = SessionMenuOpen || SettingsOpen || SkillScreenOpen || DatabaseOpen ||
                RewardOpen || ExtractOpen || Death.Shown || Growth.Shown;
            _damageOverlay.Render(root, covered);
            _actorVitals.Render(_actorVitalsLayer, player, covered);
            _areaMap?.Render(motherboard?.CurrentArea, player != null ? player.transform : null, covered);
            _motion.Tick(root?.Q("hud"), Time.unscaledDeltaTime);
        }

        public static void ApplyAccessibility(VisualElement root)
        {
            // Class changes only when the committed/preview setting changes. No layout
            // scaling of world geometry, camera, or shared PanelSettings assets.
            var hud = root?.Q("hud");
            Toggle(hud, "accessibility-large-text", PresentationOptions.LargeText);
            Toggle(hud, "accessibility-high-contrast", PresentationOptions.HighContrast);
        }

        void ISimulationTickReceiver.OnSimulationTick(long tickIndex) => Redraw();

        /// <summary>Gathers the world into a snapshot and writes it to the panel.</summary>
        public void Redraw()
        {
            // Modal ownership is independent of successful visual binding.
            SuspendCombatInput(false);
            if (!Bind())
                return;

            HudSnapshot snapshot = Gather();
            Last = snapshot;
            Draw(snapshot);
            _combatDetails.Draw(_boundHud, player, caster,
                CurrentArea()?.Flow?.Run ?? _mission?.State, KeyFor("Dash", "Space"));

            SaveNotice = GatherSaveNotice();
            DrawSaveNotice(SaveNotice);

            Death = GatherDeath();
            DrawDeath(Death);
            SuspendCombatInput(false);

            Growth = GatherGrowth();
            if (_growthOpen && !Growth.Shown) CloseGrowthScreen();
            DrawGrowth(Growth);

            DrawSkillKeys();
            DrawSettings();
            DrawReward();
            DrawExtract();
            DrawDatabase();
            DrawSkillScreen();

            HudPrompt prompt = GatherPrompt();
            if (SessionMenuOpen || SettingsOpen || SkillScreenOpen || DatabaseOpen ||
                Growth.Shown || Death.Shown || RewardOpen || ExtractOpen)
                prompt = HudPrompt.None;
            Prompt = prompt;
            DrawPrompt(prompt);

            GatherBoard();
            DrawBoard();
            DrawSessionMenu();
            DrawOnboarding();
            // Dwell/reward state may change during this tick. Resolve the final modal
            // ownership after all panels have updated, before the next player tick.
            SuspendCombatInput(false);
        }

        /// <summary>
        /// Reads the world. Split from <see cref="Draw"/> so the numbers can be checked
        /// without a panel, and so a panel that never updated would still fail a test of the
        /// numbers rather than passing one.
        /// </summary>
        public HudSnapshot Gather()
        {
            float health = 0f, healthMax = 0f, mana = 0f, manaMax = 0f, shield = 0f;
            int shieldLayers = 0;
            HudSkillSlot slot0=default, slot1=default, slot2=default;

            if (player != null)
            {
                health = player.Health.Current;
                healthMax = player.Health.Max;
                mana = player.Mana.Current;
                manaMax = player.Mana.Max;
                shield = player.Shields.Total;
                shieldLayers = player.Shields.LayerCount;

                SkillLoadout skills = player.Skills;
                for (int i = 0; i < HudSnapshot.SkillSlots; ++i)
                {
                    if (skills == null || i >= skills.SlotCount)
                        continue;

                    SkillDefinition definition = skills.SlotAt(i);
                    bool equipped = definition.SkillId != 0;
                    var slot = new HudSkillSlot(equipped, skills.CooldownRemaining(i), skills.CooldownTotal(i));
                    if (i==0) slot0=slot;
                    else if(i==1) slot1=slot;
                    else slot2=slot;
                }
            }

            HardwareAreaRuntime standing = CurrentArea();
            if (standing == null)
            {
                return new HudSnapshot(
                    health, healthMax, mana, manaMax, shield, shieldLayers,
                    slot0, slot1, slot2,
                    false, string.Empty, 0, 0,
                    false, string.Empty, 0f, 0f,
                    0f, 0f, false);
            }

            MissionFlow flow = standing.Flow;
            int done = flow != null ? flow.ObjectivesCompletedInArea : 0;
            int required = flow != null ? flow.ObjectivesRequiredInArea : 0;

            AreaBossGate gate = BossGateOf(standing);
            CombatActor boss = gate != null ? gate.Boss : null;
            bool bossUp = gate != null && gate.IsOpen && !gate.IsDefeated
                && boss != null && boss.IsAlive;

            return new HudSnapshot(
                health, healthMax, mana, manaMax, shield, shieldLayers,
                slot0, slot1, slot2,
                true, AreaConditionText.Hardware(standing.Area), done, required,
                bossUp,
                gate != null ? gate.BossName : string.Empty,
                boss != null ? boss.Health.Current : 0f,
                boss != null ? boss.Health.Max : 0f,
                standing.PurificationDwell != null ? standing.PurificationDwell.Progress : 0f,
                standing.ExtractionDwell != null ? standing.ExtractionDwell.Progress : 0f,
                standing.IsExtractionArmed);
        }

        /// <summary>
        /// What the player could act on where they are standing.
        /// <para>
        /// Asked in the order the loop happens in - the thing you are doing now beats the
        /// thing you could do next - so walking onto the 철수 패드 while the 정화 콘솔 is
        /// still in reach reads as 철수 rather than flickering between the two.
        /// </para>
        /// </summary>
        public HudPrompt GatherPrompt()
        {
            HardwareAreaRuntime standing = CurrentArea();
            if (standing != null)
                return AreaPrompt(standing);

            HudPrompt portal = PortalPrompt();
            if (portal.HasSubject)
                return portal;

            return TerminalPrompt();
        }

        /// <summary>
        /// Reads the mission board while the player is standing on the motherboard, and empties
        /// it everywhere else. Public, like the other two gathers, so what the HUD reads can be
        /// checked without a panel to draw it on.
        /// <para>
        /// Only on the motherboard: the conditions belong to a mission that has begun, and a
        /// board on screen in the hub would be showing the player a roll for a mission they
        /// have not started.
        /// </para>
        /// </summary>
        public IReadOnlyList<HudBoardRow> GatherBoard()
        {
            _board.Clear();

            if (motherboard == null)
                return _board;

            MissionFlow flow = motherboard.Flow;
            if (flow == null || flow.Phase != MissionFlowPhase.Motherboard)
                return _board;

            MissionBoardPlan plan = motherboard.Board;
            IReadOnlyList<HardwareId> purified = flow.PurifiedAreas;

            for (int i = 0; i < plan.Count; ++i)
            {
                AreaConditions conditions = plan[i];

                bool done = false;
                for (int p = 0; p < purified.Count && !done; ++p)
                    done = purified[p] == conditions.Hardware;

                _board.Add(new HudBoardRow(conditions, done));
            }

            return _board;
        }

        /// <summary>
        /// Writes the board, rebuilding its rows only when it has actually changed.
        /// <para>
        /// A panel of five rows rebuilt sixty times a second would allocate five elements a
        /// tick for a list that changes when a mission begins and when an area is purified.
        /// </para>
        /// </summary>
        private void DrawBoard()
        {
            Show(_boardPanel, _board.Count > 0);
            if (_board.Count == 0)
            {
                _drawnBoard.Clear();
                return;
            }

            bool unchanged=_drawnBoard.Count==_board.Count;
            for(int i=0;unchanged && i<_board.Count;i++)
            {
                var a=_board[i]; var b=_drawnBoard[i];
                unchanged=a.Hardware==b.Hardware && a.Difficulty==b.Difficulty &&
                    a.Environment==b.Environment && a.MutationLevel==b.MutationLevel && a.Purified==b.Purified;
            }
            if(unchanged) return;
            _drawnBoard.Clear();
            _drawnBoard.AddRange(_board);
            _boardRows.Clear();

            for (int i = 0; i < _board.Count; ++i)
            {
                HudBoardRow row = _board[i];

                var line = new VisualElement();
                line.AddToClassList("board-row");
                if (!row.IsOpen)
                    line.AddToClassList(BoardRowDone);

                var hardware = new Label(AreaConditionText.Hardware(row.Hardware));
                hardware.AddToClassList("board-row__hardware");

                var conditions = new Label(
                    row.IsOpen ? row.ConditionLine : $"{row.ConditionLine} · 정화됨");
                conditions.AddToClassList("board-row__conditions");

                line.Add(hardware);
                line.Add(conditions);
                _boardRows.Add(line);
            }
        }

        private HudPrompt AreaPrompt(HardwareAreaRuntime standing)
        {
            if (standing.IsExtractionArmed)
            {
                // Names the key, because the pad only arms: 철수 ends the 의뢰 and gives up every
                // area not yet cleared, so it waits for a deliberate press. A prompt that only
                // said 준비 완료 left the player with nothing to do, which is how this shipped.
                return new HudPrompt("철수 패드", $"{KeyFor("Interact", interactKey)} 키로 철수", true);
            }

            DwellGate pad = standing.ExtractionDwell;
            if (pad != null && pad.IsOccupied)
                return HudPrompt.Holding("철수 패드", "유지하여 철수", pad.Progress);

            if (standing.SupplyChoiceAvailable)
                return new HudPrompt(standing.SupplyEventName, "보급 보상 하나 선택 · 선택 후 소모", true);

            DwellGate console = standing.PurificationDwell;
            if (console != null && console.IsOccupied)
                return HudPrompt.Holding("정화 콘솔", "유지하여 정화", console.Progress);

            RoomEvent room = standing.Event;
            if (room != null && room.IsRunning)
                return HudPrompt.Holding(room.Spec.Name,
                    $"{room.Spec.Task} · {Mathf.CeilToInt(room.TicksLeft / 60f)}초", room.Progress);
            if (room != null && room.State == RoomEventState.Offered && room.Start.IsOccupied)
                return HudPrompt.Holding($"선택 이벤트 · {room.Spec.Name}",
                    "유지하여 시작 · 성공 시 체력·마나 회복, 리롤 +1", room.Start.Progress);

            return HudPrompt.None;
        }

        private HudPrompt PortalPrompt()
        {
            if (motherboard == null)
                return HudPrompt.None;

            for (int i = 0; i < HardwareIds.All.Length; ++i)
            {
                HardwareId hardware = HardwareIds.All[i];
                DwellGate gate = motherboard.PortalDwell(hardware);
                if (gate == null || !gate.IsOccupied)
                    continue;

                // What is behind the portal, where the choice is actually made. The board
                // panel says the same thing for all five; this says it for the one the player
                // is standing in.
                AreaConditions conditions = motherboard.Board.For(hardware);
                return HudPrompt.Holding(
                    $"{AreaConditionText.Hardware(hardware)} 포털", AreaConditionText.Line(conditions), gate.Progress);
            }

            return HudPrompt.None;
        }

        private HudPrompt TerminalPrompt()
        {
            if (hub == null)
                return HudPrompt.None;

            for (int i = 0; i < HubTerminals.All.Length; ++i)
            {
                HubTerminalKind kind = HubTerminals.All[i];
                if (!hub.IsInReach(kind))
                    continue;

                string name = HubTerminals.NameOf(kind);

                // A terminal with nothing behind it still gets a prompt. A pillar the player
                // walks up to and gets no answer from reads as a bug rather than as a thing
                // that is not finished - and docs/00 fixes the set of four.
                if (!HubTerminals.IsConnected(kind))
                    return HudPrompt.Unavailable(name, HubTerminals.PendingLabel(kind));

                return new HudPrompt(name, $"{KeyFor("Interact", interactKey)} 키로 사용", true);
            }

            return HudPrompt.None;
        }

        private void DrawPrompt(in HudPrompt prompt)
        {
            Show(_promptPanel, prompt.HasSubject);
            HardwareAreaRuntime standing = CurrentArea();
            bool choices = prompt.HasSubject && standing != null && standing.SupplyChoiceAvailable &&
                !SessionMenuOpen && !SettingsOpen && !SkillScreenOpen && !DatabaseOpen &&
                !Growth.Shown && !Death.Shown && !RewardOpen && !ExtractOpen;
            Show(_supplyChoices, choices);
            var fieldOffer = choices ? standing.SupplySkillOffer : null;
            _shownSupplySkill = fieldOffer != null ? fieldOffer.DocumentKey : null;
            Show(_supplySkillPanel, fieldOffer != null);
            if (fieldOffer != null)
            {
                SetText(_supplySkillName, $"임시 스킬 획득: {fieldOffer.DisplayName} · 교체할 슬롯 선택");
                for (int i = 0; i < _supplySkillSlots.Length; i++)
                    if (_supplySkillSlots[i] != null)
                        _supplySkillSlots[i].text = $"[{SkillKey(i)}] {caster?.SlotAsset(i)?.DisplayName ?? "빈 슬롯"} 교체";
            }
            if (choices)
            {
                _supplyHeal?.SetEnabled(standing.CanClaimSupplyHeal);
                _supplyReroll?.SetEnabled(standing.CanClaimSupplyReroll);
            }
            if (!prompt.HasSubject)
                return;

            SetText(_promptSubject,prompt.Subject);
            SetText(_promptDetail,prompt.Detail);
            Toggle(_promptPanel, PromptUnavailable, !prompt.Available);

            Show(_promptBar, prompt.IsDwell);
            if (prompt.IsDwell)
                SetBar(_promptBar,prompt.Progress);
        }

        private void ClaimSupply(bool reroll)
        {
            if (SessionMenuOpen || SettingsOpen || SkillScreenOpen || DatabaseOpen ||
                Growth.Shown || Death.Shown || RewardOpen || ExtractOpen) return;
            var standing = CurrentArea();
            if (standing == null || !standing.SupplyChoiceAvailable) return;
            if (reroll) standing.TryClaimSupplyReroll();
            else standing.TryClaimSupplyHeal();
            Redraw();
        }

        private void ClaimSupplySkill(int slot)
        {
            if (SessionMenuOpen || SettingsOpen || SkillScreenOpen || DatabaseOpen ||
                Growth.Shown || Death.Shown || RewardOpen || ExtractOpen ||
                string.IsNullOrEmpty(_shownSupplySkill)) return;
            CurrentArea()?.TryClaimSupplySkill(slot, _shownSupplySkill);
            Redraw();
        }

        private HardwareAreaRuntime CurrentArea()
        {
            if (area != null)
                return area;

            AreaBuildResult built = motherboard != null ? motherboard.CurrentArea : null;
            return built != null ? built.Runtime : null;
        }

        // Asks the runtime for the gate it was given. Searching the parents found the test
        // fixture's gate and never the builder's, so no boss in the shipped scene had a bar.
        private static AreaBossGate BossGateOf(HardwareAreaRuntime runtime) =>
            runtime != null ? runtime.BossGate : null;

        private void Draw(in HudSnapshot snapshot)
        {
            bool first=!_hasDrawnSnapshot;
            var previous=_drawnSnapshot;
            _drawnSnapshot=snapshot;
            _hasDrawnSnapshot=true;

            SetBar(_healthBar,snapshot.HealthFraction);
            if(first || !HudSnapshot.SamePoolText(snapshot.Health,snapshot.HealthMax,previous.Health,previous.HealthMax))
                _healthBar.title=HudSnapshot.Pool(snapshot.Health,snapshot.HealthMax);
            SetBar(_manaBar,snapshot.ManaFraction);
            if(first || !HudSnapshot.SamePoolText(snapshot.Mana,snapshot.ManaMax,previous.Mana,previous.ManaMax))
                _manaBar.title=HudSnapshot.Pool(snapshot.Mana,snapshot.ManaMax);

            Show(_shieldRow,snapshot.HasShield);
            if(snapshot.HasShield && (first || !previous.HasShield ||
                HudSnapshot.DisplayRound(snapshot.Shield)!=HudSnapshot.DisplayRound(previous.Shield) ||
                snapshot.ShieldLayers!=previous.ShieldLayers))
                SetText(_shieldValue,snapshot.ShieldLine);

            for(int i=0;i<HudSnapshot.SkillSlots;i++)
            {
                var slot=snapshot.SkillAt(i);
                SetBar(_skillBars[i],slot.ReadyFraction);
                if(first || slot.SecondsLeft!=previous.SkillAt(i).SecondsLeft)
                    _skillBars[i].title=slot.SecondsLeft>0?slot.SecondsLeft.ToString():string.Empty;
                Toggle(_skillSlots[i],SkillReady,slot.IsReady);
                Toggle(_skillSlots[i],SkillEmpty,!slot.IsEquipped);
            }

            Show(_bossPanel,snapshot.BossUp);
            if(snapshot.BossUp)
            {
                SetText(_bossName,snapshot.BossName);
                SetBar(_bossHealthBar,snapshot.BossHealthFraction);
                if(first || !previous.BossUp || !HudSnapshot.SamePoolText(snapshot.BossHealth,snapshot.BossHealthMax,
                    previous.BossHealth,previous.BossHealthMax))
                    _bossHealthBar.title=HudSnapshot.Pool(snapshot.BossHealth,snapshot.BossHealthMax);
            }

            Show(_areaPanel,snapshot.InArea);
            if(!snapshot.InArea) return;
            SetText(_areaName,snapshot.AreaName);
            if(first || !previous.InArea || snapshot.ObjectivesDone!=previous.ObjectivesDone ||
                snapshot.ObjectivesRequired!=previous.ObjectivesRequired)
                SetText(_areaObjectives,snapshot.ObjectiveLine);
            Show(_purificationGauge,snapshot.PurificationProgress>0f);
            SetBar(_purificationBar,snapshot.PurificationProgress);
            Show(_extractionGauge,snapshot.ExtractionProgress>0f || snapshot.ExtractionArmed);
            SetBar(_extractionBar,snapshot.ExtractionArmed?1f:snapshot.ExtractionProgress);
            Toggle(_extractionGauge,GaugeArmed,snapshot.ExtractionArmed);
        }

        private static void SetBar(ProgressBar bar,float value)
        {
            if(bar!=null && bar.value!=value) bar.value=value;
        }

        /// <summary>
        /// Finds the elements once the document has a panel. Returns false until it has one -
        /// a UIDocument's root is null before the panel is attached, and an Awake that assumed
        /// otherwise would silently never draw.
        /// </summary>
        /// <summary>
        /// Opens or closes 설정. Combat input is suspended while it is open: docs/05 section 7
        /// asks for 리바인딩 as something a person does, and a key pressed to rebind it must
        /// not also dash.
        /// </summary>
        public bool TryCloseTerminal()
        {
            if (SkillScreenOpen) CloseSkillScreen();
            else if (DatabaseOpen) CloseDatabaseScreen();
            else if (_growthOpen) CloseGrowthScreen();
            else return false;

            return true;
        }

        public void ToggleSettings()
        {
            if (SettingsOpen)
                CloseSettings();
            // The result card covers the menu, and an open menu refuses the card's button: the
            // player would press "허브로 돌아가기" and see nothing happen.
            else if (!GatherDeath().Shown)
                OpenSettings();
        }

        /// <summary>
        /// One UI sound. [초안] docs/05 section 6 keeps UI on its own bus, so a player who
        /// turns the menu down keeps the combat they can hear.
        /// </summary>
        private void Sound(AudioCue cue)
        {
            if (gameAudio != null)
                gameAudio.Play(cue);
        }

        public void OpenSettings()
        {
            if (SettingsOpen) return;
            Sound(AudioCue.UiClick);
            SettingsOpen = true;
            if (isActiveAndEnabled && _runner != null) _runner.SetPaused(this, true);
            _graphicsTab = false;
            Capture = KeyCapture.Idle;
            _settingsSignature = string.Empty;
            SuspendCombatInput(true);
        }

        public void CloseSettings()
        {
            if (!SettingsOpen) return;
            _graphics.Close();
            // Written here rather than on every slider step: one drag is a hundred steps, and
            // a hundred file transactions for one decision.
            if (gameAudio != null && !gameAudio.PersistMix(out string detail) && detail.Length > 0)
                Debug.LogWarning($"{name}: 음량을 기록하지 못했습니다 - {detail}", this);

            Sound(AudioCue.UiClick);
            SettingsOpen = false;
            _settingsRows?.Clear();
            _settingsClosedFrame = Time.frameCount;
            if (_runner != null) _runner.SetPaused(this, false);
            Capture = KeyCapture.Idle;
            _settingsSignature = string.Empty;
            SuspendCombatInput(false);
        }

        /// <summary>Starts waiting for a key for one binding.</summary>
        public void BeginCapture(string bindingId)
        {
            if (bindings == null)
                return;

            KeyBindingSlot slot = bindings.Table.Find(bindingId);
            if (!slot.IsRebindable)
            {
                Sound(AudioCue.UiRefuse);
                Capture = KeyCapture.Refused(
                    slot.Kind == KeyBindingKind.Pointer ? "조준은 키로 바꿀 수 없습니다" : "방향은 하나씩 바꿉니다");
                return;
            }

            Sound(AudioCue.UiClick);
            Capture = KeyCapture.Listening(bindingId, slot.Label);
            _settingsSignature = string.Empty;
        }

        /// <summary>
        /// Takes one pressed control while the screen is waiting. Returns true when the press
        /// was consumed by the capture and must not reach anything else.
        /// <para>
        /// Public and taking a path rather than a device, so the rule - Escape cancels, a
        /// conflict refuses, anything else is applied - can be driven without a keyboard.
        /// </para>
        /// </summary>
        public bool OfferCapturedKey(string layoutPath)
        {
            if (!Capture.IsListening)
                return false;

            if (KeyCapturePath.IsCancel(layoutPath))
            {
                Sound(AudioCue.UiClick);
                Capture = KeyCapture.Cancelled();
                _settingsSignature = string.Empty;
                return true;
            }

            string bindingId = Capture.BindingId;
            string label = Capture.Label;
            RebindResult result = bindings.Rebind(bindingId, layoutPath);

            Sound(result.Ok ? AudioCue.UiConfirm : AudioCue.UiRefuse);
            Capture = result.Ok
                ? KeyCapture.Took(label, KeyBindings.DisplayKey(layoutPath))
                : KeyCapture.Refused(result.Detail);

            _settingsSignature = string.Empty;
            return true;
        }

        /// <summary>[확정] docs/05 section 2's 재설정.</summary>
        public void ResetAllKeys()
        {
            if (bindings == null)
                return;

            bool reset = bindings.ResetAll();
            Sound(reset ? AudioCue.UiConfirm : AudioCue.UiRefuse);

            Capture = reset
                ? KeyCapture.Refused(string.Empty)
                : KeyCapture.Refused(bindings.LastRefusal);

            if (!Capture.HasMessage)
                Capture = KeyCapture.Took("전체", "기본값");

            _settingsSignature = string.Empty;
        }

        // The startup menu is a view of the already prepared slot, never a save command.
        public void EnableStartupSessionMenu() => showSessionMenuOnStart = true;

        /// <summary>
        /// Aim reticle while playing; the arrow while any screen that takes the pointer is open,
        /// and in the hub while the player is dead or a menu covers the view.
        /// </summary>
        public NeonCursorMode CursorMode =>
            SessionMenuOpen || SettingsOpen || SkillScreenOpen || DatabaseOpen || RewardOpen ||
            ExtractOpen || Death.Shown || Growth.Shown || player == null || !player.IsAlive
                ? NeonCursorMode.Menu
                : NeonCursorMode.Aim;

        /// <summary>
        /// 타이틀로: only from the session menu, which only opens in the hub - so no mission is
        /// in progress and nothing unsettled is left behind by unloading the scene.
        /// </summary>
        public void ReturnToTitle()
        {
            if (!SessionMenuOpen || !InHub)
                return;
            LoadTitle();
        }

        private void LoadTitle()
        {
            if (!TitleScenes.CanLoad(TitleScenes.Title))
            {
                Debug.LogWarning("타이틀 씬이 빌드 목록에 없어 이동할 수 없습니다.", this);
                return;
            }
            SaveSlotSelection.Clear();
            UnityEngine.SceneManagement.SceneManager.LoadScene(TitleScenes.Title);
        }

        private bool InHub => hub != null && hub.Flow != null && hub.Flow.Phase == MissionFlowPhase.Hub;

        public void OpenSessionMenu()
        {
            if (!InHub || SettingsOpen || SkillScreenOpen || DatabaseOpen || RewardOpen || ExtractOpen || Death.Shown)
                return;
            SessionMenuOpen = true;
            SuspendCombatInput(true);
            DrawSessionMenu();
        }

        public void EnterSession()
        {
            if (!SessionMenuOpen || SettingsOpen || !InHub || !ReadSession().CanEnter)
                return;
            SessionMenuOpen = false;
            Sound(AudioCue.UiConfirm);
            SuspendCombatInput(false);
            DrawSessionMenu();
        }

        // SaveStore publishes a new snapshot after commit/recovery. Avoid scanning its
        // lifetime receipt history at 60 Hz; this diagnostic is read-only.
        private SaveDocument _sessionReceiptSnapshot;
        private int _sessionUnsettledPurifiedRuns;

        private SessionMenuSnapshot ReadSession()
        {
            var document = save != null ? save.Store?.Snapshot : null;
            if (!ReferenceEquals(document, _sessionReceiptSnapshot))
            {
                _sessionReceiptSnapshot = document;
                _sessionUnsettledPurifiedRuns = SessionMenuSnapshot.CountUnsettledPurifiedRuns(document);
            }
            return SessionMenuSnapshot.From(document,
                save != null ? save.Readiness : SaveCommitReadiness.SwitchedOff,
                save != null ? save.Result.Verdict : SlotBootstrapVerdict.NotConnected,
                save != null ? save.Store?.Layout.SlotId : null, _sessionUnsettledPurifiedRuns);
        }

        public void SetOnboardingEnabled(bool enabled)
        {
            OnboardingEnabled = enabled;
            DrawOnboarding();
            if (_sessionGuide != null)
                _sessionGuide.text = enabled ? "진행 안내: 켜짐" : "진행 안내: 꺼짐";
        }

        private void ToggleOnboarding() => SetOnboardingEnabled(!OnboardingEnabled);

        private void DrawOnboarding()
        {
            if (_onboardingPanel == null) return;
            var flow = CurrentArea()?.Flow ?? hub?.Flow ?? _mission?.Flow;
            bool covered = SessionMenuOpen || SettingsOpen || SkillScreenOpen || DatabaseOpen ||
                RewardOpen || ExtractOpen || Death.Shown || Growth.Shown || Prompt.HasSubject ||
                player == null || !player.IsAlive;
            var hint = OnboardingHint.From(flow?.Phase, flow?.AreaPhase ?? AreaProgressPhase.None,
                flow?.PurifiedCount ?? 0, flow?.CanExtract ?? false, OnboardingEnabled, covered,
                KeyFor("Interact", interactKey));
            Show(_onboardingPanel, hint.Visible);
            if (hint.Visible)
            {
                SetText(_onboardingTitle, hint.Title);
                SetText(_onboardingDetail, hint.Detail);
            }
        }

        private void DrawSessionMenu()
        {
            if (_sessionMenu == null) return;
            if (_sessionMenuPending && InHub)
            {
                _sessionMenuPending = false;
                SessionMenuOpen = true;
                SuspendCombatInput(true);
            }
            if (SessionMenuOpen && !InHub)
            {
                SessionMenuOpen = false;
                SuspendCombatInput(false);
            }
            Show(_sessionReopen, InHub && !SessionMenuOpen && !SettingsOpen && !SkillScreenOpen &&
                !DatabaseOpen && !RewardOpen && !ExtractOpen && !Death.Shown);
            Show(_sessionMenu, SessionMenuOpen && !SettingsOpen);
            if (!SessionMenuOpen) return;
            var view = ReadSession();
            SetText(_sessionMenu.Q<Label>("sessionSave"), view.SaveLabel);
            SetText(_sessionMenu.Q<Label>("sessionIdentity"), view.Identity);
            SetText(_sessionMenu.Q<Label>("sessionGrowth"), view.Growth);
            SetText(_sessionMenu.Q<Label>("sessionClones"), view.Clones);
            SetText(_sessionMenu.Q<Label>("sessionPlugins"), view.Plugins);
            SetText(_sessionMenu.Q<Label>("sessionNotice"), view.Notice);
            var table = bindings?.Table;
            if (_sessionControlText == null || !ReferenceEquals(_sessionControlTable, table))
            {
                _sessionControlTable = table;
                _sessionControlText = $"이동: {OnboardingHint.MoveKeys(table)}\n" +
                    $"마우스 조준 · 자동 공격 · 대시 [{KeyFor("Dash", "Space")}]\n" +
                    $"스킬 [{SkillKey(0)}] / [{SkillKey(1)}] / [{SkillKey(2)}] · 상호작용 [{KeyFor("Interact", interactKey)}]\n" +
                    "DB 보관은 복제 사망에 안전하지만 출전 소지는 소실됩니다. 최종 파기 시 DB도 소실됩니다.";
            }
            SetText(_sessionControls, _sessionControlText);
            if (_sessionGuide != null)
                _sessionGuide.text = OnboardingEnabled ? "진행 안내: 켜짐" : "진행 안내: 꺼짐";
            if (_sessionEnter != null)
            {
                _sessionEnter.text = view.EnterLabel;
                _sessionEnter.SetEnabled(view.CanEnter);
            }
        }

        private void SuspendCombatInput(bool suspended)
        {
            if (_router == null)
                _router = player != null ? player.GetComponent<PlayerInputRouter>() : null;
            if (_router == null)
                _router = FindFirstObjectByType<PlayerInputRouter>();

            if (_router != null)
                _router.CombatInputSuspended = suspended || SessionMenuOpen || SettingsOpen ||
                    SkillScreenOpen || DatabaseOpen || _growthOpen || DeathOwnsInput ||
                    RewardOpen || ExtractOpen;
        }

        /// <summary>Whether the 스킬 장착 화면 is up. [확정] D-009: 허브 터미널에서만.</summary>
        public bool SkillScreenOpen { get; private set; }

        /// <summary>Which slot the next equip writes to. For a test.</summary>
        public int ChosenSkillSlot => _chosenSlot;

        /// <summary>The three slots as document keys, in slot order.</summary>
        public string[] EquippedSkillKeys()
        {
            var keys = SkillSlots.None();
            if (caster == null)
                return keys;

            for (int i = 0; i < keys.Length; ++i)
            {
                SkillAsset asset = caster.SlotAsset(i);
                keys[i] = asset != null ? asset.DocumentKey : SkillSlots.Empty;
            }

            return keys;
        }

        public void OpenSkillScreen()
        {
            Sound(AudioCue.UiClick);
            SkillScreenOpen = true;
            _chosenSlot = 0;
            _previewSkillKey = null;
            _skillQuery = string.Empty;
            _skillCategory = 0;
            _skillSearch?.SetValueWithoutNotify(string.Empty);
            _skillFilter?.SetValueWithoutNotify("전체");
            if (_skillPool != null) _skillPool.scrollOffset = Vector2.zero;
            _skillSignature = string.Empty;
            Show(_skillMessage, false);
            SuspendCombatInput(true);
        }

        public void CloseSkillScreen()
        {
            Sound(AudioCue.UiClick);
            SkillScreenOpen = false;
            _skillSlotRow?.Clear();
            _skillPool?.Clear();
            _skillSignature = string.Empty;
            SuspendCombatInput(false);
        }

        /// <summary>Picks which slot the next equip writes to.</summary>
        public void ChooseSkillSlot(int slot)
        {
            if (slot < 0 || slot >= Core.DesignConstants.ActiveSkillSlots)
                return;

            Sound(AudioCue.UiClick);
            _chosenSlot = slot;
            _previewSkillKey = null;
            _skillSignature = string.Empty;
            Show(_skillMessage, false);
            DrawSkillScreen();
        }

        /// <summary>
        /// Puts a skill in the chosen slot. [확정] D-009: 허브 터미널에서만, and the rule for
        /// what happens when it is already in another slot is <see cref="SkillSlots"/>'s.
        /// </summary>
        private bool CanEditSkills => caster != null && skillLibrary != null &&
            (hub == null || (SkillScreenOpen &&
                (hub.Flow == null || hub.Flow.Phase == MissionFlowPhase.Hub) &&
                hub.IsInReach(HubTerminalKind.Skills)));

        public SkillEquipResult EquipSkill(string documentKey)
        {
            string[] before = EquippedSkillKeys();
            if (!CanEditSkills ||
                (!string.IsNullOrEmpty(documentKey) && skillLibrary.Find(documentKey) == null))
            {
                Sound(AudioCue.UiRefuse);
                SetText(_skillMessage, "장착 가능한 허브 터미널 또는 스킬을 확인하세요.");
                Show(_skillMessage, true);
                return new SkillEquipResult(SkillEquipVerdict.Unavailable, before, -1);
            }

            SkillEquipResult result = SkillSlots.Equip(before, _chosenSlot, documentKey);
            if (!result.Changed)
            {
                Sound(AudioCue.UiRefuse);
                return result;
            }

            // Written slot by slot, because a swap moves two of them.
            for (int i = 0; i < result.Slots.Length; ++i)
                if (before[i] != result.Slots[i])
                    caster.Equip(i, skillLibrary.Find(result.Slots[i]));

            SetText(_skillMessage, result.Verdict == SkillEquipVerdict.Swapped
                ? "두 슬롯의 스킬을 교환했습니다."
                : result.Verdict == SkillEquipVerdict.Cleared ? "슬롯을 비웠습니다." : "스킬을 장착했습니다.");
            Show(_skillMessage, true);
            Sound(AudioCue.UiConfirm);
            _skillSignature = string.Empty;
            return result;
        }

        private void DrawSkillScreen()
        {
            Show(_skillScreen, SkillScreenOpen);
            if (_skillScreen == null || !SkillScreenOpen)
            {
                _skillSignature = string.Empty;
                return;
            }

            string[] equipped = EquippedSkillKeys();
            CombatStats stats = player != null ? player.Stats : CombatStats.StartingVaccine();
            string signature = $"{_chosenSlot}|{_previewSkillKey}|{_skillQuery}|{_skillCategory}|{CanEditSkills}|{string.Join(",", equipped)}|{stats.AttackDamage:R}|{stats.AbilityPower:R}|{stats.SkillHaste:R}|{SkillKey(0)}|{SkillKey(1)}|{SkillKey(2)}";
            if (signature == _skillSignature)
                return;

            _skillSignature = signature;

            SetText(
                _skillSubtitle,
                CanEditSkills ? $"[{SkillKey(_chosenSlot)}] 슬롯 · 스킬을 선택한 뒤 장착하세요." :
                    "읽기 전용 · 허브 스킬 터미널 범위에서 장착할 수 있습니다.");

            RebuildSkillSlots(equipped);
            RebuildSkillPool(equipped, stats);
        }

        private string SkillKey(int index)
        {
            string fallback = skillKeys != null && index < skillKeys.Length ? skillKeys[index] : string.Empty;
            return KeyFor(SkillActions[index], fallback);
        }

        private void RebuildSkillSlots(string[] equipped)
        {
            if (_skillSlotRow == null)
                return;

            _skillSlotRow.Clear();

            for (int i = 0; i < equipped.Length; ++i)
            {
                int slot = i;
                SkillAsset asset = skillLibrary != null ? skillLibrary.Find(equipped[i]) : null;

                var panel = new VisualElement();
                panel.AddToClassList("skill-slot");
                Toggle(panel, SkillSlotChosen, i == _chosenSlot);
                var select = new Button()
                {
                    text = $"[{SkillKey(i)}] " + (i == _chosenSlot ? "선택 중" : "선택"),
                    name = $"skillSelect{i}",
                };
                BindDynamicClick(select, () => CanUseGameplayModal && SkillScreenOpen, () => ChooseSkillSlot(slot));
                select.AddToClassList("skill-slot__select");
                panel.Add(select);
                panel.Add(Line("skill-slot__name", asset != null ? asset.DisplayName : "비어 있음"));
                panel.Add(Line("skill-row__detail", asset != null ? SkillPresentation.RoleName(asset.Shape.Kind) : "미장착"));
                if (asset != null && i == _chosenSlot)
                {
                    var clear = new Button() { text = "장착 해제" };
                    BindDynamicClick(clear, () => CanUseGameplayModal && SkillScreenOpen && _chosenSlot == slot, () => EquipSkill(SkillSlots.Empty));
                    clear.AddToClassList("skill-slot__clear");
                    clear.SetEnabled(CanEditSkills);
                    panel.Add(clear);
                }

                _skillSlotRow.Add(panel);
            }
        }

        private void RebuildSkillPool(string[] equipped, CombatStats stats)
        {
            if (_skillPool == null || _skillPreview == null) return;
            Vector2 scroll = _skillPool.scrollOffset;
            _skillPool.Clear();
            _skillPreview.Clear();
            _skillActionKey = null;
            _skillEquipSelected?.SetEnabled(false);
            SetText(_skillChange, "장착할 스킬을 선택하세요.");
            var visible = new List<SkillAsset>();
            if (skillLibrary != null)
                foreach (SkillAsset asset in skillLibrary.All)
                    if (SkillPresentation.Matches(asset, _skillQuery, _skillCategory))
                        visible.Add(asset);

            SetText(_skillCount, $"스킬 {visible.Count} / {skillLibrary?.All.Count ?? 0}");
            SkillAsset selected = visible.Find(a => a.DocumentKey == _previewSkillKey) ??
                visible.Find(a => a.DocumentKey == equipped[_chosenSlot]);
            if (selected == null && visible.Count > 0) selected = visible[0];

            foreach (SkillAsset asset in visible)
            {
                int inSlot = SkillSlots.IndexOf(equipped, asset.DocumentKey);
                var item = new Button()
                {
                    name = "skillChoice_" + asset.DocumentKey,
                    text = asset.DisplayName + (inSlot >= 0 ? $"  [{SkillKey(inSlot)}]" : "") +
                        "\n" + SkillPresentation.Summary(asset, stats),
                };
                BindDynamicClick(item, () => CanUseGameplayModal && SkillScreenOpen, () =>
                {
                    _previewSkillKey = asset.DocumentKey;
                    Show(_skillMessage, false);
                    DrawSkillScreen();
                });
                item.AddToClassList("terminal-picker");
                item.AddToClassList("skill-browser-item");
                item.EnableInClassList("terminal-picker--selected", selected == asset);
                _skillPool.Add(item);
            }
            _skillPool.scrollOffset = scroll;
            if (selected == null)
            {
                _skillPreview.Add(Line("skill-row__detail", "조건에 맞는 스킬이 없습니다."));
                if (_skillEquipSelected != null) _skillEquipSelected.text = "선택 없음";
                return;
            }

            string key = selected.DocumentKey;
            int equippedIn = SkillSlots.IndexOf(equipped, key);
            var previewHeader = new VisualElement();
            previewHeader.AddToClassList("terminal-header");
            previewHeader.Add(SkillRangePreview.Create(selected.Shape));
            var title = new VisualElement();
            title.AddToClassList("skill-preview-heading");
            title.Add(Line("terminal-preview__title", selected.DisplayName));
            title.Add(Line("skill-row__detail", SkillPresentation.RoleName(selected.Shape.Kind) +
                (equippedIn >= 0 ? $" · [{SkillKey(equippedIn)}] 장착 중" : " · 미장착")));
            previewHeader.Add(title);
            _skillPreview.Add(previewHeader);
            _skillPreview.Add(Line("skill-preview-caption", "현재 능력치 기준 · 방어력 적용 전"));
            foreach (string detail in SkillPresentation.Describe(selected, stats))
                _skillPreview.Add(Line("skill-row__detail", detail));

            // Preview the exact same pure slot operation as the actual equip.
            // Merely browsing never changes the caster's loadout.
            SkillEquipResult plan = SkillSlots.Equip(equipped, _chosenSlot, key);
            string change = "";
            for (int i = 0; i < equipped.Length; i++)
            {
                if (equipped[i] == plan.Slots[i]) continue;
                string before = skillLibrary.Find(equipped[i])?.DisplayName ?? "비어 있음";
                string after = skillLibrary.Find(plan.Slots[i])?.DisplayName ?? "비어 있음";
                if (change.Length > 0) change += "\n";
                change += $"[{SkillKey(i)}] {before} → {after}";
            }
            SetText(_skillChange, change.Length > 0 ? change : "이미 선택한 슬롯에 장착되어 있습니다.");
            _skillActionKey = key;
            if (_skillEquipSelected != null)
            {
                _skillEquipSelected.text = equippedIn == _chosenSlot ? "장착됨" :
                    equippedIn >= 0 ? "슬롯 교환" : "선택 슬롯에 장착";
                _skillEquipSelected.SetEnabled(CanEditSkills && plan.Changed);
            }
        }

        /// <summary>Whether a 보상 화면 is on screen. For a test.</summary>
        public bool RewardOpen => rewards != null && rewards.Session != null && rewards.Session.IsOpen;

        /// <summary>Takes the card in a slot. The screen closes only if the loadout took it.</summary>
        public RewardResult TakeReward(int slot)
        {
            if (rewards == null || rewards.Session == null)
                return default;

            RewardResult result = rewards.Session.Pick(slot);
            Sound(result.Ok ? AudioCue.UiConfirm : AudioCue.UiRefuse);
            _rewardSignature = string.Empty;
            DrawReward();
            DrawExtract();
            SuspendCombatInput(false);
            return result;
        }

        /// <summary>Rerolls one slot. [확정] docs/03 section 3: 나머지 2장 유지.</summary>
        public RewardResult RerollReward(int slot)
        {
            if (rewards == null || rewards.Session == null)
                return default;

            RewardResult result = rewards.Session.Reroll(slot);
            Sound(result.Ok ? AudioCue.UiClick : AudioCue.UiRefuse);
            _rewardSignature = string.Empty;
            DrawReward();
            return result;
        }

        /// <summary>Closes without taking anything. 보상 화면 닫기 정책 is [미확정].</summary>
        public void DismissReward()
        {
            if (rewards == null || rewards.Session == null)
                return;

            Sound(AudioCue.UiClick);
            rewards.Session.Dismiss();
            _rewardSignature = string.Empty;
            DrawReward();
            DrawExtract();
            SuspendCombatInput(false);
        }

        /// <summary>
        /// Whether the 철수 정산 screen is up: the pad is armed and the player has not said
        /// 계속 탐색.
        /// </summary>
        public bool ExtractOpen
        {
            get
            {
                HardwareAreaRuntime standing = CurrentArea();
                return !RewardOpen && standing != null && standing.IsExtractionArmed && !_extractDismissed;
            }
        }

        /// <summary>
        /// 철수 정산. The one screen in the game whose buttons write permanently, so it states
        /// what will be banked and what will be kept before anything happens.
        /// <para>
        /// <b>It opens rather than extracting.</b> 정화 fires on its dwell; 철수 ends the 의뢰
        /// and gives up every area not yet cleared, and on top of that [확정] R-015 gives the
        /// player a 0~2개 choice that only exists at this moment. A pad that extracted on contact
        /// would take that choice away.
        /// </para>
        /// </summary>
        /// <summary>Whether the 플러그인 데이터베이스 is on screen.</summary>
        public bool DatabaseOpen => _databaseOpen;

        /// <summary>
        /// Opens the database. Called by whatever the hub's 데이터베이스 터미널 tells, which is
        /// the same shape the 스킬 터미널 uses: the hub owns the place, not the screen.
        /// </summary>
        public void OpenDatabaseScreen()
        {
            _databaseOpen = true;
            SuspendCombatInput(true);
            _databaseQuery = string.Empty;
            _databaseMoveNotice = string.Empty;
            _databaseSearch?.SetValueWithoutNotify(string.Empty);
            _databaseFilter = null;
            _databaseGrade = _databaseOrder = _databasePage = 0;
            _databaseSelectedId = null;
            _databaseSelected = null;
            _databaseRarity?.SetValueWithoutNotify("전체");
            _databaseSort?.SetValueWithoutNotify("보관 위치");
            _drawnDatabaseRows = null;
        }

        public void CloseDatabaseScreen()
        {
            _databaseOpen = false;
            _databaseSlots?.Clear();
            _databaseFilters?.Clear();
            SuspendCombatInput(false);
            _drawnDatabaseRows = null;
            Show(_databaseScreen, false);
        }

        /// <summary>
        /// 보관 DB ↔ 출전. One list where every row says which side it is on, because [확정]
        /// docs/04 section 3.4 makes this a move and not a copy - two columns with an arrow
        /// between them draw a copy.
        /// </summary>
        private void DrawDatabase()
        {
            Show(_databaseScreen, _databaseOpen);
            if (_databaseScreen == null || !_databaseOpen || database == null)
                return;

            PluginDatabaseSheet sheet = database.Sheet;
            SetText(_databaseCounts, $"보관 {sheet.ArchiveCount} · 출전 {sheet.LoadoutCount} · 개수 제한 없음");

            bool canMove = sheet.CanMove && CanEditDatabase;
            string note = !CanEditDatabase ? "읽기 전용 · 허브 데이터베이스 터미널 범위에서 이동할 수 있습니다." :
                database.LastRefusal.Length > 0 ? database.LastRefusal : sheet.Unavailable;
            SetText(_databaseScreen.Q<Label>("databaseFeedback"), note.Length == 0 ? _databaseMoveNotice : "");
            Show(_databaseNote, note.Length > 0);
            SetText(_databaseNote, note);

            if(ReferenceEquals(_drawnDatabaseRows,sheet.Rows) && _drawnDatabaseFilter==_databaseFilter &&
                _drawnDatabaseNote==note && _drawnDatabaseCanMove==canMove)
                return;
            _drawnDatabaseRows=sheet.Rows;
            _drawnDatabaseFilter=_databaseFilter;
            _drawnDatabaseNote=note;
            _drawnDatabaseCanMove=canMove;
            SetText(
                _databaseSubtitle,
                sheet.IsEmpty
                    ? "아직 가진 플러그인이 없습니다. 성공 철수에서 학습하면 여기에 들어옵니다"
                    : "플러그인을 검색하고 보관 위치를 변경할 수 있습니다.");
            RebuildDatabaseSlots(sheet);
        }

        private void RebuildDatabaseSlots(in PluginDatabaseSheet sheet)
        {
            if (_databaseSlots == null)
                return;

            _databaseSlots.Clear();
            if (_databaseFilters != null)
            {
                _databaseFilters.Clear();
                AddDatabaseFilter(_databaseFilters, null, $"전체 {sheet.Rows.Count}");
                AddDatabaseFilter(_databaseFilters, PluginHolding.Archive, $"보관 {sheet.ArchiveCount}");
                AddDatabaseFilter(_databaseFilters, PluginHolding.Loadout, $"출전 {sheet.LoadoutCount}");
            }

            var rows = sheet.Filtered(_databaseFilter, _databaseQuery, _databaseGrade, _databaseOrder);
            int pages = Mathf.Max(1, (rows.Count + DatabasePageSize - 1) / DatabasePageSize);
            _databasePage = Mathf.Clamp(_databasePage, 0, pages - 1);
            int first = _databasePage * DatabasePageSize;
            int last = Mathf.Min(rows.Count, first + DatabasePageSize);
            SetText(_databaseResults, $"검색 결과 {rows.Count} / {sheet.Rows.Count}");
            SetText(_databasePageLabel, $"{_databasePage + 1} / {pages}");
            _databasePrev?.SetEnabled(_databasePage > 0);
            _databaseNext?.SetEnabled(_databasePage + 1 < pages);

            _databaseSelected = null;
            for (int i = first; i < last; i++)
                if (rows[i].InstanceId == _databaseSelectedId) _databaseSelected = rows[i];
            if (!_databaseSelected.HasValue && first < last) _databaseSelected = rows[first];
            _databaseSelectedId = _databaseSelected?.InstanceId;
            for (int i = first; i < last; i++)
            {
                PluginDatabaseRow row = rows[i];
                var button = new Button()
                {
                    text = row.Name + " · " + row.LevelLabel + "\n" +
                        row.GradeLabel + " · " + PluginDatabaseSheet.LabelOf(row.Holding),
                    name = "databaseChoice" + i,
                };
                BindDynamicClick(button, () => CanUseGameplayModal && DatabaseOpen, () =>
                {
                    _databaseSelectedId = row.InstanceId;
                    _drawnDatabaseRows = null;
                    DrawDatabase();
                });
                button.AddToClassList("terminal-picker");
                button.AddToClassList("database-picker");
                button.EnableInClassList("terminal-picker--selected", row.InstanceId == _databaseSelectedId);
                button.EnableInClassList("database-picker--rare", row.IsKnownHere && row.Rarity == PluginRarity.Rare);
                button.EnableInClassList("database-picker--legendary", row.IsKnownHere && row.Rarity == PluginRarity.Legendary);
                _databaseSlots.Add(button);
            }
            if (rows.Count == 0)
                _databaseSlots.Add(Line("database-risk", "조건에 맞는 플러그인이 없습니다."));
            DrawDatabaseDetail(sheet);
        }

        private void DrawDatabaseDetail(in PluginDatabaseSheet sheet)
        {
            _databaseDetail?.Clear();
            _databaseMove?.SetEnabled(false);
            if (!_databaseSelected.HasValue)
            {
                _databaseDetail?.Add(Line("database-risk", "플러그인을 선택하세요."));
                if (_databaseMove != null) _databaseMove.text = "선택 없음";
                return;
            }

            var row = _databaseSelected.Value;
            if (_databaseDetail != null)
            {
                _databaseDetail.Add(Line("terminal-preview__title", row.Name));
                _databaseDetail.Add(Line("learn-slot__grade", row.GradeLabel + " · " + row.LevelLabel));
                _databaseDetail.Add(Line("database-section", "효과 (기본 설명)"));
                _databaseDetail.Add(Line("learn-slot__effect", row.Effect));
                if (row.IsKnownHere)
                {
                    _databaseDetail.Add(Line("database-section", "성장 및 보유"));
                    _databaseDetail.Add(Line("database-destination", row.LevelProgressLabel));
                    var owned = sheet.CountDefinition(row.ProposalId);
                    _databaseDetail.Add(Line("database-destination",
                        $"동일 종류 보유 {owned.archive + owned.loadout}개 · 보관 {owned.archive} / 출전 {owned.loadout}"));
                    _databaseDetail.Add(Line("database-destination", "개별 저장 인스턴스 수이며 런 내 중첩 레벨과 다릅니다."));
                }
                _databaseDetail.Add(Line("database-section", "보관 위치 및 이동 결과"));
                _databaseDetail.Add(Line("learn-slot__grade",
                    PluginDatabaseSheet.LabelOf(row.Holding) + " → " + PluginDatabaseSheet.LabelOf(row.MovesTo)));
                var risk = Line("database-risk", row.RiskLabel);
                risk.EnableInClassList("database-risk--exposed", row.Holding == PluginHolding.Loadout);
                _databaseDetail.Add(risk);
                _databaseDetail.Add(Line("database-destination", row.PreviewRisk));
                _databaseDetail.Add(Line("database-destination", "인스턴스: " + row.InstanceId));
                if (!row.IsKnownHere)
                    _databaseDetail.Add(Line("database-risk", "현재 빌드에서는 전투 효과를 확인할 수 없습니다."));
            }
            if (_databaseMove != null)
            {
                _databaseMove.text = row.Holding == PluginHolding.Archive ? "선택 항목 출전" : "선택 항목 보관";
                _databaseMove.SetEnabled(sheet.CanMove && CanEditDatabase);
            }
        }

        private void ResetDatabaseBrowse()
        {
            _databasePage = 0;
            _databaseSelectedId = null;
            _drawnDatabaseRows = null;
            DrawDatabase();
        }

        private void AddDatabaseFilter(VisualElement parent, PluginHolding? holding, string label)
        {
            var button = new Button() { text = label };
            BindDynamicClick(button, () => CanUseGameplayModal && DatabaseOpen, () =>
            {
                _databaseFilter = holding;
                ResetDatabaseBrowse();
            });
            button.AddToClassList("database-filter");
            button.EnableInClassList("database-filter--selected", _databaseFilter == holding);
            parent.Add(button);
        }

        private void MovePlugin(PluginDatabaseRow row)
        {
            if (!CanEditDatabase || !database.CanMove)
            {
                Sound(AudioCue.UiRefuse);
                _drawnDatabaseRows = null;
                DrawDatabase();
                return;
            }

            bool moved = database.TryMove(row);
            _databaseMoveNotice = moved ? $"{row.Name} · " +
                (row.Holding == PluginHolding.Archive ? "출전으로 이동" : "보관함으로 이동") : string.Empty;
            Sound(moved ? AudioCue.UiConfirm : AudioCue.UiRefuse);

            // Redrawn either way: a refusal is as much a change to what the screen says as a
            // move is, and the signature would otherwise hold the old list.
            _drawnDatabaseRows = null;
            DrawDatabase();
        }

        private void DrawExtract()
        {
            HardwareAreaRuntime standing = CurrentArea();
            if (standing == null || !standing.IsExtractionArmed)
            {
                // Stepped off the pad: the refusal to extract is spent, and the screen may open
                // again the next time they stand on it.
                _extractDismissed = false;
                _drawnExtractArea = null;
                _extractSignature = string.Empty;
                _extractSlots?.Clear();
                Show(_extractScreen, false);
                return;
            }

            bool open = ExtractOpen;
            Show(_extractScreen, open);
            if (_extractScreen == null || !open)
                return;

            ExtractionLearning learning = standing.Learning;
            SetText(
                _extractCount,
                $"학습 {learning.ChosenCount} / {ExtractionLearning.MaxLearned}");

            string note = NoteFor(learning);
            Show(_extractNote, note.Length > 0);
            SetText(_extractNote, note);

            string signature =
                $"{learning.Candidates.Count}|{learning.ChosenCount}|{note}";
            foreach (var candidate in learning.Candidates)
                signature += $"|{candidate.DocumentKey}:{candidate.ProposalId}:{candidate.Rarity}:{learning.IsChosen(candidate.DocumentKey)}";
            if (ReferenceEquals(_drawnExtractArea, standing) && signature == _extractSignature)
                return;

            _drawnExtractArea = standing;
            _extractSignature = signature;
            SetText(
                _extractSubtitle,
                learning.Candidates.Count > 0
                    ? $"이 의뢰에서 얻은 일반·레어 중 최대 {ExtractionLearning.MaxLearned}개를 학습합니다"
                    : "학습할 수 있는 카드가 없습니다. 철수는 그대로 할 수 있습니다");
            RebuildExtractSlots(standing, learning);
        }

        /// <summary>
        /// What the screen says beyond the list: a refusal the player just hit, or the cards
        /// that exist but cannot be offered. Both are said rather than left as a shorter list.
        /// </summary>
        private static string NoteFor(ExtractionLearning learning)
        {
            if (learning.LastRefusal.Length > 0)
                return learning.LastRefusal;

            var parts = new System.Collections.Generic.List<string>();
            if (learning.UnlearnableCarried > 0)
                parts.Add($"전설 {learning.UnlearnableCarried}개는 학습할 수 없습니다");

            // [미확정] D-002: what may be done with a 학습 플러그인 carried into the 의뢰 is
            // undecided, so those are not offered - and saying so is the difference between a
            // rule waiting for approval and a list that looks wrong.
            if (learning.CarriedInFromBefore > 0)
                parts.Add($"이미 학습한 {learning.CarriedInFromBefore}개는 아직 회수할 수 없습니다");

            return string.Join(" · ", parts);
        }

        private void RebuildExtractSlots(HardwareAreaRuntime standing, ExtractionLearning learning)
        {
            if (_extractSlots == null)
                return;

            _extractSlots.Clear();

            if (learning.Candidates.Count == 0)
            {
                var empty = new Label("0개 학습도 완전한 철수입니다.");
                empty.AddToClassList("extract__empty");
                _extractSlots.Add(empty);
                return;
            }

            for (int i = 0; i < learning.Candidates.Count; ++i)
            {
                LearnCandidate candidate = learning.Candidates[i];
                string key = candidate.DocumentKey;
                bool chosen = learning.IsChosen(key);

                var panel = new VisualElement();
                panel.AddToClassList("learn-slot");
                if (chosen)
                    panel.AddToClassList("learn-slot--chosen");
                if (candidate.Rarity == PluginRarity.Rare)
                    panel.AddToClassList("learn-slot--rare");

                var row = new VisualElement();
                row.AddToClassList("learn-slot__row");

                PluginCardText text = PluginCardTexts.For(candidate.ProposalId);
                var titles = new VisualElement();
                titles.Add(Line("learn-slot__grade", PluginCardTexts.LabelOf(candidate.Rarity)));
                titles.Add(Line("learn-slot__name", text.Name));
                row.Add(titles);

                var pick = new Button()
                {
                    text = chosen ? "해제" : "학습",
                };
                BindDynamicClick(pick, () => CanUseGameplayModal && ExtractOpen && ReferenceEquals(standing, CurrentArea()), () => ToggleLearn(standing, key));
                pick.AddToClassList("learn-slot__pick");
                pick.AddToClassList("reward-slot__take");

                // A full selection still lets a chosen card be unticked, or the player could
                // never change their mind without leaving the pad.
                pick.SetEnabled(chosen || learning.HasRoom);
                row.Add(pick);

                panel.Add(row);
                panel.Add(Line("learn-slot__effect", text.Effect));
                _extractSlots.Add(panel);
            }
        }

        private void ToggleLearn(HardwareAreaRuntime standing, string documentKey)
        {
            if (standing == null || standing != CurrentArea() || !ExtractOpen)
                return;

            standing.Learning.Toggle(documentKey);
            _extractSignature = string.Empty;
            DrawExtract();
        }

        private void ConfirmExtraction()
        {
            HardwareAreaRuntime standing = CurrentArea();
            if (standing == null || !ExtractOpen)
                return;

            // Through the area runtime, so the button and the key press are the same path and
            // the pad's own arming check still applies.
            standing.RequestExtraction();
        }

        public void KeepExploring()
        {
            if (!ExtractOpen) return;
            _extractDismissed = true;
            _extractSignature = string.Empty;
            _extractSlots?.Clear();
            Show(_extractScreen, false);
            SuspendCombatInput(false);
        }

        private void DrawReward()
        {
            bool open = RewardOpen;
            Show(_rewardScreen, open);

            if (_rewardScreen == null || !open)
            {
                _rewardSlots?.Clear();
                _rewardSignature = string.Empty;
                return;
            }

            RewardSession session = rewards.Session;
            RewardScreen screen = session.Screen;

            SetText(_rewardRerolls, $"의뢰 공용 리롤 {session.RerollsLeft} / {session.TotalRerollsGranted}");
            Show(_rewardRefusal, session.LastRefusal.Length > 0);
            SetText(_rewardRefusal, session.LastRefusal);

            PluginLoadout held = session.Loadout;
            string signature = $"{session.OfferRevision}|{screen}|{session.ScreensThisMission}|{session.IsChallenge}|{session.RewardLevel}|{session.PendingCount}|{session.RerollsLeft}|{session.LastRefusal}|{held?.OwnedCount ?? -1}";
            foreach (RewardCard card in screen.Cards)
                if (!card.IsEmpty)
                    signature += $"|{held?.LevelOf(card.Definition.ProposalId) ?? 0}:{held?.IsSuppressed(card.Definition.ProposalId) ?? false}";
            if (signature == _rewardSignature)
                return;

            _rewardSignature = signature;
            string source = session.IsChallenge ? "정예 도전 보상" :
                session.RewardLevel > 0 ? $"의뢰 Lv.{session.RewardLevel} 달성 보상" : "구역 정화 보상";
            string pending = session.PendingCount > 0 ? $" · 대기 {session.PendingCount}회" : string.Empty;
            SetText(_rewardSubtitle, $"{source} · {screen.Offered}장 중 1장 선택 · 의뢰 소지 {held?.OwnedCount ?? 0}개{pending}");
            RebuildRewardSlots(session, screen);
        }

        private void RebuildRewardSlots(RewardSession session, RewardScreen screen)
        {
            if (_rewardSlots == null)
                return;

            _rewardSlots.Clear();
            long revision = session.OfferRevision;

            for (int i = 0; i < screen.Cards.Count; ++i)
            {
                RewardCard card = screen.Cards[i];
                int slot = i;

                var panel = new VisualElement();
                panel.AddToClassList("reward-slot");

                if (card.IsEmpty)
                {
                    // [확정] D-007: 전체 후보가 부족하면 유효한 것만 표시한다. An empty slot says
                    // so rather than vanishing, or the screen looks like it dealt two cards.
                    panel.AddToClassList("reward-slot--empty");
                    panel.Add(Line("reward-slot__grade", "—"));
                    panel.Add(Line("reward-slot__name", "남은 후보 없음"));
                    panel.Add(Line("reward-slot__effect", "이 등급과 그 아래에 줄 수 있는 플러그인이 없습니다."));
                    var rerollEmpty = new Button() { name = $"rewardReroll{slot}", text = "이 카드 리롤" };
                    BindDynamicClick(rerollEmpty, () => CanUseGameplayModal && RewardOpen, () => { if (ReferenceEquals(rewards?.Session, session) && session.IsCurrentOffer(revision)) RerollReward(slot); });
                    rerollEmpty.AddToClassList("reward-slot__reroll");
                    rerollEmpty.SetEnabled(session.RerollsLeft > 0);
                    panel.Add(rerollEmpty);
                    _rewardSlots.Add(panel);
                    continue;
                }

                PluginRarity grade = card.Definition.Rarity;
                if (grade == PluginRarity.Rare)
                    panel.AddToClassList("reward-slot--rare");
                else if (grade == PluginRarity.Legendary)
                    panel.AddToClassList("reward-slot--legendary");

                PluginCardText text = PluginCardTexts.For(card.Definition.ProposalId);
                RewardCardPreview preview = RewardCardPreview.For(card, session.Loadout);
                string emblem = grade == PluginRarity.Legendary ? "◆◆◆" : grade == PluginRarity.Rare ? "◆◆" : "◆";
                panel.Add(Line("reward-slot__grade", emblem + "  " + PluginCardTexts.LabelOf(grade)));
                panel.Add(Line("reward-slot__name", text.Name));
                panel.Add(Line("reward-slot__level", preview.LevelText));
                panel.Add(Line("reward-slot__ownership", preview.Suppressed
                    ? "출전 소지 · 감염 비활성 (강화 후에도 비활성)" : "의뢰 소지 · 영구 보관 아님"));
                if (card.FellBack)
                    panel.Add(Line("reward-slot__fallback",
                        $"{PluginCardTexts.LabelOf(card.RolledGrade)} 후보 부족 · 하위 등급 대체"));

                panel.Add(Line("reward-slot__effect", text.Effect));
                var values = new VisualElement();
                values.AddToClassList("reward-slot__values");
                values.Add(Line("reward-slot__values-heading", preview.Owned ? "현재 → 강화 후" : "획득 시 수치"));
                foreach (string row in preview.Lines())
                    values.Add(Line("reward-slot__value", row));
                panel.Add(values);

                var buttons = new VisualElement();
                buttons.AddToClassList("reward-slot__buttons");

                var take = new Button() { name = $"rewardTake{slot}", text = preview.Owned ? "강화" : "획득" };
                BindDynamicClick(take, () => CanUseGameplayModal && RewardOpen, () => { if (ReferenceEquals(rewards?.Session, session) && session.IsCurrentOffer(revision)) TakeReward(slot); });
                take.AddToClassList("reward-slot__take");
                take.SetEnabled(session.Loadout != null && !preview.AtCap);
                buttons.Add(take);

                var reroll = new Button() { name = $"rewardReroll{slot}", text = "이 카드 리롤" };
                BindDynamicClick(reroll, () => CanUseGameplayModal && RewardOpen, () => { if (ReferenceEquals(rewards?.Session, session) && session.IsCurrentOffer(revision)) RerollReward(slot); });
                reroll.AddToClassList("reward-slot__reroll");
                reroll.SetEnabled(session.RerollsLeft > 0);
                buttons.Add(reroll);

                panel.Add(buttons);
                _rewardSlots.Add(panel);
            }
        }

        private static Label Line(string className, string text)
        {
            var label = new Label(text);
            label.AddToClassList(className);
            label.pickingMode = PickingMode.Ignore;
            return label;
        }

        /// <summary>
        /// The 음량 rows, built once. [초안] docs/05 section 6: BGM·효과음·UI·마스터 볼륨
        /// 분리 and 음소거 저장/복구 - a mute is its own control rather than a volume of zero,
        /// so unmuting gives the player back the level they had.
        /// </summary>
        private void BuildVolumeRows()
        {
            if (_settingsVolumes == null)
                return;

            _settingsVolumes.Clear();

            var heading = new Label("음량");
            heading.AddToClassList("key-group");
            heading.pickingMode = PickingMode.Ignore;
            _settingsVolumes.Add(heading);

            for (int i = 0; i < AudioMix.All.Length; ++i)
            {
                AudioBus bus = AudioMix.All[i];
                int index = i;

                var row = new VisualElement();
                row.AddToClassList("volume-row");

                var name = new Label(AudioMix.LabelOf(bus));
                name.AddToClassList("volume-row__name");
                name.pickingMode = PickingMode.Ignore;
                row.Add(name);

                var slider = new SliderInt(0, AudioMix.FullPercent);
                slider.AddToClassList("volume-row__slider");
                BindValue<int>(slider, change => OnVolumeChanged(bus, change.newValue));
                row.Add(slider);

                var value = new Label();
                value.AddToClassList("volume-row__value");
                value.pickingMode = PickingMode.Ignore;
                row.Add(value);

                var mute = new Toggle("음소거");
                mute.AddToClassList("volume-row__mute");
                BindValue<bool>(mute, change => OnMuteChanged(bus, change.newValue));
                row.Add(mute);

                _volumeRows[index] = row;
                _volumeSliders[index] = slider;
                _volumeValues[index] = value;
                _volumeMutes[index] = mute;
                _settingsVolumes.Add(row);
            }
        }

        private void OnVolumeChanged(AudioBus bus, int percent)
        {
            if (gameAudio == null)
                return;

            gameAudio.ApplyMix(gameAudio.Mix.WithPercent(bus, percent));
            DrawVolumes();
        }

        private void OnMuteChanged(AudioBus bus, bool muted)
        {
            if (gameAudio == null)
                return;

            // A toggle is one decision, so it is written straight away.
            gameAudio.SetMix(gameAudio.Mix.WithMuted(bus, muted), out _);
            DrawVolumes();
        }

        private void DrawVolumes()
        {
            AudioMix mix = gameAudio != null ? gameAudio.Mix : AudioMix.Default;

            for (int i = 0; i < AudioMix.All.Length; ++i)
            {
                AudioBus bus = AudioMix.All[i];
                int percent = mix.PercentOf(bus);

                if (_volumeSliders[i] != null && _volumeSliders[i].value != percent)
                    _volumeSliders[i].SetValueWithoutNotify(percent);

                if (_volumeMutes[i] != null && _volumeMutes[i].value != mix.MutedOf(bus))
                    _volumeMutes[i].SetValueWithoutNotify(mix.MutedOf(bus));

                if (_volumeValues[i] != null)
                    SetText(_volumeValues[i],mix.MutedOf(bus) ? "음소거" : $"{percent}%");

                Toggle(_volumeRows[i], VolumeSilent, mix.IsSilent(bus));
            }
        }

        private void DrawSettings()
        {
            Show(_settingsScreen, SettingsOpen);
            if (_settingsScreen == null || !SettingsOpen)
                return;

            Show(_settingsScreen.Q("settingsGraphics"), _graphicsTab);
            Show(_settingsVolumes, !_graphicsTab);
            Show(_settingsRows, !_graphicsTab);
            Show(_settingsScreen.Q("settingsKeysTitle"), !_graphicsTab);
            Show(_settingsReset, !_graphicsTab);
            if (_graphicsTab) _graphics.Open(_settingsScreen.Q("settingsGraphics"));
            DrawVolumes();

            Show(_settingsMessage, Capture.HasMessage);
            SetText(_settingsMessage, Capture.Message);
            Toggle(_settingsMessage, SettingsMessageFailure, Capture.IsFailure);

            IReadOnlyList<InputBindingConflict> clashes =
                bindings != null ? bindings.Table.Conflicts() : System.Array.Empty<InputBindingConflict>();

            Show(_settingsConflicts, clashes.Count > 0);
            if (clashes.Count > 0)
                SetText(_settingsConflicts, $"키 중복 {clashes.Count}건: {clashes[0]}");

            string signature = Signature(clashes.Count);
            if (signature == _settingsSignature)
                return;

            _settingsSignature = signature;
            RebuildSettingsRows();
        }

        private string Signature(int conflicts)
        {
            if (bindings == null)
                return "none";

            var text = new System.Text.StringBuilder();
            text.Append(Capture.BindingId).Append('|').Append(conflicts).Append('|');

            IReadOnlyList<KeyBindingSlot> slots = bindings.Table.Slots;
            for (int i = 0; i < slots.Count; ++i)
                text.Append(slots[i].CurrentPath).Append(',');

            return text.ToString();
        }

        private void RebuildSettingsRows()
        {
            if (_settingsRows == null)
                return;

            _settingsRows.Clear();
            if (bindings == null)
                return;

            IReadOnlyList<KeyBindingSlot> slots = bindings.Table.Slots;
            for (int i = 0; i < slots.Count; ++i)
            {
                KeyBindingSlot slot = slots[i];

                // A composite's own row is a heading for the four under it, not a key.
                if (slot.Kind == KeyBindingKind.CompositeHeader)
                {
                    var group = new Label(slot.Label);
                    group.AddToClassList("key-group");
                    group.pickingMode = PickingMode.Ignore;
                    _settingsRows.Add(group);
                    continue;
                }

                var line = new VisualElement();
                line.AddToClassList("key-row");

                var name = new Label(slot.Label);
                name.AddToClassList("key-row__name");
                name.pickingMode = PickingMode.Ignore;
                line.Add(name);

                if (slot.Kind == KeyBindingKind.Pointer)
                {
                    // Listed and refused with a reason. [확정] docs/02 section 7: 마우스 조준.
                    var why = new Label($"{slot.DisplayKey} · 변경 불가");
                    why.AddToClassList("key-row__why");
                    why.pickingMode = PickingMode.Ignore;
                    line.Add(why);
                    _settingsRows.Add(line);
                    continue;
                }

                bool listening = Capture.IsListening && Capture.BindingId == slot.BindingId;
                string id = slot.BindingId;
                var cap = new Button()
                {
                    text = listening ? "키를 누르세요" : slot.DisplayKey,
                };
                BindDynamicClick(cap, () => SettingsOpen && !_graphicsTab, () => BeginCapture(id));
                cap.AddToClassList("key-row__cap");
                Toggle(cap, KeyCapChanged, slot.IsOverridden);
                Toggle(cap, KeyCapListening, listening);
                line.Add(cap);

                _settingsRows.Add(line);
            }
        }

        /// <summary>
        /// The key cap to print for an action. The bindings are the source; the serialized
        /// string is only what a scene with no <see cref="InputBindingDirector"/> falls back
        /// to, because a HUD that printed Q while the player had moved 스킬 1 to Z would be
        /// teaching them the wrong key.
        /// </summary>
        public string KeyFor(string actionName, string fallback)
        {
            if (bindings == null)
                return fallback;

            string bound = bindings.DisplayKeyFor(actionName);
            return string.IsNullOrEmpty(bound) ? fallback : bound;
        }

        /// <summary>
        /// Whether this session is being written down. Read every tick rather than once,
        /// because a store that halts mid-session changes the answer and that is exactly the
        /// case the player most needs told.
        /// </summary>
        public HudSaveNotice GatherSaveNotice() =>
            save == null ? HudSaveNotice.None : HudSaveNotice.For(save.Readiness);

        private void DrawSaveNotice(HudSaveNotice notice)
        {
            Show(_saveNotice, notice.Shown);
            if (_saveNotice == null || !notice.Shown)
                return;

            _saveNotice.text = notice.Text;
            Toggle(_saveNotice, SaveNoticeFailure, notice.IsFailure);
        }

        /// <summary>
        /// The 백신 성장 터미널's screen. Open only while the player stands at the terminal in
        /// the hub: docs/00 section 6 makes the hub 실제 3D 공간, so this is what a terminal
        /// shows rather than a menu that can be opened anywhere.
        /// </summary>
        private void OpenGrowthScreen()
        {
            if (!InHub || !hub.IsInReach(HubTerminalKind.Growth)) return;
            _growthOpen = true;
            _growthBatch = 1;
            _growthCategory = 0;
            _growthResetPending = false;
            _growthQuantity?.SetValueWithoutNotify("1단계");
            _growthFilter?.SetValueWithoutNotify("전체");
            _drawnGrowthRows = null;
            if (_growthRows != null) _growthRows.scrollOffset = Vector2.zero;
            Sound(AudioCue.UiClick);
            SuspendCombatInput(true);
        }

        public void CloseGrowthScreen()
        {
            _growthOpen = false;
            _growthRows?.Clear();
            _growthResetPending = false;
            Show(_growthPanel, false);
            SuspendCombatInput(false);
        }

        public GrowthSheet GatherGrowth()
        {
            if (hub == null || hub.Growth == null)
                return GrowthSheet.Closed;

            bool inTheHub = hub.Flow == null || hub.Flow.Phase == MissionFlowPhase.Hub;
            bool atTerminal = inTheHub && hub.IsInReach(HubTerminalKind.Growth);
            return _growthOpen && atTerminal ? hub.Growth.ReadSheet(_growthBatch) : GrowthSheet.Closed;
        }

        private void DrawGrowth(in GrowthSheet sheet)
        {
            Show(_growthPanel, sheet.Shown);
            if (_growthPanel == null || !sheet.Shown)
            {
                _drawnGrowthRows=null;
                return;
            }

            bool rowsChanged=!ReferenceEquals(_drawnGrowthRows,sheet.Rows);
            if(rowsChanged)
            {
                SetText(_growthPoints, $"미사용 {sheet.UnusedPoints}p · 투자 {sheet.PointsSpent}p");
                long total = (long)sheet.UnusedPoints + sheet.PointsSpent;
                if (_growthBudget != null)
                {
                    _growthBudget.value = total > 0 ? (float)((double)sheet.PointsSpent / total) : 0f;
                    _growthBudget.title = $"투자 {sheet.PointsSpent} / {total}p";
                }
                int affordable = 0;
                foreach (var row in sheet.Rows) if (row.Affordable) affordable++;
                SetText(_growthSummary, $"{_growthBatch}단계 기준 투자 가능 {affordable} / {sheet.ConnectedCount}종 · 영구 투자 수치 (전투 보정 전)");
            }
            var vaccine = save != null ? save.Store?.Snapshot?.vaccine : null;
            SetText(_growthPanel.Q<Label>("growthIdentity"), vaccine == null
                ? "백신 저장 정보 없음"
                : $"영구 백신 Lv.{vaccine.permanentLevel} · 누적 {vaccine.permanentXp} XP · 복제 {vaccine.copiesRemaining}회");
            SetText(_growthPanel.Q<Label>("growthRisk"), vaccine == null
                ? "저장 확인 후 투자 가능"
                : "복제 시 영구 성장 보존 · 최종 파기 시 초기화");

            Show(_growthUnavailable, sheet.Unavailable.Length > 0);
            SetText(_growthUnavailable, sheet.Unavailable);

            Show(_growthRefusal, sheet.Refusal.Length > 0);
            SetText(_growthRefusal, sheet.Refusal);

            if (!sheet.CanInvest || sheet.PointsSpent <= 0) _growthResetPending = false;
            if (_growthRedistribute != null)
            {
                string text = _growthResetPending ? $"확인: 모든 투자 초기화 ({sheet.PointsSpent}p)" :
                    $"무료 재분배 ({sheet.PointsSpent}p 회수)";
                if (_growthRedistribute.text != text) _growthRedistribute.text = text;
                _growthRedistribute.SetEnabled(sheet.CanInvest && sheet.PointsSpent > 0);
            }
            Show(_growthResetCancel, _growthResetPending);

            // The table is twenty-two rows and changes only when a purchase lands. Rebuilding
            // it sixty times a second would be work for nothing.
            if (!rowsChanged) return;
            _drawnGrowthRows=sheet.Rows;
            RebuildGrowthRows(sheet);
        }

        private void RebuildGrowthRows(in GrowthSheet sheet)
        {
            if (_growthRows == null)
                return;

            Vector2 scroll = _growthRows.scrollOffset;
            _growthRows.Clear();
            int displayed = 0;

            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1 && sheet.ConnectedCount == sheet.Rows.Count) continue;
                bool heading = false;
                for (int i = 0; i < sheet.Rows.Count; ++i)
                {
                GrowthSheetRow row = sheet.Rows[i];
                if (row.Connected != (pass == 0)) continue;
                if (_growthCategory == 1 && !row.Affordable) continue;
                if (_growthCategory == 2 && row.Steps <= 0) continue;
                if (!heading)
                {
                    _growthRows.Add(Line("growth-section", pass == 0 ? "능력치" : "아직 연결되지 않은 능력치"));
                    heading = true;
                }
                displayed++;

                var line = new VisualElement();
                line.AddToClassList("growth-row");

                var left = new VisualElement();
                left.AddToClassList("growth-row__left");
                left.pickingMode = PickingMode.Ignore;

                var name = new Label(row.Steps > 0 ? $"{row.Name} x{row.Steps}" : row.Name);
                name.AddToClassList("growth-row__name");
                left.Add(name);

                if (row.Connected)
                {
                    left.Add(GrowthValues(row));
                    left.Add(Line("growth-row__remaining", $"누적 투자 {row.InvestedPoints}p · 이번 비용 {row.Cost}p"));
                    if (row.CapLabel.Length > 0)
                        left.Add(Line("growth-row__remaining", row.CapLabel));
                }
                else
                {
                    // The reason goes under the name, across the row's full width. Squeezed
                    // into the right-hand column it wrapped to three lines of unreadable text,
                    // which is a worse answer than no answer.
                    var why = new Label(row.Unavailable);
                    why.AddToClassList("growth-row__reason");
                    why.pickingMode = PickingMode.Ignore;
                    left.Add(why);
                }

                line.Add(left);

                if (row.Affordable)
                {
                    InvestableStat stat = row.Stat;
                    int steps = row.RequestedSteps;
                    var buy = new Button() { text = $"+{steps} · {row.Cost}p" };
                    BindDynamicClick(buy, () => CanUseGameplayModal && _growthOpen, () => Buy(stat, steps));
                    left.Add(Line("growth-row__remaining", $"투자 후 잔여 {sheet.UnusedPoints - row.Cost}p"));
                    buy.AddToClassList("growth-row__buy");
                    line.Add(buy);
                }
                else
                {
                    // Said, not hidden. A row the player cannot buy and is given no reason for
                    // reads as a broken button. The unconnected rows said their reason under
                    // the name already, so here they only need the word.
                    var state = new Label(row.PurchaseState(sheet.CanInvest));
                    state.AddToClassList("growth-row__why");
                    state.pickingMode = PickingMode.Ignore;
                    line.Add(state);
                }

                _growthRows.Add(line);
                }
            }
            if (displayed == 0) _growthRows.Add(Line("growth-row__reason", "조건에 맞는 능력치가 없습니다."));
            _growthRows.scrollOffset = scroll;
        }

        /// <summary>
        /// 구매 전후 값, as two elements. [확정] docs/05 section 2 forbids 저장 전 값 확정 표시,
        /// so the preview is drawn beside the current value and never in place of it.
        /// </summary>
        private static VisualElement GrowthValues(in GrowthSheetRow row)
        {
            var values = new VisualElement();
            values.AddToClassList("growth-row__values");
            values.pickingMode = PickingMode.Ignore;

            var current = new Label("현재 " + row.Current);
            current.AddToClassList("growth-row__current");
            values.Add(current);

            if (row.HasPreview)
            {
                var arrow = new Label("→");
                arrow.AddToClassList("growth-row__arrow");
                values.Add(arrow);

                var preview = new Label("예상 " + row.Preview);
                preview.AddToClassList("growth-row__preview");
                values.Add(preview);
            }

            if (row.CurrentReduction.Length > 0)
            {
                // 실제 방어감소율: the number beside 방어력 that says what the point bought.
                string text = row.PreviewReduction.Length > 0
                    ? $"감소 {row.CurrentReduction} → {row.PreviewReduction}"
                    : $"감소 {row.CurrentReduction}";

                var reduction = new Label(text);
                reduction.AddToClassList("growth-row__reduction");
                values.Add(reduction);
            }

            return values;
        }

        /// <summary>
        /// Keeps the key caps on the skill slots current. Written only when the text changes:
        /// a rebind happens in a menu, a handful of times in a session at most.
        /// </summary>
        private void DrawSkillKeys()
        {
            for (int i = 0; i < HudSnapshot.SkillSlots; ++i)
            {
                if (_skillKeyLabels[i] == null)
                    continue;

                string fallback = skillKeys != null && i < skillKeys.Length ? skillKeys[i] : string.Empty;
                string text = KeyFor(SkillActions[i], fallback);

                if (_skillKeyLabels[i].text != text)
                    _skillKeyLabels[i].text = text;
            }
        }

        private void Buy(InvestableStat stat, int steps)
        {
            var sheet = GatherGrowth();
            if (!sheet.Shown || !sheet.CanInvest || steps != _growthBatch) return;
            foreach (var row in sheet.Rows)
                if (row.Stat == stat && row.Affordable)
                {
                    _growthResetPending = false;
                    Sound(hub.Growth.TryInvest(stat, steps) ? AudioCue.UiConfirm : AudioCue.UiRefuse);
                    DrawGrowth(GatherGrowth());
                    return;
                }
        }

        private void Redistribute()
        {
            var sheet = GatherGrowth();
            if (!sheet.Shown || !sheet.CanInvest || sheet.PointsSpent <= 0) return;
            if (!_growthResetPending)
            {
                _growthResetPending = true;
                DrawGrowth(sheet);
                return;
            }
            _growthResetPending = false;
            Sound(hub.Growth.TryRedistribute() ? AudioCue.UiConfirm : AudioCue.UiRefuse);
            DrawGrowth(GatherGrowth());
        }

        /// <summary>
        /// The 사망 화면's reading, taken from the ledger and from what permanent state
        /// answered - never from the clone counter alone, because 복제 0 and a destroyed
        /// vaccine look identical in it.
        /// </summary>
        public DeathScreenSnapshot GatherDeath()
        {
            if (deaths == null)
                return DeathScreenSnapshot.None;

            RunDeathLedger ledger = deaths.Ledger;
            if (deaths.ResultDismissed)
                return DeathScreenSnapshot.None;
            VaccineSaveState vaccine = save != null ? save.Store?.Snapshot?.vaccine : null;

            return DeathScreenSnapshot.From(
                ledger.Phase,
                ledger.RegisteredDeathId,
                ledger.LastFailureReason,
                commitConnected: deaths.HasCommitService,
                vaccineAlive: deaths.VaccineSurvivedCommit,
                clonesRemaining: vaccine != null ? vaccine.copiesRemaining : 0,
                deathCount: vaccine != null ? vaccine.deathCount : 0,
                numbersAvailable: vaccine != null);
        }

        public void ContinueAfterDeath()
        {
            if (SettingsOpen || deaths == null || !deaths.DismissSettledResult())
                return;

            // Do not depend on another simulation tick or a successful panel rebind to
            // remove an acknowledged result and release its input block.
            Death = DeathScreenSnapshot.None;
            DrawDeath(Death);
            SuspendCombatInput(false);
            Redraw();
        }

        private void DrawDeath(DeathScreenSnapshot death)
        {
            Show(_deathScreen, death.Shown);
            if (_deathScreen == null || !death.Shown)
            {
                _deathSignature = string.Empty;
                return;
            }

            Show(_deathContinue, death.Phase == DeathScreenPhase.Settled);
            Show(_deathRetry, death.Phase == DeathScreenPhase.CommitFailed && deaths.HasCommitService);
            Show(_deathTitleButton, death.Phase == DeathScreenPhase.Destroyed ||
                (death.Phase == DeathScreenPhase.AwaitingCommit && !deaths.HasCommitService));
            Toggle(_deathScreen, DeathPending, death.Phase == DeathScreenPhase.AwaitingCommit);
            Toggle(_deathScreen, DeathFailed, death.Phase == DeathScreenPhase.CommitFailed);
            Toggle(_deathScreen, DeathDestroyed, death.Phase == DeathScreenPhase.Destroyed);

            // The whole screen changes only when the death does, which is at most four times in
            // a vaccine's life. Rewriting six labels every tick would be work for nothing.
            string signature = death.Phase + "|" + death.DeathIdText + "|" + death.Status;
            if (signature == _deathSignature)
                return;

            _deathSignature = signature;

            SetText(_deathTitle, death.Title);
            SetText(_deathStatus, death.Status);
            SetText(_deathDetail, death.Detail);
            SetText(_deathNext, death.NextStep);
            SetText(_deathId, death.DeathIdText);

            Show(_deathCounts, death.NumbersKnown);
            if (death.NumbersKnown)
            {
                SetText(_deathClones, $"복제 잔여 {death.ClonesRemaining}");
                SetText(_deathRemaining, $"파기까지 {death.DeathsLeft}회");
            }

            Show(_deathUnsettled, death.Unsettled.Count > 0);
            if (_deathUnsettled == null)
                return;

            _deathUnsettled.Clear();
            for (int i = 0; i < death.Unsettled.Count; ++i)
            {
                var line = new Label(death.Unsettled[i]);
                line.AddToClassList("death__unsettled-line");
                line.pickingMode = PickingMode.Ignore;
                _deathUnsettled.Add(line);
            }
        }

        private static void SetText(Label label, string text)
        {
            if (label != null && label.text != text)
                label.text = text;
        }

        // A queued callback from a removed card must not act on a newly opened
        // screen. Check the actual current UXML subtree as well as modal state.
        private bool CanUseDynamicControl(Button button)
        {
            if (!isActiveAndEnabled || button == null || !button.enabledInHierarchy ||
                _boundHud == null || _document == null ||
                !ReferenceEquals(_document.rootVisualElement?.Q("hud"), _boundHud))
                return false;
            for (VisualElement element = button; element != null; element = element.parent)
                if (ReferenceEquals(element, _boundHud)) return true;
            return false;
        }

        private void BindDynamicClick(Button button, System.Func<bool> allowed, System.Action action)
        {
            button.clicked += () =>
            {
                if (CanUseDynamicControl(button) && allowed()) action();
            };
        }

        private bool CanUseGameplayModal => !SettingsOpen && !DeathOwnsInput;

        private void BindClick(Button button, System.Action action)
        {
            if (button == null) return;
            button.clicked += action;
            _unbindControls.Add(() => button.clicked -= action);
        }

        private void BindValue<T>(INotifyValueChanged<T> control, EventCallback<ChangeEvent<T>> callback)
        {
            if (control == null) return;
            control.RegisterValueChangedCallback(callback);
            _unbindControls.Add(() => control.UnregisterValueChangedCallback(callback));
        }

        private void UnbindHud()
        {
            foreach (var release in _unbindControls) release();
            _unbindControls.Clear();
            _areaMap?.RemoveFromHierarchy();
            _areaMap = null;
            _boundHud = null;
            _drawnExtractArea = null;
            _hasDrawnSnapshot = false;
            _skillSignature = _rewardSignature = _extractSignature =
                _settingsSignature = _deathSignature = string.Empty;
            _drawnBoard.Clear();
            _drawnGrowthRows = null;
            _drawnDatabaseRows = null;
        }

        private bool Bind()
        {
            VisualElement documentRoot = _document != null ? _document.rootVisualElement : null;
            VisualElement root = documentRoot?.Q("hud");
            // UIDocument may preserve its outer root while replacing the UXML subtree.
            if (root != null && ReferenceEquals(root, _boundHud))
                return true;

            if (_boundHud != null)
            {
                _graphics.Close();
                _actorVitals.Clear();
                UnbindHud();
            }
            if (root == null) return false;

            // Validate before registering any event. A failed bind can be retried
            // without accumulating callbacks on an incomplete document.
            bool complete = root.Q<ProgressBar>("healthBar") != null &&
                root.Q<ProgressBar>("manaBar") != null && root.Q("areaPanel") != null;
            for (int i = 0; complete && i < HudSnapshot.SkillSlots; i++)
                complete = root.Q<ProgressBar>($"skillBar{i}") != null;
            if (!complete)
            {
                if (!ReferenceEquals(_invalidHud, root))
                    Debug.LogError($"{name}: the HUD document is missing required elements.", this);
                _invalidHud = root;
                return false;
            }
            _invalidHud = null;

            _actorVitalsLayer = root.Q("actorVitalsLayer");

            _bossPanel = root.Q<VisualElement>("bossPanel");
            _bossName = root.Q<Label>("bossName");
            _bossHealthBar = root.Q<ProgressBar>("bossHealthBar");

            _shieldRow = root.Q<VisualElement>("shieldRow");
            _shieldValue = root.Q<Label>("shieldValue");
            _healthBar = root.Q<ProgressBar>("healthBar");
            _manaBar = root.Q<ProgressBar>("manaBar");

            for (int i = 0; i < HudSnapshot.SkillSlots; ++i)
            {
                _skillSlots[i] = root.Q<VisualElement>($"skillSlot{i}");
                _skillBars[i] = root.Q<ProgressBar>($"skillBar{i}");
                _skillKeyLabels[i] = root.Q<Label>($"skillKey{i}");

                if (_skillKeyLabels[i] == null)
                    continue;

                string fallback = skillKeys != null && i < skillKeys.Length ? skillKeys[i] : string.Empty;
                _skillKeyLabels[i].text = KeyFor(SkillActions[i], fallback);
            }

            _saveNotice = root.Q<Label>("saveNotice");
            _sessionMenu = root.Q("sessionMenu");
            _sessionEnter = root.Q<Button>("sessionEnter");
            _sessionSettings = root.Q<Button>("sessionSettings");
            _sessionQuit = root.Q<Button>("sessionQuit");
            _sessionReopen = root.Q<Button>("sessionReopen");
            _sessionControls = root.Q<Label>("sessionControls");
            _sessionGuide = root.Q<Button>("sessionGuide");
            if (_sessionGuide != null) BindClick(_sessionGuide, ToggleOnboarding);
            if (_sessionEnter != null) BindClick(_sessionEnter, EnterSession);
            if (_sessionSettings != null) BindClick(_sessionSettings, OpenSettings);
            if (_sessionQuit != null) BindClick(_sessionQuit, Application.Quit);
            _sessionTitle = root.Q<Button>("sessionTitle");
            if (_sessionTitle != null) BindClick(_sessionTitle, ReturnToTitle);
            if (_sessionReopen != null) BindClick(_sessionReopen, OpenSessionMenu);

            _skillScreen = root.Q<VisualElement>("skillScreen");
            _skillSubtitle = root.Q<Label>("skillSubtitle");
            _skillSlotRow = root.Q<VisualElement>("skillSlotRow");
            _skillPool = root.Q<ScrollView>("skillPool");
            _skillPreview = root.Q("skillPreview");
            _skillSearch = root.Q<TextField>("skillSearch");
            _skillFilter = root.Q<DropdownField>("skillFilter");
            _skillCount = root.Q<Label>("skillCount");
            _skillChange = root.Q<Label>("skillChange");
            _skillEquipSelected = root.Q<Button>("skillEquipSelected");
            if (_skillFilter != null)
            {
                _skillFilter.choices = new List<string> { "전체", "공격", "이동", "생존" };
                _skillFilter.SetValueWithoutNotify("전체");
                BindValue<string>(_skillFilter, _ =>
                {
                    _skillCategory = _skillFilter.index;
                    _skillSignature = string.Empty;
                    DrawSkillScreen();
                });
            }
            BindValue<string>(_skillSearch, change =>
            {
                _skillQuery = change.newValue ?? string.Empty;
                _skillSignature = string.Empty;
                DrawSkillScreen();
            });
            if (_skillEquipSelected != null)
                BindClick(_skillEquipSelected, () =>
                {
                    if (!string.IsNullOrEmpty(_skillActionKey))
                    {
                        EquipSkill(_skillActionKey);
                        DrawSkillScreen();
                    }
                });
            _skillMessage = root.Q<Label>("skillMessage");
            _skillClose = root.Q<Button>("skillClose");

            if (_skillClose != null)
                BindClick(_skillClose, CloseSkillScreen);

            _databaseScreen = root.Q<VisualElement>("databaseScreen");
            _databaseSubtitle = root.Q<Label>("databaseSubtitle");
            _databaseSlots = root.Q<VisualElement>("databaseSlots");
            _databaseFilters = root.Q("databaseFilters");
            _databaseSearch = root.Q<TextField>("databaseSearch");
            _databaseRarity = root.Q<DropdownField>("databaseRarity");
            _databaseSort = root.Q<DropdownField>("databaseSort");
            _databaseDetail = root.Q("databaseDetail");
            _databaseResults = root.Q<Label>("databaseResults");
            _databasePageLabel = root.Q<Label>("databasePageLabel");
            _databasePrev = root.Q<Button>("databasePrev");
            _databaseNext = root.Q<Button>("databaseNext");
            _databaseMove = root.Q<Button>("databaseMove");
            if (_databaseRarity != null)
            {
                _databaseRarity.choices = new List<string> { "전체", "일반", "레어", "전설", "신화", "알 수 없음" };
                _databaseRarity.SetValueWithoutNotify("전체");
                BindValue<string>(_databaseRarity, _ =>
                {
                    _databaseGrade = _databaseRarity.index;
                    ResetDatabaseBrowse();
                });
            }
            if (_databaseSort != null)
            {
                _databaseSort.choices = new List<string> { "보관 위치", "등급 높은 순", "레벨 높은 순", "이름 순" };
                _databaseSort.SetValueWithoutNotify("보관 위치");
                BindValue<string>(_databaseSort, _ =>
                {
                    _databaseOrder = _databaseSort.index;
                    ResetDatabaseBrowse();
                });
            }
            if (_databasePrev != null) BindClick(_databasePrev, () => { _databasePage--; _drawnDatabaseRows = null; DrawDatabase(); });
            if (_databaseNext != null) BindClick(_databaseNext, () => { _databasePage++; _drawnDatabaseRows = null; DrawDatabase(); });
            if (_databaseMove != null) BindClick(_databaseMove, () =>
            {
                if (_databaseSelected.HasValue) MovePlugin(_databaseSelected.Value);
            });
            BindValue<string>(_databaseSearch, change =>
            {
                _databaseQuery = (change.newValue ?? string.Empty).Trim();
                ResetDatabaseBrowse();
            });
            _databaseNote = root.Q<Label>("databaseNote");
            _databaseCounts = root.Q<Label>("databaseCounts");
            _databaseClose = root.Q<Button>("databaseClose");

            if (_databaseClose != null)
                BindClick(_databaseClose, CloseDatabaseScreen);

            _extractScreen = root.Q<VisualElement>("extractScreen");
            _extractSubtitle = root.Q<Label>("extractSubtitle");
            _extractSlots = root.Q<VisualElement>("extractSlots");
            _extractNote = root.Q<Label>("extractNote");
            _extractCount = root.Q<Label>("extractCount");
            _extractConfirm = root.Q<Button>("extractConfirm");
            _extractCancel = root.Q<Button>("extractCancel");

            // Set here rather than left to the stylesheet: the reward screen deals three cards
            // side by side and this one lists however many the run produced, so a row clipped
            // their text at two. A class would have to out-rank .reward__slots, which it shares
            // its specificity with - the order of two equal rules is not a thing to rely on.
            if (_extractSlots != null)
            {
                _extractSlots.style.flexDirection = FlexDirection.Column;
                _extractSlots.style.minWidth = 420f;
            }

            if (_extractConfirm != null)
                BindClick(_extractConfirm, ConfirmExtraction);
            if (_extractCancel != null)
                BindClick(_extractCancel, KeepExploring);

            _rewardScreen = root.Q<VisualElement>("rewardScreen");
            _rewardSubtitle = root.Q<Label>("rewardSubtitle");
            _rewardSlots = root.Q<VisualElement>("rewardSlots");
            _rewardRefusal = root.Q<Label>("rewardRefusal");
            _rewardRerolls = root.Q<Label>("rewardRerolls");
            _rewardDismiss = root.Q<Button>("rewardDismiss");

            if (_rewardDismiss != null)
                BindClick(_rewardDismiss, DismissReward);

            _settingsVolumes = root.Q<VisualElement>("settingsVolumes");
            BuildVolumeRows();

            _settingsScreen = root.Q<VisualElement>("settingsScreen");
            var graphicsTab = root.Q<Button>("settingsGraphicsTab");
            var inputTab = root.Q<Button>("settingsInputTab");
            if (graphicsTab != null) BindClick(graphicsTab, () =>
            {
                Capture = KeyCapture.Idle;
                _graphicsTab = true;
                DrawSettings();
            });
            if (inputTab != null) BindClick(inputTab, () =>
            {
                _graphics.Close();
                _graphicsTab = false;
                DrawSettings();
            });
            _settingsMessage = root.Q<Label>("settingsMessage");
            _settingsConflicts = root.Q<Label>("settingsConflicts");
            _settingsRows = root.Q<ScrollView>("settingsRows");
            _settingsReset = root.Q<Button>("settingsReset");
            _settingsClose = root.Q<Button>("settingsClose");

            if (_settingsReset != null)
                BindClick(_settingsReset, ResetAllKeys);
            if (_settingsClose != null)
                BindClick(_settingsClose, CloseSettings);

            _growthPanel = root.Q<VisualElement>("growthScreen");
            var growthClose = root.Q<Button>("growthClose");
            if (growthClose != null) BindClick(growthClose, CloseGrowthScreen);
            _growthPoints = root.Q<Label>("growthPoints");
            _growthUnavailable = root.Q<Label>("growthUnavailable");
            _growthRedistribute = root.Q<Button>("growthRedistribute");
            _growthRows = root.Q<ScrollView>("growthRows");
            _growthRefusal = root.Q<Label>("growthRefusal");
            _growthBudget = root.Q<ProgressBar>("growthBudget");
            _growthSummary = root.Q<Label>("growthSummary");
            _growthQuantity = root.Q<DropdownField>("growthQuantity");
            _growthFilter = root.Q<DropdownField>("growthFilter");
            _growthResetCancel = root.Q<Button>("growthResetCancel");
            if (_growthQuantity != null)
            {
                _growthQuantity.choices = new List<string> { "1단계", "5단계", "10단계" };
                _growthQuantity.SetValueWithoutNotify("1단계");
                BindValue<string>(_growthQuantity, _ =>
                {
                    _growthBatch = _growthQuantity.index == 2 ? 10 : _growthQuantity.index == 1 ? 5 : 1;
                    _growthResetPending = false;
                    _drawnGrowthRows = null;
                    DrawGrowth(GatherGrowth());
                });
            }
            if (_growthFilter != null)
            {
                _growthFilter.choices = new List<string> { "전체", "투자 가능", "투자한 능력치" };
                _growthFilter.SetValueWithoutNotify("전체");
                BindValue<string>(_growthFilter, _ =>
                {
                    _growthCategory = _growthFilter.index;
                    _drawnGrowthRows = null;
                    DrawGrowth(GatherGrowth());
                });
            }
            if (_growthResetCancel != null) BindClick(_growthResetCancel, () =>
            {
                _growthResetPending = false;
                DrawGrowth(GatherGrowth());
            });

            if (_growthRedistribute != null)
                BindClick(_growthRedistribute, Redistribute);

            _deathScreen = root.Q<VisualElement>("deathScreen");
            _deathTitle = root.Q<Label>("deathTitle");
            _deathStatus = root.Q<Label>("deathStatus");
            _deathDetail = root.Q<Label>("deathDetail");
            _deathCounts = root.Q<VisualElement>("deathCounts");
            _deathClones = root.Q<Label>("deathClones");
            _deathRemaining = root.Q<Label>("deathRemaining");
            _deathUnsettled = root.Q<VisualElement>("deathUnsettled");
            _deathNext = root.Q<Label>("deathNext");
            _deathId = root.Q<Label>("deathId");
            _deathContinue = root.Q<Button>("deathContinue");
            _deathRetry = root.Q<Button>("deathRetry");
            _deathTitleButton = root.Q<Button>("deathReturnTitle");
            if (_deathContinue != null) BindClick(_deathContinue, ContinueAfterDeath);
            if (_deathRetry != null) BindClick(_deathRetry, () => deaths?.RetryCommit());
            if (_deathTitleButton != null) BindClick(_deathTitleButton, LoadTitle);

            _boardPanel = root.Q<VisualElement>("boardPanel");
            _boardRows = root.Q<VisualElement>("boardRows");

            _promptPanel = root.Q<VisualElement>("promptPanel");
            _promptSubject = root.Q<Label>("promptSubject");
            _promptDetail = root.Q<Label>("promptDetail");
            _promptBar = root.Q<ProgressBar>("promptBar");
            _supplyChoices = root.Q("supplyChoices");
            _supplyHeal = root.Q<Button>("supplyHeal");
            _supplyReroll = root.Q<Button>("supplyReroll");
            if (_supplyHeal != null) BindClick(_supplyHeal, () => ClaimSupply(false));
            if (_supplyReroll != null) BindClick(_supplyReroll, () => ClaimSupply(true));
            _supplySkillPanel = root.Q("supplySkillPanel");
            _supplySkillName = root.Q<Label>("supplySkillName");
            for (int i = 0; i < _supplySkillSlots.Length; i++)
            {
                int slot = i;
                _supplySkillSlots[i] = root.Q<Button>($"supplySkill{slot}");
                if (_supplySkillSlots[i] != null)
                    BindClick(_supplySkillSlots[i], () => ClaimSupplySkill(slot));
            }
            _onboardingPanel = root.Q<VisualElement>("onboardingPanel");
            _onboardingTitle = root.Q<Label>("onboardingTitle");
            _onboardingDetail = root.Q<Label>("onboardingDetail");

            _areaPanel = root.Q<VisualElement>("areaPanel");
            _areaName = root.Q<Label>("areaName");
            _areaObjectives = root.Q<Label>("areaObjectives");
            _purificationGauge = root.Q<VisualElement>("purificationGauge");
            _purificationBar = root.Q<ProgressBar>("purificationBar");
            _extractionGauge = root.Q<VisualElement>("extractionGauge");
            _extractionBar = root.Q<ProgressBar>("extractionBar");

            _areaMap = new AreaMinimap();
            _areaMap.style.display = DisplayStyle.None;
            root.Add(_areaMap);
            _boundHud = root;
            return true;
        }

        private static void Show(VisualElement element, bool visible)
        {
            if (element == null)
                return;

            Toggle(element, Hidden, !visible);
        }

        private static void Toggle(VisualElement element, string className, bool on)
        {
            if (element == null || element.ClassListContains(className)==on)
                return;

            if (on)
                element.AddToClassList(className);
            else
                element.RemoveFromClassList(className);
        }
    }
}
