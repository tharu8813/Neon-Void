using NeonVoid.Missions;
using NeonVoid.Core;
using UnityEngine;

namespace NeonVoid.Plugins
{
    /// <summary>
    /// Opens a 보상 화면 when an area is purified, and hands the picked card to the loadout.
    /// <para>
    /// [확정] docs/01: a reward follows a 정화. The flow raises
    /// <see cref="MissionFlow.AreaPurified"/> after the purification is committed, so a screen
    /// is never shown for one that was not written.
    /// </para>
    /// <para>
    /// <b>Nothing here touches permanent state.</b> [확정] docs/04 section 1 puts 임시 플러그인
    /// in 의뢰 상태 and section 3 item 5 loses them on death, so a card taken mid-mission lives
    /// in <see cref="PluginLoadout"/> and becomes permanent only when 철수 commits it.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-150)]
    public sealed class RewardDirector : MonoBehaviour
    {
        [Tooltip("The mission whose 정화 opens a screen. Found when left empty.")]
        [SerializeField] private MissionRunDirector missionDirector;

        [Tooltip("The motherboard, for the area's 난이도. Found when left empty.")]
        [SerializeField] private MotherboardDirector motherboard;

        [Tooltip("Whose loadout the picked card goes to. Found when left empty.")]
        [SerializeField] private PluginProcDirector procs;

        [Tooltip(
            "[초안] Scene baseline luck, before committed permanent investment.")]
        [SerializeField] private int draftLuck;

        public float EffectiveLuck => Mathf.Max(0, draftLuck) +
            (procs != null && procs.Owner != null ? procs.Owner.BaseStats.LuckPercentPoints : 0f);

        private MissionFlow _flow;
        private MissionRunDirector _subscribedMission;
        private int _missionsSeen = -1;
        private readonly System.Collections.Generic.HashSet<HardwareId> _challengeClaimed = new System.Collections.Generic.HashSet<HardwareId>();

        /// <summary>The screens this mission has shown and what they offered.</summary>
        public RewardSession Session { get; private set; }

        /// <summary>Fills in what a scene would have serialized.</summary>
        public void Configure(
            MissionRunDirector mission, MotherboardDirector board, PluginProcDirector procDirector)
        {
            missionDirector = mission;
            motherboard = board;
            procs = procDirector;
        }

        private void Awake()
        {
            if (missionDirector == null)
                missionDirector = FindFirstObjectByType<MissionRunDirector>();

            if (motherboard == null)
                motherboard = FindFirstObjectByType<MotherboardDirector>();

            if (procs == null)
                procs = FindFirstObjectByType<PluginProcDirector>();

            // A function, not the loadout: PluginProcDirector builds its router in its own
            // Awake and this component runs first, so reading it here captured null and every
            // pick then granted nothing while the screen closed as if it had worked.
            Session = RewardSession.Approved(() => procs != null ? procs.Loadout : null, GrantReward);
        }

        private PluginGrantVerdict GrantReward(in PluginDefinition definition,
            DeterministicRng rng, out string reason)
        {
            if (procs == null || !procs.isActiveAndEnabled || procs.Loadout == null)
            {
                reason = "플러그인 전투 시스템이 연결되지 않았습니다";
                return PluginGrantVerdict.RejectedInvalid;
            }

            return procs.Grant(definition, rng, out reason);
        }

        private void OnEnable()
        {
            _flow = missionDirector != null ? missionDirector.Flow : null;
            if (_flow == null)
            {
                Debug.LogWarning($"{name}: no mission flow, so no 보상 화면 will ever open.", this);
                return;
            }

            _flow.AreaPurified += OnAreaPurified;
            _flow.Run.MissionLevelAdvanced += OnMissionLevelAdvanced;
            _flow.MissionEnded += OnMissionEnded;
            _subscribedMission = missionDirector;
            _subscribedMission.MissionBegun += SynchronizeMission;
            SynchronizeMission();
        }

        private void OnDisable()
        {
            if (_flow != null)
            {
                _flow.AreaPurified -= OnAreaPurified;
                _flow.Run.MissionLevelAdvanced -= OnMissionLevelAdvanced;
                _flow.MissionEnded -= OnMissionEnded;
            }
            if (_subscribedMission != null)
                _subscribedMission.MissionBegun -= SynchronizeMission;
            _subscribedMission = null;
            _flow = null;
            Session?.ClearOutstanding();
        }

        private void SynchronizeMission()
        {
            if (missionDirector == null || Session == null)
                return;

            // Refill synchronously at the accepted run boundary, not on the next frame.
            if (_missionsSeen == missionDirector.MissionsBegun)
                return;

            _missionsSeen = missionDirector.MissionsBegun;
            _challengeClaimed.Clear();
            Session.BeginMission();
        }

        public bool CanGrantSupplyReroll(HardwareId hardware) =>
            isActiveAndEnabled && Session != null && _flow != null &&
            _flow.Phase == MissionFlowPhase.InArea && _flow.CurrentArea == hardware &&
            Session.CanGrantEventReroll(hardware);

        public bool TryGrantRoomEventReroll(HardwareId hardware) =>
            isActiveAndEnabled && Session != null && _flow != null &&
            _flow.Phase == MissionFlowPhase.InArea && _flow.CurrentArea == hardware &&
            Session.TryGrantRoomEventReroll(hardware);

        public bool TryGrantSupplyReroll(HardwareId hardware) =>
            CanGrantSupplyReroll(hardware) && Session.TryGrantEventReroll(hardware);

        /// <summary>One optional screen per hardware per run, before purification.</summary>
        public bool TryOpenChallenge(HardwareId hardware)
        {
            if (!isActiveAndEnabled || Session == null || Session.IsOpen || _flow == null ||
                _flow.Phase != MissionFlowPhase.InArea || _flow.CurrentArea != hardware ||
                _flow.AreaPhase == AreaProgressPhase.Purified || missionDirector == null ||
                procs == null || !procs.isActiveAndEnabled || procs.Loadout == null ||
                !_challengeClaimed.Add(hardware))
                return false;

            var conditions = new RewardConditions(DifficultyOf(hardware), _flow.PurifiedCount, EffectiveLuck);
            Session.Open(missionDirector.Identity.RunId, conditions, missionDirector.Identity.Seed, isChallenge: true);
            return true;
        }

        private void OnMissionLevelAdvanced(int previous, int reached)
        {
            if (Session == null || missionDirector == null || _flow == null ||
                (_flow.Phase != MissionFlowPhase.InArea && _flow.Phase != MissionFlowPhase.Motherboard))
                return;
            HardwareId hardware = _flow.CurrentArea;
            var conditions = new RewardConditions(
                HardwareIds.IsArea(hardware) ? DifficultyOf(hardware) : RewardDifficulty.Normal,
                _flow.PurifiedCount, EffectiveLuck);
            for (int level = previous + 1; level <= reached; level++)
                Session.Enqueue(missionDirector.Identity.RunId, conditions, missionDirector.Identity.Seed, level);
        }

        private void OnAreaPurified(HardwareId hardware)
        {
            // An earlier subscriber may synchronously end the mission. Do not
            // reopen its discarded rewards during the remainder of the dispatch.
            if (Session == null || missionDirector == null || _flow == null ||
                !_flow.Run.IsRunning)
                return;

            // The purification that just happened is already counted, so this screen is dealt
            // at the progress the player actually has.
            int purified = _flow != null ? _flow.PurifiedCount : 0;

            var conditions = new RewardConditions(
                DifficultyOf(hardware), purified, EffectiveLuck);

            Session.Enqueue(missionDirector.Identity.RunId, conditions, missionDirector.Identity.Seed);
            Debug.Log($"보상 등록: {hardware} 정화 · {conditions}", this);
        }

        private void OnMissionEnded()
        {
            // A mission that ended takes its screen with it. A card picked from a screen that
            // outlived its mission would be a reward for a run that is over.
            Session?.ClearOutstanding();
        }

        private RewardDifficulty DifficultyOf(HardwareId hardware)
        {
            if (motherboard == null)
                return RewardDifficulty.Normal;

            switch (motherboard.Board.For(hardware).Difficulty)
            {
                case HardwareDifficulty.Easy: return RewardDifficulty.Easy;
                case HardwareDifficulty.Hard: return RewardDifficulty.Hard;
                default: return RewardDifficulty.Normal;
            }
        }

        /// <summary>One line for the debug overlay.</summary>
        public string StatusLine() => Session == null ? "보상: 없음" : $"보상: {Session}";
    }
}
