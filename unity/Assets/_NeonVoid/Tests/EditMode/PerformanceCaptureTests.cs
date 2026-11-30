using System;
using NeonVoid.Core;
using NUnit.Framework;

namespace NeonVoid.Tests
{
    public sealed class PerformanceCaptureTests
    {
        [TearDown]
        public void Reset() => PerformanceCounters.Reset();

        [Test]
        public void QuantilesUseNearestRankAndFpsUsesTotalElapsed()
        {
            var samples = new double[] { 10, 10, 10, 70, 999 };
            var result = FrameDistribution.From(samples, 4);
            Assert.AreEqual(25d, result.meanMs);
            Assert.AreEqual(40d, result.averageFps);
            Assert.AreEqual(10d, result.p50Ms);
            Assert.AreEqual(70d, result.p95Ms);
            Assert.AreEqual(70d, result.p99Ms);
            Assert.AreEqual(70d, result.maxMs);
            Assert.AreEqual(1, result.over16_67Ms);
            Assert.AreEqual(1, result.over33_33Ms);
            Assert.AreEqual(1, result.over50Ms);
            Assert.AreEqual(999d, samples[4]);
        }

        [TestCase(0d)]
        [TestCase(-1d)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        public void InvalidIntervalsAreRejected(double ms)
        {
            Assert.Throws<ArgumentException>(() => FrameDistribution.From(new[] {ms}, 1));
        }

        [Test]
        public void DisabledCountersIgnoreWorkAndTakeClearsFrame()
        {
            PerformanceCounters.Reset();
            Assert.AreEqual(-1L, PerformanceCounters.StartTiming());
            PerformanceCounters.RecordProc(0, 99, 99, true);
            Assert.AreEqual(0L, PerformanceCounters.Take().Resolved);
            PerformanceCounters.Begin();
            long start = PerformanceCounters.StartTiming();
            PerformanceCounters.RecordProc(start, 3, 2, false);
            PerformanceCounters.RecordProc(start, 4, 1, true);
            PerformanceCounters.RecordSimulation(start);
            var sample = PerformanceCounters.Take();
            Assert.AreEqual(7L, sample.Resolved);
            Assert.AreEqual(3L, sample.Blocked);
            Assert.AreEqual(1L, sample.BudgetFailures);
            Assert.AreEqual(2L, sample.Drains);
            Assert.GreaterOrEqual(sample.SimulationMs, 0d);
            Assert.GreaterOrEqual(sample.ProcMs, 0d);
            Assert.AreEqual(0L, PerformanceCounters.Take().Drains);
        }
    }
}
