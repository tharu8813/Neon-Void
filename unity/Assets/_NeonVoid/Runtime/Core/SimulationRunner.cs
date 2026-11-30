using System.Collections.Generic;
using UnityEngine;

namespace NeonVoid.Core
{
    /// <summary>Anything that advances with the 60 Hz logic tick.</summary>
    public interface ISimulationTickReceiver
    {
        /// <summary>
        /// Lower runs first. Order is an explicit number rather than registration order so a
        /// prefab being enabled a frame earlier cannot change simulation results.
        /// </summary>
        int TickOrder { get; }

        /// <summary>Advance exactly one logic tick.</summary>
        void OnSimulationTick(long tickIndex);
    }

    /// <summary>
    /// The one clock the whole simulation runs on, as docs/06 section 4 requires
    /// (SimulationClock separate from RenderClock, one consistent fixed order).
    /// <para>
    /// Before this existed the player driver owned a private clock. That was fine while
    /// movement was the only thing simulated, but the moment combat also ticks, two private
    /// clocks drift apart: each accumulates its own rounding, so status durations, cooldowns
    /// and movement stop agreeing about what tick it is. Ticking everything from one
    /// accumulator removes that whole class of bug rather than making it small.
    /// </para>
    /// <para>
    /// Receivers are sorted by <see cref="ISimulationTickReceiver.TickOrder"/> and every
    /// receiver completes a tick before the next tick starts, so a chain of effects can never
    /// straddle two ticks.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class SimulationRunner : MonoBehaviour
    {
        /// <summary>Order slots, so tick order reads as intent rather than as magic numbers.</summary>
        public static class Order
        {
            public const int Input = 0;
            public const int Player = 100;
            public const int Actors = 200;
            public const int Projectiles = 300;
            public const int Effects = 400;
        }

        [Tooltip("Ticks a single frame may run while catching up after a stall.")]
        [SerializeField, Min(1)] private int maxTicksPerFrame = 8;

        private readonly TickReceiverSet _receivers = new TickReceiverSet();
        private SimulationClock _clock;

        /// <summary>Currently executing tick, or last completed tick outside dispatch.
        /// The clock reserves a whole frame's catch-up budget in Advance; receivers must
        /// not observe its future index while an earlier tick is executing.</summary>
        public long TickIndex { get; private set; }

        /// <summary>Ticks abandoned because a frame exceeded the catch-up budget.</summary>
        public long DroppedTicks => _clock?.DroppedTicks ?? 0L;

        /// <summary>Fraction of a tick accumulated, for presentation interpolation only.</summary>
        public double InterpolationAlpha => _clock?.InterpolationAlpha ?? 0.0;

        private void Awake() => _clock = new SimulationClock(maxTicksPerFrame);

        private readonly System.Collections.Generic.HashSet<object> _pausedBy =
            new System.Collections.Generic.HashSet<object>();

        /// <summary>
        /// Whether anything has asked the simulation to stop. While paused no time is fed to the
        /// clock, so no tick runs and none is owed afterwards: resuming continues from the same
        /// tick index with nothing caught up. The sequence of ticks - and every result in it -
        /// is the same as if the pause had not happened.
        /// </summary>
        public bool IsPaused
        {
            get
            {
                // A destroyed Unity owner may still be a non-null managed object.
                // Plain CLR tokens remain valid until explicitly released.
                if (_pausedBy.Count > 0)
                    _pausedBy.RemoveWhere(IsDestroyedPauseOwner);
                return _pausedBy.Count > 0;
            }
        }

        private static readonly System.Predicate<object> IsDestroyedPauseOwner =
            owner => owner is UnityEngine.Object unityOwner && unityOwner == null;

        /// <summary>Adds or removes one reason to pause. Several screens can hold a pause at once.</summary>
        public void SetPaused(object owner, bool paused)
        {
            if (owner == null) return;
            if (paused)
            {
                if (!IsDestroyedPauseOwner(owner)) _pausedBy.Add(owner);
            }
            else _pausedBy.Remove(owner);
        }

        public void Register(ISimulationTickReceiver receiver) => _receivers.Register(receiver);

        public void Unregister(ISimulationTickReceiver receiver) => _receivers.Unregister(receiver);

        public int CountReceivers<T>() where T : class, ISimulationTickReceiver => _receivers.CountOf<T>();

        private void Update()
        {
            if (IsPaused)
                return;

            int ticks = _clock.Advance(Time.deltaTime);
            if (ticks <= 0)
                return;

            long started = PerformanceCounters.StartTiming();
            int begun = 0;
            long firstTick = _clock.TickIndex - ticks + 1;
            try
            {
                for (; begun < ticks;)
                {
                    // Finish every receiver in the current tick. A pause requested
                    // by one of them takes effect at the next tick boundary.
                    if (IsPaused) break;
                    TickIndex = firstTick + begun++;
                    _receivers.Step(TickIndex);
                }
            }
            finally
            {
                // Even a receiver exception must not silently advance the index
                // over ticks that never began. An interrupted tick is not replayed.
                _clock.CancelUnstartedTicks(ticks - begun);
                PerformanceCounters.RecordSimulation(started);
            }
        }
    }
}
