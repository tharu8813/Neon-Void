using System.Collections.Generic;
using NeonVoid.Core;
using NeonVoid.Player;
using UnityEngine;

namespace NeonVoid.Missions
{
    /// <summary>
    /// One hardware area in the world: its objective devices, its boss, its 정화 콘솔 and its
    /// 철수 패드, joined to <see cref="MissionFlow"/>.
    /// <para>
    /// This is what turns the flow from call-driven into play-driven. The flow holds the [확정]
    /// rules and refuses what the documents forbid; this makes the room agree with them - the
    /// boss is inactive rather than merely uncounted, the console does nothing until the boss is
    /// down, the pad does nothing until something is purified.
    /// </para>
    /// <para>
    /// <b>The objective count comes from the devices that are actually here.</b> It is read off
    /// the array on entry rather than serialized beside it, because the number the flow requires
    /// and the number the player can find must be the same number. A serialized 3 in a room
    /// holding 2 devices is an area that can never be cleared, and nothing would say so until
    /// somebody played it.
    /// </para>
    /// <para>
    /// <b>One tick receiver, not four.</b> The parts are plain components the runtime drives, so
    /// the order in which the boss gate, the console and the pad see a tick is fixed here rather
    /// than depending on which object was enabled first - the same reason
    /// <see cref="ISimulationTickReceiver.TickOrder"/> is a number and not registration order.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HardwareAreaRuntime : MonoBehaviour, ISimulationTickReceiver
    {
        [Header("Which area")]
        [SerializeField] private HardwareId area = HardwareId.Cpu;

        [Tooltip("The mission this area belongs to. Found in the scene when left empty.")]
        [SerializeField] private MissionRunDirector mission;

        [Tooltip("Whose position the console and the pad measure. The player, found when empty.")]
        [SerializeField] private Transform player;

        [Header("Contents")]
        [Tooltip("The 소목표 devices. Their count is what the flow requires. [초안] docs/01: 2~3.")]
        [SerializeField] private AreaObjectiveDevice[] objectives = new AreaObjectiveDevice[0];

        [Tooltip("The area's boss, held inactive until the objectives are done.")]
        [SerializeField] private AreaBossGate bossGate;

        [Tooltip("One per room that holds enemies. Opened when the player walks in.")]
        [SerializeField] private AreaRoomGate[] roomGates = new AreaRoomGate[0];

        [Tooltip("Where 정화 is performed. Stood on once the boss is down.")]
        [SerializeField] private Transform purificationConsole;

        [Tooltip("Where 철수 is performed. Arms once something is purified.")]
        [SerializeField] private Transform extractionPad;

        [Tooltip(
            "Where 상호작용 comes from. Found automatically when left empty. Without it the pad " +
            "arms and nothing can confirm 철수, which is how this shipped: the HUD said " +
            "철수 준비 완료 and no key finished the 의뢰.")]
        [SerializeField] private PlayerInputRouter input;

        [Header("[초안] interaction")]
        [Tooltip("[초안] how close counts as standing at the console.")]
        [SerializeField, Min(0.1f)] private float consoleRadiusUnits = 2f;

        [Tooltip("[초안] ticks held at the console. 60 is one second.")]
        [SerializeField, Min(1)] private int consoleDwellTicks = DraftConsoleDwellTicks;

        public const int DraftConsoleDwellTicks = 60;

        [Tooltip("[초안] how close counts as standing on the extraction pad.")]
        [SerializeField, Min(0.1f)] private float padRadiusUnits = 2.5f;

        [Tooltip("[초안] ticks held on the pad before 철수 is offered. 90 is 1.5 seconds.")]
        [SerializeField, Min(1)] private int padDwellTicks = 90;

        [Header("Entry")]
        [Tooltip("Enter the area as soon as this object is enabled. A portal would do it instead.")]
        [SerializeField] private bool enterOnEnable = true;

        private SimulationRunner _runner;
        private DwellGate _console;
        private DwellGate _pad;
        private AreaObjectiveChain _chain;
        private int _chainWindowTicks;

        /// <summary>Before it wakes: how long this map's own chain may take.</summary>
        public void ConfigureChainWindow(int ticks) => _chainWindowTicks = ticks;
        private bool _entered;
        private bool _extractionRequested;
        private bool _infected;

        /// <summary>
        /// This area's 환경, for 터널감염. Pushed in by whatever built the area, because the
        /// board rolled it and the runtime is not the place that decides it.
        /// </summary>
        private AreaConditions _conditions;
        private bool _learningOffered;

        /// <summary>
        /// What this 철수 may keep, and what the player has ticked. Built when the pad arms, so
        /// the list is what the vaccine is carrying at the moment the choice is offered.
        /// </summary>
        private readonly ExtractionLearning _learning = new ExtractionLearning();
        private bool _extractionArmed;

        /// <summary>Which hardware this area is.</summary>
        public HardwareId Area => area;

        /// <summary>The flow this area drives, or null before it is resolved.</summary>
        public MissionFlow Flow => mission != null ? mission.Flow : null;

        /// <summary>Whether <see cref="MissionFlow.TryEnterArea"/> accepted this area.</summary>
        public bool HasEntered => _entered;

        public const float DraftSupplyHealFraction = 0.25f;
        public const float DraftSupplyReachUnits = 1.5f;
        private Transform _supply;
        private AreaRoomGate _supplyGate;
        private bool _selectableSupply;
        private bool _fieldSkillSupply;
        private uint _fieldSkillSeed;
        private bool _skillOfferResolved;
        private NeonVoid.Combat.Skills.SkillAsset _skillOffer;
        private NeonVoid.Combat.Skills.PlayerSkillCaster _fieldCaster;
        private Plugins.RewardDirector _supplyRewards;
        public bool SupplyConsumed { get; private set; }

        public void ConfigureSupply(Transform station, AreaRoomGate gate, bool selectable = false,
            bool fieldSkill = false, uint seed = 0)
        {
            _supply = station;
            _supplyGate = gate;
            _selectableSupply = selectable;
            _fieldSkillSupply = fieldSkill;
            _fieldSkillSeed = seed;
        }

        private NeonVoid.Combat.CombatActor EligibleSupplyActor()
        {
            if (!isActiveAndEnabled || !_entered || SupplyConsumed || _supply == null ||
                player == null || Flow == null || Flow.Phase != MissionFlowPhase.InArea ||
                Flow.CurrentArea != area ||
                (_supplyGate != null && _supplyGate.AliveCount > 0) ||
                !(DistanceToPlayer(_supply) <= DraftSupplyReachUnits))
                return null;
            var actor = player.GetComponent<NeonVoid.Combat.CombatActor>();
            return actor != null && actor.IsAlive ? actor : null;
        }

        public bool SupplyChoiceAvailable => _selectableSupply && EligibleSupplyActor() != null;

        public string SupplyEventName => area switch
        {
            HardwareId.Cpu => "냉각 복구 단말",
            HardwareId.Gpu => "렌더링 복구 캐시",
            HardwareId.Ram => "메모리 백업 단말",
            HardwareId.Ssd => "전송 복구 노드",
            HardwareId.Hdd => "섹터 복구 단말",
            _ => "복구 보급소"
        };

        public bool CanClaimSupplyHeal
        {
            get
            {
                var actor = EligibleSupplyActor();
                return _selectableSupply && actor != null && actor.Health.Current < actor.Health.Max;
            }
        }

        public bool CanClaimSupplyReroll
        {
            get
            {
                if (!SupplyChoiceAvailable) return false;
                if (_supplyRewards == null)
                    _supplyRewards = FindFirstObjectByType<Plugins.RewardDirector>();
                return _supplyRewards != null && _supplyRewards.CanGrantSupplyReroll(area);
            }
        }

        /// <summary>One deterministic unowned-in-this-run skill from the existing scene
        /// library, resolved when the cleared station first becomes available.</summary>
        public NeonVoid.Combat.Skills.SkillAsset SupplySkillOffer
        {
            get
            {
                if (!_fieldSkillSupply || !SupplyChoiceAvailable) return null;
                if (_fieldCaster == null)
                    _fieldCaster = player.GetComponent<NeonVoid.Combat.Skills.PlayerSkillCaster>();
                if (_fieldCaster == null) return null;
                if (!_skillOfferResolved)
                {
                    var library = FindFirstObjectByType<NeonVoid.Combat.Skills.SkillLibrary>();
                    if (library == null) return null;
                    var candidates = new List<NeonVoid.Combat.Skills.SkillAsset>();
                    foreach (var asset in library.All)
                        if (_fieldCaster.CanAcquireFieldSkill(mission, asset))
                            candidates.Add(asset);
                    candidates.Sort((a, b) => string.CompareOrdinal(a.DocumentKey, b.DocumentKey));
                    if (candidates.Count > 0)
                    {
                        var rng = new DeterministicRng(_fieldSkillSeed ^ 0x51A117E5u);
                        _skillOffer = candidates[rng.NextInt(0, candidates.Count)];
                    }
                    _skillOfferResolved = true;
                }

                return _fieldCaster.CanAcquireFieldSkill(mission, _skillOffer) ? _skillOffer : null;
            }
        }

        public bool TryClaimSupplySkill(int slot, string expectedKey)
        {
            if (HasOutstandingRewards()) return false;
            var offer = SupplySkillOffer;
            if (offer == null || offer.DocumentKey != expectedKey ||
                !_fieldCaster.TryAcquireFieldSkill(mission, offer, slot)) return false;
            ConsumeSupply();
            return true;
        }

        public bool TryClaimSupplyHeal()
        {
            if (!_selectableSupply) return false;
            return HealFromSupply();
        }

        public bool TryClaimSupplyReroll()
        {
            if (!CanClaimSupplyReroll || !_supplyRewards.TryGrantSupplyReroll(area))
                return false;
            ConsumeSupply();
            return true;
        }

        private bool HealFromSupply()
        {
            var actor = EligibleSupplyActor();
            if (actor == null || actor.Health.Current >= actor.Health.Max) return false;
            ConsumeSupply();
            actor.Heal(actor.Health.Max * DraftSupplyHealFraction);
            return true;
        }

        private void ConsumeSupply()
        {
            // Mark before healing: callbacks cannot consume the same station twice.
            SupplyConsumed = true;
            _supply.gameObject.SetActive(false);
        }

        private void TickSupply(MissionFlow flow)
        {
            // v5/v6 layouts retain their automatic heal; v7 requires an explicit choice.
            if (!_selectableSupply) HealFromSupply();
        }

        private Transform _challenge;
        private AreaRoomGate _challengeGate;
        private Plugins.RewardDirector _challengeRewards;
        public bool ChallengeConsumed { get; private set; }

        public void ConfigureChallenge(Transform station, AreaRoomGate gate)
        {
            _challenge = station;
            _challengeGate = gate;
        }

        private void TickChallenge(MissionFlow flow)
        {
            if (ChallengeConsumed || _challenge == null || _challengeGate == null ||
                player == null || flow.Phase != MissionFlowPhase.InArea ||
                flow.AreaPhase == AreaProgressPhase.Purified || _challengeGate.AliveCount != 0 ||
                DistanceToPlayer(_challenge) > DraftSupplyReachUnits)
                return;
            var actor = player.GetComponent<NeonVoid.Combat.CombatActor>();
            if (actor == null || !actor.IsAlive) return;
            if (_challengeRewards == null)
                _challengeRewards = FindFirstObjectByType<Plugins.RewardDirector>();
            if (_challengeRewards == null || !_challengeRewards.TryOpenChallenge(area))
                return;
            ChallengeConsumed = true;
            _challenge.gameObject.SetActive(false);
        }

        // --- arrivals and the room event -----------------------------------------------------------

        /// <summary>[초안] mana an arrival gives back. It pays no XP, so this is what it is worth.</summary>
        public const float DraftArrivalManaReward = 8f;

        /// <summary>[초안] share of maximum health a won event restores, with all mana and one reroll.</summary>
        public const float DraftEventHealFraction = 0.25f;

        private Vector3[] _eventPoints = new Vector3[0];
        private AreaRoomGate _eventGate;
        private NeonVoid.Combat.CombatActor _original;
        private NeonVoid.Combat.CombatActor _playerActor;

        /// <summary>This area's optional event, or null when its map had no room for one.</summary>
        public RoomEvent Event { get; private set; }
        public System.Collections.Generic.IReadOnlyList<Vector3> EventPoints => _eventPoints;

        /// <summary>The one arrival the RAM event is about, while it runs.</summary>
        public NeonVoid.Combat.CombatActor EventOriginal => Event != null && Event.IsRunning ? _original : null;

        /// <summary>Raised once when the event is won or lost.</summary>
        public event System.Action<RoomEvent> EventEnded;

        public void ConfigureEvent(Vector3[] points, AreaRoomGate gate)
        {
            if (points == null || points.Length == 0 || gate == null) return;
            _eventPoints = points;
            _eventGate = gate;
            Event = new RoomEvent(RoomEventSpec.For(area), points.Length);
        }

        private void TickArrivals(MissionFlow flow)
        {
            if (player == null) return;
            bool finished = flow.AreaPhase == AreaProgressPhase.Purified;
            for (int i = 0; i < roomGates.Length; ++i)
            {
                if (roomGates[i] == null) continue;
                // A purified area is done with the player: they walk out, they are not chased.
                if (finished) roomGates[i].CancelReserves();
                roomGates[i].TickReserves(player.position);
            }
            TickEvent(finished);
        }

        private void TickEvent(bool finished)
        {
            if (Event == null || Event.State == RoomEventState.Won || Event.State == RoomEventState.Lost) return;
            if (finished) { Event.Withdraw(); EndEvent(); return; }
            if (Event.State == RoomEventState.Offered)
            {
                if (!PlayerIsAlive() || !Event.TickOffer(DistanceToPlayer(_eventPoints[0]))) return;
                if (Event.Spec.Kind == RoomEventKind.FindOriginal && _eventGate.ReserveCount > 0)
                    _original = _eventGate.ReserveAt(0).Actor;
                _eventGate.ReleaseReserves(player.position);
                return;
            }
            float distance = PlayerIsAlive() ? DistanceToPlayer(_eventPoints[Event.ActivePoint]) : float.PositiveInfinity;
            if (Event.Tick(distance, _eventGate.ReservesLeft)) EndEvent();
        }

        private void EndEvent()
        {
            _eventGate.CancelReserves();
            if (Event.State == RoomEventState.Won && PlayerIsAlive())
            {
                _playerActor.Heal(_playerActor.Health.Max * DraftEventHealFraction);
                _playerActor.RestoreMana(_playerActor.Mana.Max);
                if (_challengeRewards == null)
                    _challengeRewards = FindFirstObjectByType<Plugins.RewardDirector>();
                if (_challengeRewards != null) _challengeRewards.TryGrantRoomEventReroll(area);
            }
            Debug.Log($"{area}: event {Event.Spec.Name} {Event.State} after {Event.ElapsedTicks} ticks.", this);
            EventEnded?.Invoke(Event);
        }

        private bool PlayerIsAlive()
        {
            if (_playerActor == null && player != null)
                _playerActor = player.GetComponent<NeonVoid.Combat.CombatActor>();
            return _playerActor != null && _playerActor.IsAlive;
        }

        private void OnReserveKilled(AreaRoomGate gate, NeonVoid.Combat.CombatActor actor)
        {
            if (PlayerIsAlive()) _playerActor.RestoreMana(DraftArrivalManaReward);
            if (gate == _eventGate && Event != null && Event.NotifyKill(actor == _original)) EndEvent();
        }

        private float DistanceToPlayer(Vector3 point) =>
            player == null ? float.PositiveInfinity
                : new Vector2(player.position.x - point.x, player.position.z - point.z).magnitude;

        /// <summary>소목표 still outstanding in this room.</summary>
        public int ObjectivesOutstanding
        {
            get
            {
                int outstanding = 0;
                for (int i = 0; i < objectives.Length; ++i)
                {
                    if (objectives[i] != null && !objectives[i].IsCompleted)
                        ++outstanding;
                }

                return outstanding;
            }
        }

        /// <summary>
        /// Whether the player has stood on the pad long enough to be offered 철수.
        /// <para>
        /// Armed, not extracted. 정화 fires on its dwell because it is pure gain, while 철수 ends
        /// the mission and gives up the areas not yet cleared - so it waits for
        /// <see cref="TryConfirmExtraction"/>, which the UI will call. [초안], and the reason it
        /// is not symmetrical is written here rather than left to be rediscovered.
        /// </para>
        /// </summary>
        public bool IsExtractionArmed => _extractionArmed;

        /// <summary>Whether a 철수 has been asked for and is waiting for the next tick.</summary>
        public bool IsExtractionRequested => _extractionRequested;

        /// <summary>
        /// The 학습 choice this 철수 offers. Empty of candidates until the pad arms: [확정]
        /// R-015's 0~2개 is a choice made on a successful 철수, not before one is possible.
        /// </summary>
        public ExtractionLearning Learning => _learning;

        /// <summary>This area's 환경, as the board rolled it.</summary>
        public AreaConditions Conditions => _conditions;

        /// <summary>Whether 터널감염 is in force here right now.</summary>
        public bool IsInfected => _infected;

        /// <summary>
        /// Hands the area the 환경 it was built under. Called before the player enters, so the
        /// infection lands on entry rather than a tick later.
        /// </summary>
        public void UseConditions(in AreaConditions conditions) => _conditions = conditions;

        /// <summary>
        /// The chain this area's <see cref="AreaObjectiveKind.Sequence"/> nodes make, or null
        /// when the hardware has none. For a HUD gauge and for a test.
        /// </summary>
        public AreaObjectiveChain ObjectiveChain => _chain;

        /// <summary>This area's boss gate, or null. Read by the HUD, which draws its bar.</summary>
        public AreaBossGate BossGate => bossGate;

        /// <summary>How close counts as standing at the 정화 콘솔 and the 철수 패드.</summary>
        public float PurificationRadiusUnits => consoleRadiusUnits;
        public float ExtractionRadiusUnits => padRadiusUnits;

        /// <summary>The 정화 dwell, for a progress ring.</summary>
        public DwellGate PurificationDwell => _console;

        /// <summary>The 철수 dwell, for a progress ring.</summary>
        public DwellGate ExtractionDwell => _pad;

        /// <summary>
        /// Fills in what a scene would have serialized. The injection seam for a test and for
        /// anything that builds an area at runtime; call it while the object is still
        /// deactivated, so <see cref="Awake"/> sees the references rather than searching for them.
        /// </summary>
        public void Configure(
            HardwareId areaId,
            MissionRunDirector missionDirector,
            Transform playerTransform,
            AreaObjectiveDevice[] objectiveDevices,
            AreaBossGate boss,
            Transform console,
            Transform pad,
            AreaRoomGate[] rooms = null)
        {
            area = areaId;
            mission = missionDirector;
            player = playerTransform;
            objectives = objectiveDevices ?? new AreaObjectiveDevice[0];
            bossGate = boss;
            purificationConsole = console;
            extractionPad = pad;
            roomGates = rooms ?? new AreaRoomGate[0];
        }

        /// <summary>[초안] overrides the dwell shapes, for a test that does not want to wait.</summary>
        public void ConfigureDwell(float consoleRadius, int consoleTicks, float padRadius, int padTicks)
        {
            consoleRadiusUnits = consoleRadius;
            consoleDwellTicks = consoleTicks;
            padRadiusUnits = padRadius;
            padDwellTicks = padTicks;
            _console = new DwellGate(consoleRadiusUnits, consoleDwellTicks);
            _pad = new DwellGate(padRadiusUnits, padDwellTicks);
        }

        private void Awake()
        {
            _console = new DwellGate(consoleRadiusUnits, consoleDwellTicks);
            _pad = new DwellGate(padRadiusUnits, padDwellTicks);
            _chain = BuildChain();

            if (mission == null)
                mission = FindFirstObjectByType<MissionRunDirector>();
            if (input == null)
                input = FindFirstObjectByType<PlayerInputRouter>();
            if (player == null)
            {
                var driver = FindFirstObjectByType<PlayerSimulationDriver>();
                player = driver != null ? driver.transform : null;
            }
        }

        private void OnEnable()
        {
            _runner = _runner != null ? _runner : FindFirstObjectByType<SimulationRunner>();
            if (_runner == null)
            {
                Debug.LogError(
                    $"{name}: no SimulationRunner, so the console and the pad would never tick.", this);
                return;
            }

            _runner.Register(this);

            for (int i = 0; i < objectives.Length; ++i)
            {
                if (objectives[i] != null)
                    objectives[i].Completed += OnObjectiveCompleted;
            }

            if (bossGate != null)
                bossGate.Defeated += OnBossDefeated;

            for (int i = 0; i < roomGates.Length; ++i)
            {
                if (roomGates[i] != null)
                {
                    roomGates[i].EnemyKilled += OnEnemyKilled;
                    roomGates[i].ReserveKilled += OnReserveKilled;
                }
            }

            if (enterOnEnable)
                TryEnter();
        }

        private void OnDisable()
        {
            if (_runner != null)
                _runner.Unregister(this);

            for (int i = 0; i < objectives.Length; ++i)
            {
                if (objectives[i] != null)
                    objectives[i].Completed -= OnObjectiveCompleted;
            }

            if (bossGate != null)
                bossGate.Defeated -= OnBossDefeated;

            for (int i = 0; i < roomGates.Length; ++i)
            {
                if (roomGates[i] != null)
                {
                    roomGates[i].EnemyKilled -= OnEnemyKilled;
                    roomGates[i].ReserveKilled -= OnReserveKilled;
                }
            }
        }

        /// <summary>
        /// Enters the area, with the number of objective devices the room holds.
        /// <para>
        /// Public so a motherboard portal can call it instead of entry happening on enable.
        /// </para>
        /// </summary>
        public bool TryEnter()
        {
            if (_entered)
                return true;

            MissionFlow flow = Flow;
            if (flow == null)
            {
                Debug.LogError($"{name}: no MissionRunDirector in the scene, so there is no mission to enter.", this);
                return false;
            }

            int required = CountPlaceableObjectives();
            if (required < 1)
            {
                Debug.LogError(
                    $"{name}: {area} holds no objective device, so its boss and its extraction would be " +
                    "open on entry (docs/01 section 6.6). Not entering.", this);
                return false;
            }

            if (bossGate == null)
            {
                Debug.LogError(
                    $"{name}: {area} has no boss gate. 정화 requires 목표/보스 완료 (docs/04 section 5), " +
                    "so the area could never be purified. Not entering.", this);
                return false;
            }

            if (!flow.TryEnterArea(area, required))
            {
                Debug.LogError($"{name}: {area} refused entry: {flow.LastRefusal}", this);
                return false;
            }

            _entered = true;
            ApplyTheEnvironmentToThePlayer();
            bossGate.Close();
            _console.Reset();
            _pad.Reset();
            _extractionArmed = false;

            Debug.Log($"Entered {area} with {required} objective(s). Boss held until they are done.", this);
            return true;
        }

        /// <summary>
        /// 철수. Called once <see cref="IsExtractionArmed"/>, by whatever offers the choice.
        /// </summary>
        /// <param name="learnedInstanceIds">
        /// 0~2 일반·레어 instances to learn. [확정] R-015. Nothing chooses them yet, so the
        /// caller passes none.
        /// </param>
        public bool TryConfirmExtraction(IReadOnlyList<string> learnedInstanceIds)
        {
            MissionFlow flow = Flow;
            if (flow == null)
                return false;

            if (HasOutstandingRewards()) return false;

            if (!_extractionArmed)
            {
                Debug.LogWarning(
                    $"{name}: 철수 was confirmed without the pad being armed; the player has not stood on it.",
                    this);
                return false;
            }

            // Lifted before the commit, not after: 철수 ends the mission, and a card left
            // switched off by an area nobody is in any more would follow the player to the hub.
            LiftTheEnvironmentFromThePlayer();

            if (flow.TryExtract(learnedInstanceIds))
            {
                Debug.Log($"철수 complete from {area}. {flow.LastCommitDetail}", this);
                return true;
            }

            // The pad stays armed: the refusal is almost always a save that would not take the
            // write, and docs/04 section 7 asks for the state to be kept so the player can try
            // again rather than replay the area.
            Debug.LogError($"{name}: 철수 refused: {flow.LastRefusal}", this);
            return false;
        }

        int ISimulationTickReceiver.TickOrder => SimulationRunner.Order.Effects + 2;

        void ISimulationTickReceiver.OnSimulationTick(long tickIndex)
        {
            MissionFlow flow = Flow;
            if (flow == null || !_entered)
                return;

            WakeNearbyRooms();
            TickArrivals(flow);
            TickSupply(flow);
            TickChallenge(flow);
            TickObjectives(flow);
            SyncBossGate(flow);
            TickPurificationConsole(flow);
            TickExtractionPad(flow);
            TakeTheExtractionIfItIsAskedFor();
        }

        /// <summary>
        /// 터널감염: switches off up to 1~2 미학습 소지 플러그인 while this area lasts.
        /// <para>
        /// [확정] docs/00 section 7 names the effect and docs/01 section 4 names the exception -
        /// 학습된 플러그인 제외. The loadout enforces the exception itself, so a mistake here
        /// cannot take a card off the 출전 목록.
        /// </para>
        /// <para>
        /// The count comes from this area's own seed, so walking into the same area twice
        /// infects the same cards. An environment that rerolled would be a slot machine rather
        /// than a condition of the place.
        /// </para>
        /// </summary>
        private void ApplyTheEnvironmentToThePlayer()
        {
            if (_infected || _conditions.Environment != EnvironmentKind.TunnelInfection)
                return;

            Plugins.PluginProcDirector director = CarriedPluginsDirector();
            if (director == null)
                return;

            _infected = true;
            uint missionSeed = mission != null
                ? mission.Flow.Run.SeedFor(RandomStream.Mission)
                : 0u;
            uint seed = AreaSeeds.For(missionSeed, area);

            director.InfectUnlearned(Plugins.TunnelInfection.CountFor(seed), seed);
        }

        /// <summary>
        /// Lifts the infection. Called when this area is done with the player - a 철수, or the
        /// area being left. A card switched off by an area the player has walked out of would be
        /// an environment that followed them.
        /// </summary>
        public void LiftTheEnvironmentFromThePlayer()
        {
            if (!_infected)
                return;

            _infected = false;
            Plugins.PluginProcDirector director = CarriedPluginsDirector();
            if (director != null)
                director.CureInfection();
        }

        private Plugins.PluginProcDirector CarriedPluginsDirector()
        {
            if (procs == null)
                procs = FindFirstObjectByType<Plugins.PluginProcDirector>();

            return procs;
        }

        /// <summary>
        /// 철수 on 상호작용, once the pad is armed.
        /// <para>
        /// <b>Why this is not the pad's dwell.</b> 정화 fires on its own dwell because it is pure
        /// gain. 철수 ends the mission and gives up every area not yet cleared, so standing on
        /// the pad arms it and a deliberate press finishes it - the asymmetry
        /// <see cref="IsExtractionArmed"/> already describes. Until this method existed the
        /// second half had no caller at all: the HUD said 철수 준비 완료 and nothing could act
        /// on it, so a 의뢰 could not be finished in play.
        /// </para>
        /// <para>
        /// <b>Nothing is learned here.</b> [확정] R-015 allows 0~2 일반·레어 to be learned on a
        /// successful 철수, and which ones is the player's choice on a screen that does not
        /// exist yet - so this passes none rather than choosing for them. Zero is allowed by the
        /// same rule, and an extraction that banks XP and 포인트 without learning is a complete,
        /// correct extraction.
        /// </para>
        /// </summary>
        private void TakeTheExtractionIfItIsAskedFor()
        {
            if (!_extractionArmed)
            {
                // A press held from before the pad armed must not extract the moment it does.
                _extractionRequested = false;
                _learningOffered = false;
                return;
            }

            // A late kill can level the mission while the pad is armed. Do not snapshot
            // learning candidates until all card offers have been resolved.
            if (HasOutstandingRewards())
            {
                _extractionRequested = false;
                _learningOffered = false;
                return;
            }

            OfferTheLearningOnce();

            if (!TakeInteract())
                return;

            // Minted here rather than when a card was ticked: a card ticked, unticked and
            // ticked again is one instance, not three ids nobody owns.
            TryConfirmExtraction(_learning.MintChosenInstanceIds());
        }

        /// <summary>
        /// Builds the 학습 candidates the moment the pad arms, from what the vaccine is carrying.
        /// <para>
        /// Once per arming, not per tick: rebuilding every tick would clear the player's ticks
        /// sixty times a second, and the list cannot change while they stand on the pad - the
        /// 의뢰 is over as far as picking up cards goes.
        /// </para>
        /// </summary>
        private bool HasOutstandingRewards()
        {
            if (_challengeRewards == null)
                _challengeRewards = FindFirstObjectByType<Plugins.RewardDirector>();
            return _challengeRewards != null && _challengeRewards.Session != null &&
                _challengeRewards.Session.IsOpen;
        }

        private void OfferTheLearningOnce()
        {
            if (_learningOffered)
                return;

            _learningOffered = true;
            _learning.Offer(CarriedPlugins(), KeysAlreadyLearned());
        }

        private Plugins.PluginLoadout CarriedPlugins()
        {
            if (procs == null)
                procs = FindFirstObjectByType<Plugins.PluginProcDirector>();

            return procs != null ? procs.Loadout : null;
        }

        /// <summary>
        /// The document keys this vaccine has already learned, so a card it owns is not offered
        /// again.
        /// <para>
        /// <b>This is where [미확정] D-002 is kept from being answered by accident.</b> Whether a
        /// vaccine may hold two instances of one definition, and what may be done with a 학습
        /// 플러그인 carried into the 의뢰, is undecided - docs/04 section 3 calls it 특히 중요 and
        /// requires approval before any permanent change. Offering a card the archive already
        /// holds would answer the first half silently, in the direction that writes more to the
        /// player's file. So it is left out, and <see cref="ExtractionLearning.CarriedInFromBefore"/>
        /// counts what was left out rather than hiding it.
        /// </para>
        /// </summary>
        private List<string> KeysAlreadyLearned()
        {
            var keys = new List<string>();
            var save = FindFirstObjectByType<Progression.Save.VaccineSaveDirector>();
            if (save == null || save.Store == null)
                return keys;

            Progression.Save.VaccineSaveState vaccine = save.Store.Snapshot.vaccine;
            Collect(vaccine.archivePluginInstanceIds, keys);
            Collect(vaccine.carriedPluginInstanceIds, keys);
            return keys;
        }

        private static void Collect(List<string> instanceIds, List<string> into)
        {
            if (instanceIds == null)
                return;

            for (int i = 0; i < instanceIds.Count; ++i)
            {
                string key = Plugins.PluginInstanceId.DocumentKeyOf(instanceIds[i]);
                if (key.Length > 0 && !into.Contains(key))
                    into.Add(key);
            }
        }

        /// <summary>
        /// Takes this tick's 상호작용 from either source, the way <see cref="HubRuntime"/> does:
        /// the router's command is read rather than consumed, because the input slot ticks long
        /// before this one and the press has already been latched into it.
        /// </summary>
        private bool TakeInteract()
        {
            bool requested = _extractionRequested;
            _extractionRequested = false;

            if (input == null)
                return requested;

            return requested || (!input.CombatInputSuspended && input.LastConsumedCommand.InteractPressed);
        }

        /// <summary>
        /// Asks for 철수 without a key, for a test and for a button. Honoured on the next tick
        /// and only while the pad is armed, so it cannot skip standing on it.
        /// </summary>
        public void RequestExtraction() => _extractionRequested = true;

        [Tooltip(
            "Where the carried plugins come from, for the 학습 choice. Found automatically " +
            "when left empty.")]
        [SerializeField] private Plugins.PluginProcDirector procs;

        /// <summary>
        /// Wakes the room the player has walked into, and no other.
        /// <para>
        /// Checked every tick rather than on a trigger volume: a trigger fires between ticks and
        /// a fight that began on a different tick than the one the simulation thinks it did is
        /// not reproducible from the seed. This reads the position the player's own tick put them
        /// at, which is deterministic.
        /// </para>
        /// </summary>
        private void WakeNearbyRooms()
        {
            if (player == null)
                return;

            Vector3 position = player.position;
            for (int i = 0; i < roomGates.Length; ++i)
            {
                AreaRoomGate gate = roomGates[i];
                if (gate == null || gate.IsOpen)
                    continue;

                if (gate.Contains(position) || gate.CanWakeFrom(position, 14f))
                    gate.Open();
            }
        }

        private void OnEnemyKilled(AreaRoomGate gate, bool elite)
        {
            MissionFlow flow = Flow;
            if (flow == null)
                return;

            if (!flow.NotifyEnemyKilled(elite))
                Debug.LogWarning($"{name}: a kill in {gate.name} paid nothing: {flow.LastRefusal}", this);
        }

        /// <summary>
        /// [확정] docs/01 section 6.6, made true of the room rather than only of the flow.
        /// </summary>
        private void SyncBossGate(MissionFlow flow)
        {
            if (bossGate == null || bossGate.IsDefeated)
                return;

            if (flow.AreaPhase == AreaProgressPhase.Boss)
                bossGate.Open();
            else if (flow.AreaPhase == AreaProgressPhase.Objectives)
                bossGate.Close();
        }

        /// <summary>
        /// The chain this area's Sequence nodes make, or null when it has none. Built from the
        /// devices that are actually here, for the same reason the objective count is
        /// (see the class comment): a chain whose length came from the hardware table would
        /// disagree with the room whenever an area was built with fewer objectives.
        /// </summary>
        private AreaObjectiveChain BuildChain()
        {
            int nodes = 0;
            for (int i = 0; i < objectives.Length; ++i)
            {
                if (objectives[i] != null && objectives[i].Kind == AreaObjectiveKind.Sequence)
                    ++nodes;
            }

            if (nodes == 0)
                return null;

            return new AreaObjectiveChain(nodes,
                _chainWindowTicks > 0 ? _chainWindowTicks : AreaObjectives.ChainWindowTicksFor(area));
        }

        /// <summary>
        /// Drives the objectives that are stood on rather than shot. Destroy objectives need
        /// nothing here - they report from their actor's death.
        /// <para>
        /// Only during <see cref="AreaProgressPhase.Objectives"/>: afterwards the boss is the
        /// task, and a player who walks back over a station while fighting it should not be
        /// filling a dwell that no longer means anything.
        /// </para>
        /// </summary>
        private void TickObjectives(MissionFlow flow)
        {
            if (flow.AreaPhase != AreaProgressPhase.Objectives)
            {
                ResetObjectiveDwells();
                return;
            }

            if (_chain != null && _chain.Tick())
            {
                // The window ran out. Every node goes dark, because the chain no longer counts
                // any of them - and none of them has told the flow anything, so nothing has to
                // be taken back.
                ResetObjectiveDwells();
                Debug.Log($"{area}: the objective chain timed out and reset.", this);
            }

            for (int i = 0; i < objectives.Length; ++i)
            {
                AreaObjectiveDevice objective = objectives[i];
                if (objective == null || objective.IsCompleted || objective.Kind == AreaObjectiveKind.Destroy)
                    continue;

                if (!objective.TickDwell(DistanceToPlayer(objective.Station)))
                    continue;

                if (objective.Kind == AreaObjectiveKind.Hold)
                {
                    objective.Complete();
                    continue;
                }

                OfferToChain(objective);
            }
        }

        private void OfferToChain(AreaObjectiveDevice node)
        {
            if (_chain == null)
            {
                Debug.LogError(
                    $"{name}: {node.ObjectiveName} is a chain node and this area has no chain.", this);
                return;
            }

            switch (_chain.Offer(node.ChainIndex))
            {
                case AreaChainOffer.Accepted:
                    node.Light();
                    Debug.Log($"{area}: {node.ObjectiveName} lit. {_chain}.", this);
                    break;

                case AreaChainOffer.Completed:
                    node.Light();
                    CompleteTheChain();
                    break;

                case AreaChainOffer.OutOfOrder:
                    ResetObjectiveDwells();
                    Debug.Log(
                        $"{area}: {node.ObjectiveName} was out of order, so the chain reset.", this);
                    break;

                case AreaChainOffer.AlreadyLit:
                case AreaChainOffer.AlreadyComplete:
                    break;
            }
        }

        /// <summary>
        /// Reports every node of the chain complete, on the tick its last node landed.
        /// <para>
        /// All of them at once, because the chain is what the player did and the nodes are how
        /// it was counted. A node that reported on its own would have to un-report when the
        /// chain broke, and docs/01 section 6.6 does not allow that.
        /// </para>
        /// </summary>
        private void CompleteTheChain()
        {
            for (int i = 0; i < objectives.Length; ++i)
            {
                AreaObjectiveDevice objective = objectives[i];
                if (objective != null
                    && objective.Kind == AreaObjectiveKind.Sequence
                    && !objective.IsCompleted)
                {
                    objective.Complete();
                }
            }
        }

        private void ResetObjectiveDwells()
        {
            for (int i = 0; i < objectives.Length; ++i)
                objectives[i]?.ResetDwell();

            // A finished chain is left finished. It is read by the HUD and by the flow's own
            // record of what the player did, and emptying it after the fact would make a
            // completed area look like one nobody had walked.
            if (_chain != null && !_chain.IsComplete)
                _chain.Reset();
        }

        private void TickPurificationConsole(MissionFlow flow)
        {
            if (purificationConsole == null || flow.AreaPhase != AreaProgressPhase.Purification)
            {
                _console.Reset();
                return;
            }

            // Do not replace an outstanding optional reward with the mandatory one.
            if (_challengeRewards != null && _challengeRewards.Session != null &&
                _challengeRewards.Session.IsOpen && _challengeRewards.Session.IsChallenge)
            {
                _console.Reset();
                return;
            }

            if (!_console.Tick(DistanceToPlayer(purificationConsole)))
                return;

            if (flow.TryPurify())
            {
                Debug.Log($"정화 complete in {area}. {flow.LastCommitDetail}", this);
                return;
            }

            // The save would not take it. Emptying the dwell means the player stands there again
            // rather than the game asking the disk sixty times a second.
            _console.Reset();
            Debug.LogError($"{name}: 정화 refused: {flow.LastRefusal}", this);
        }

        private void TickExtractionPad(MissionFlow flow)
        {
            if (!flow.CanExtract)
            {
                // An area that stopped being extractable - a death, or an extraction that went
                // through - must not leave the pad armed behind it.
                _pad.Reset();
                _extractionArmed = false;
                return;
            }

            if (extractionPad == null)
                return;

            bool completed = _pad.Tick(DistanceToPlayer(extractionPad));
            if (!_pad.IsSatisfied)
            {
                _extractionArmed = false;
                return;
            }

            if (completed && !_extractionArmed)
            {
                _extractionArmed = true;
                Debug.Log(
                    $"철수 available from {area}: {flow.PurifiedAreas.Count} area(s) purified. " +
                    "Waiting for the player to confirm.", this);
            }
        }

        /// <summary>
        /// Distance on the XZ plane. [확정] docs/01 section 1: 주요 이동은 평면 - a console two
        /// units away and three units below is not a console the player is standing at, but
        /// measuring height would make a pad unusable on a ramp.
        /// </summary>
        private float DistanceToPlayer(Transform target)
        {
            if (player == null || target == null)
                return float.NaN;

            Vector3 a = player.position;
            Vector3 b = target.position;
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt((dx * dx) + (dz * dz));
        }

        private int CountPlaceableObjectives()
        {
            int found = 0;
            for (int i = 0; i < objectives.Length; ++i)
            {
                if (objectives[i] != null)
                    ++found;
            }

            return found;
        }

        private void OnObjectiveCompleted(AreaObjectiveDevice device)
        {
            MissionFlow flow = Flow;
            if (flow == null)
                return;

            if (!flow.TryCompleteObjective())
            {
                Debug.LogError(
                    $"{name}: {device.ObjectiveName} was destroyed but the flow refused it: {flow.LastRefusal}",
                    this);
                return;
            }

            Debug.Log(
                $"{area}: {flow.ObjectivesCompletedInArea}/{flow.ObjectivesRequiredInArea} objectives. " +
                $"{ObjectivesOutstanding} device(s) left standing.", this);
        }

        private void OnBossDefeated(AreaBossGate gate)
        {
            MissionFlow flow = Flow;
            if (flow == null)
                return;

            if (!flow.TryDefeatBoss())
                Debug.LogError($"{name}: {gate.BossName} is down but the flow refused it: {flow.LastRefusal}", this);
        }

        /// <summary>One line for the debug overlay.</summary>
        public string StatusLine()
        {
            MissionFlow flow = Flow;
            if (flow == null)
                return $"{area}: no mission";

            string gate = bossGate != null ? bossGate.ToString() : "no boss";
            string chain = _chain != null ? $" · {_chain}" : string.Empty;
            return $"{area} {flow.AreaPhase} · 목표 {flow.ObjectivesCompletedInArea}/{flow.ObjectivesRequiredInArea}" +
                   $"{chain} · {gate} · 정화 {_console.Progress:P0} · " +
                   $"철수 {(_extractionArmed ? "armed" : $"{_pad.Progress:P0}")}";
        }
    }
}
