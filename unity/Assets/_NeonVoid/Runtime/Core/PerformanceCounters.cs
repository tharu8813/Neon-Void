using System;
using System.Diagnostics;
using UnityEngine;

namespace NeonVoid.Core
{
    /// <summary>Opt-in main-thread metrics. No Stopwatch reads when disabled.</summary>
    public static class PerformanceCounters
    {
        public static bool Enabled { get; private set; }
        private static double _simulationMs, _procMs;
        private static long _resolved, _blocked, _budgetFailures, _drains;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset()
        {
            Enabled = false;
            Take();
        }

        public static void Begin()
        {
            Take();
            Enabled = true;
        }

        public static long StartTiming() => Enabled ? Stopwatch.GetTimestamp() : -1;

        private static double Elapsed(long started) =>
            (Stopwatch.GetTimestamp() - started) * (1000d / Stopwatch.Frequency);

        public static void RecordSimulation(long started)
        {
            if (Enabled && started >= 0) _simulationMs += Elapsed(started);
        }

        public static void RecordProc(long started, int resolved, int blocked, bool budgetFailure)
        {
            if (!Enabled || started < 0) return;
            _procMs += Elapsed(started);
            _drains++;
            _resolved += resolved;
            _blocked += blocked;
            if (budgetFailure) _budgetFailures++;
        }

        public static PerfFrameCost Take()
        {
            var sample = new PerfFrameCost(_simulationMs, _procMs, _resolved, _blocked, _budgetFailures, _drains);
            _simulationMs = _procMs = 0d;
            _resolved = _blocked = _budgetFailures = _drains = 0;
            return sample;
        }
    }

    public readonly struct PerfFrameCost
    {
        public readonly double SimulationMs, ProcMs;
        public readonly long Resolved, Blocked, BudgetFailures, Drains;
        public PerfFrameCost(double simulationMs, double procMs, long resolved, long blocked,
            long budgetFailures, long drains)
        {
            SimulationMs = simulationMs; ProcMs = procMs; Resolved = resolved;
            Blocked = blocked; BudgetFailures = budgetFailures; Drains = drains;
        }
    }

    [Serializable]
    public sealed class FrameDistribution
    {
        public int count;
        public double meanMs, p50Ms, p95Ms, p99Ms, maxMs, averageFps;
        public int over16_67Ms, over33_33Ms, over50Ms;

        // Nearest-rank quantiles, one observation per measured frame, not a mean of instantaneous FPS.
        public static FrameDistribution From(double[] source, int count)
        {
            if (source == null || count <= 0 || count > source.Length)
                throw new ArgumentException("No measured frames.");
            var sorted = new double[count];
            Array.Copy(source, sorted, count);
            var result = new FrameDistribution { count = count };
            double total = 0;
            foreach (double ms in sorted)
            {
                if (double.IsNaN(ms) || double.IsInfinity(ms) || ms <= 0)
                    throw new ArgumentException("Frame interval must be finite and positive.");
                total += ms;
                if (ms > 1000d / 60d) result.over16_67Ms++;
                if (ms > 1000d / 30d) result.over33_33Ms++;
                if (ms > 50d) result.over50Ms++;
            }
            Array.Sort(sorted);
            result.meanMs = total / count;
            result.averageFps = 1000d / result.meanMs;
            result.p50Ms = sorted[(int)Math.Ceiling(count * 0.50) - 1];
            result.p95Ms = sorted[(int)Math.Ceiling(count * 0.95) - 1];
            result.p99Ms = sorted[(int)Math.Ceiling(count * 0.99) - 1];
            result.maxMs = sorted[count - 1];
            return result;
        }
    }
}
