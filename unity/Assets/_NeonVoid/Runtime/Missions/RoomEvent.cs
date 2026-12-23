using System;

namespace NeonVoid.Missions
{
    public enum RoomEventKind { HoldZone, TimedPurge, FindOriginal, Relay, MovingSector }

    public enum RoomEventState { Offered, Running, Won, Lost }

    /// <summary>[초안] the numbers of one hardware's event.</summary>
    public readonly struct RoomEventSpec
    {
        public readonly RoomEventKind Kind;
        public readonly string Name;
        public readonly string Task;
        public readonly int LimitTicks;

        /// <summary>Ticks inside a zone, nodes touched, or 0 where the enemies are the goal.</summary>
        public readonly int Goal;
        public readonly float RadiusUnits;

        /// <summary>Ticks a sector stays before the next one opens. 0 when it does not move.</summary>
        public readonly int MoveTicks;

        public RoomEventSpec(RoomEventKind kind, string name, string task, int limitTicks, int goal,
            float radiusUnits, int moveTicks = 0)
        {
            Kind = kind;
            Name = name;
            Task = task;
            LimitTicks = limitTicks;
            Goal = goal;
            RadiusUnits = radiusUnits;
            MoveTicks = moveTicks;
        }

        /// <summary>
        /// A different task per hardware, each from its 핵심 동사 in docs/01 section 2, because
        /// the same timer in five colours is what CLAUDE.md forbids.
        /// </summary>
        public static RoomEventSpec For(HardwareId hardware) => hardware switch
        {
            // 수비: the ground is the task and the enemies are what makes it hard.
            HardwareId.Cpu => new RoomEventSpec(RoomEventKind.HoldZone, "과열 억제",
                "냉각 구역 안에서 버티기", 30 * 60, 10 * 60, 3f),
            // 조준: nothing to stand on, only targets and a clock.
            HardwareId.Gpu => new RoomEventSpec(RoomEventKind.TimedPurge, "프레임 정리",
                "제한 시간 안에 증원 전멸", 60 * 60, 0, 2f),
            // 진위 구분: hold fire long enough to pick the right one.
            HardwareId.Ram => new RoomEventSpec(RoomEventKind.FindOriginal, "원본 식별",
                "표식이 있는 원본부터 처치", 25 * 60, 0, 2f),
            // 빠른 이동: the same three nodes twice round.
            HardwareId.Ssd => new RoomEventSpec(RoomEventKind.Relay, "전송 릴레이",
                "켜진 노드를 순서대로 밟기", 25 * 60, 6, 1.6f),
            // 위치 관리: the safe sector turns.
            HardwareId.Hdd => new RoomEventSpec(RoomEventKind.MovingSector, "섹터 추적",
                "이동하는 구획을 따라 점유", 36 * 60, 10 * 60, 3f, 6 * 60),
            _ => throw new ArgumentOutOfRangeException(nameof(hardware), hardware, "Not a hardware area."),
        };
    }

    /// <summary>
    /// The rules of one room event, on ticks and distances only. Losing costs nothing but the
    /// reward: an optional task that punished the player for trying it would teach them not to.
    /// </summary>
    public sealed class RoomEvent
    {
        /// <summary>[초안] ticks stood on the first point to accept.</summary>
        public const int DraftStartTicks = 45;
        public const float DraftStartRadiusUnits = 1.6f;

        /// <summary>[초안] copies that may fall before the original without losing.</summary>
        public const int DraftMistakesAllowed = 1;

        private readonly int _points;
        private int _mistakes;

        public RoomEvent(in RoomEventSpec spec, int points)
        {
            if (points < 1) throw new ArgumentOutOfRangeException(nameof(points), points, "An event stands somewhere.");
            Spec = spec;
            _points = points;
            Start = new DwellGate(DraftStartRadiusUnits, DraftStartTicks);
        }

        public RoomEventSpec Spec { get; }
        public DwellGate Start { get; }
        public RoomEventState State { get; private set; }
        public int ElapsedTicks { get; private set; }
        public int Done { get; private set; }
        public bool IsRunning => State == RoomEventState.Running;
        public int TicksLeft => Math.Max(0, Spec.LimitTicks - ElapsedTicks);

        /// <summary>The point that counts right now.</summary>
        public int ActivePoint => Spec.Kind switch
        {
            RoomEventKind.Relay => Done % _points,
            RoomEventKind.MovingSector => ElapsedTicks / Spec.MoveTicks % _points,
            _ => 0,
        };

        public bool UsesZone => Spec.Kind == RoomEventKind.HoldZone || Spec.Kind == RoomEventKind.MovingSector ||
                                Spec.Kind == RoomEventKind.Relay;

        public float Progress => Spec.Goal > 0 ? Math.Min(1f, (float)Done / Spec.Goal)
            : 1f - (float)TicksLeft / Spec.LimitTicks;

        /// <summary>True on the tick the player accepts it.</summary>
        public bool TickOffer(float distanceToStart)
        {
            if (State != RoomEventState.Offered || !Start.Tick(distanceToStart)) return false;
            State = RoomEventState.Running;
            // Accepting is done standing on the first node.
            if (Spec.Kind == RoomEventKind.Relay) Done = 1;
            return true;
        }

        /// <param name="distanceToActive">Player to <see cref="ActivePoint"/>.</param>
        /// <param name="arrivalsLeft">Event enemies not yet killed, those still to come included.</param>
        /// <returns>True on the tick it ends, either way.</returns>
        public bool Tick(float distanceToActive, int arrivalsLeft)
        {
            if (!IsRunning) return false;
            bool inside = distanceToActive <= Spec.RadiusUnits;
            if (UsesZone && inside) Done++;
            ElapsedTicks++;
            if (Spec.Goal > 0 ? Done >= Spec.Goal : Spec.Kind == RoomEventKind.TimedPurge && arrivalsLeft == 0)
                State = RoomEventState.Won;
            else if (ElapsedTicks >= Spec.LimitTicks)
                State = RoomEventState.Lost;
            return !IsRunning;
        }

        /// <summary>An arrival fell. Only the RAM event cares which. True when that ended it.</summary>
        public bool NotifyKill(bool original)
        {
            if (!IsRunning || Spec.Kind != RoomEventKind.FindOriginal) return false;
            if (original) State = RoomEventState.Won;
            else if (++_mistakes > DraftMistakesAllowed) State = RoomEventState.Lost;
            return !IsRunning;
        }

        /// <summary>The area was finished without it.</summary>
        public void Withdraw()
        {
            if (State == RoomEventState.Offered || IsRunning) State = RoomEventState.Lost;
        }
    }
}
