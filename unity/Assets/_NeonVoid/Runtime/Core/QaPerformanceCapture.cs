using System;
using System.Globalization;
using System.IO;
using NeonVoid.Combat;
using NeonVoid.Combat.Projectiles;
using NeonVoid.Missions;
using UnityEngine;
using UnityEngine.Profiling;

namespace NeonVoid.Core
{
    /// <summary>Attached only to the generated internal QA player. No automatic start or upload.</summary>
    [DefaultExecutionOrder(10000)]
    public sealed class QaPerformanceCapture : MonoBehaviour
    {
        public const double WarmupSeconds = 10d;
        public const double CaptureSeconds = 60d;
        private const int Capacity = 30000;
        [SerializeField] private string head;
        private SimulationRunner _runner;
        private MissionRunDirector _mission;
        private double[] _frames;
        private PerfFrameCost[] _costs;
        private int[] _phases;
        private int _count;
        private double _warmupAt, _startedAt, _lastAt, _nextProbeAt;
        private long _startTicks, _startDropped;
        private bool _recording;
        private Report _report;

        [Serializable]
        private sealed class Report
        {
            public int schema = 1;
            public string head, version, unityVersion, cpu, gpu, graphicsApi, status;
            public int systemMemoryMb, graphicsMemoryMb, processorCount, width, height, targetFps, vsync, quality;
            public double elapsedSeconds, simulationMs, procMs;
            public long simulatedTicks, droppedTicks, procResolved, procBlocked, procBudgetFailures, procDrains;
            public int workloadProbes, sampledPeakActors, sampledPeakProjectiles, sampledPeakBoomerangs;
            public long sampledPeakUnityAllocatedBytes, sampledPeakManagedUsedBytes;
            public FrameDistribution frames;
        }

        public void Configure(string commit) => head = commit;

        private void Start()
        {
            if (Application.isEditor || Application.companyName != "NeonVoidQA" ||
                Application.productName != "NeonVoid-QA" ||
                Array.IndexOf(Environment.GetCommandLineArgs(), "--nv-performance") < 0 ||
                string.IsNullOrEmpty(head) || head.Length != 40)
            {
                enabled = false;
                return;
            }
            _runner = FindFirstObjectByType<SimulationRunner>();
            _mission = FindFirstObjectByType<MissionRunDirector>();
            if (_runner == null || _mission == null)
            {
                Debug.LogError("[NV QA] Performance capture requires a loop scene.");
                enabled = false;
                return;
            }
            _frames = new double[Capacity];
            _costs = new PerfFrameCost[Capacity];
            _phases = new int[Capacity];
            _warmupAt = Time.realtimeSinceStartupAsDouble;
            Debug.Log("[NV QA] Performance capture starts after 10 seconds and records 60 seconds.");
        }

        private void Begin(double now)
        {
            _report = new Report
            {
                head = head, version = Application.version, unityVersion = Application.unityVersion,
                cpu = SystemInfo.processorType, gpu = SystemInfo.graphicsDeviceName,
                graphicsApi = SystemInfo.graphicsDeviceType.ToString(), processorCount = SystemInfo.processorCount,
                systemMemoryMb = SystemInfo.systemMemorySize, graphicsMemoryMb = SystemInfo.graphicsMemorySize,
                width = Screen.width, height = Screen.height, targetFps = Application.targetFrameRate,
                vsync = QualitySettings.vSyncCount, quality = QualitySettings.GetQualityLevel()
            };
            _startedAt = _lastAt = _nextProbeAt = now;
            _startTicks = _runner.TickIndex;
            _startDropped = _runner.DroppedTicks;
            _recording = true;
            PerformanceCounters.Begin();
        }

        private void LateUpdate()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (!_recording)
            {
                if (now - _warmupAt >= WarmupSeconds) Begin(now);
                return;
            }
            double ms = (now - _lastAt) * 1000d;
            if (ms <= 0d) return;
            _lastAt = now;
            var cost = PerformanceCounters.Take();
            _frames[_count] = ms;
            _costs[_count] = cost;
            _phases[_count] = (int)_mission.Flow.Phase;
            _count++;
            _report.simulationMs += cost.SimulationMs;
            _report.procMs += cost.ProcMs;
            _report.procResolved += cost.Resolved;
            _report.procBlocked += cost.Blocked;
            _report.procBudgetFailures += cost.BudgetFailures;
            _report.procDrains += cost.Drains;
            if (now >= _nextProbeAt)
            {
                _nextProbeAt = now + 1d;
                Probe();
            }
            if (now - _startedAt >= CaptureSeconds || _count == Capacity)
                Finish(now - _startedAt >= CaptureSeconds ? "complete" : "capacity_reached");
        }

        private void Probe()
        {
            _report.workloadProbes++;
            _report.sampledPeakActors = Math.Max(_report.sampledPeakActors, _runner.CountReceivers<CombatActor>());
            _report.sampledPeakProjectiles = Math.Max(_report.sampledPeakProjectiles, _runner.CountReceivers<CombatProjectile>());
            _report.sampledPeakBoomerangs = Math.Max(_report.sampledPeakBoomerangs, _runner.CountReceivers<BoomerangProjectile>());
            _report.sampledPeakUnityAllocatedBytes = Math.Max(_report.sampledPeakUnityAllocatedBytes,
                Profiler.GetTotalAllocatedMemoryLong());
            _report.sampledPeakManagedUsedBytes = Math.Max(_report.sampledPeakManagedUsedBytes,
                GC.GetTotalMemory(false));
        }

        private void Finish(string status)
        {
            if (!_recording) return;
            _recording = false;
            PerformanceCounters.Reset();
            try
            {
                _report.status = status;
                _report.elapsedSeconds = _lastAt - _startedAt;
                _report.simulatedTicks = _runner != null ? _runner.TickIndex - _startTicks : 0;
                _report.droppedTicks = _runner != null ? _runner.DroppedTicks - _startDropped : 0;
                if (_count > 0) _report.frames = FrameDistribution.From(_frames, _count);
                string directory = Path.Combine(Application.persistentDataPath, "performance",
                    DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(directory);
                // Emit the raw observations first. No paths, IDs or save data are sampled.
                using (var writer = new StreamWriter(Path.Combine(directory, "frames.csv")))
                {
                    writer.WriteLine("frame,interval_ms,simulation_ms,proc_ms,resolved,blocked,budget_failures,drains,mission_phase");
                    for (int i = 0; i < _count; i++)
                    {
                        var c = _costs[i];
                        writer.WriteLine(FormattableString.Invariant(
                            $"{i + 1},{_frames[i]:R},{c.SimulationMs:R},{c.ProcMs:R},{c.Resolved},{c.Blocked},{c.BudgetFailures},{c.Drains},{_phases[i]}"));
                    }
                }
                File.WriteAllText(Path.Combine(directory, "summary.json"), JsonUtility.ToJson(_report, true));
                Debug.Log("[NV QA] Performance evidence written: " + directory + " (" + status + ")");
            }
            catch (Exception ex)
            {
                Debug.LogError("[NV QA] Performance report failed: " + ex.Message);
            }
            enabled = false;
        }

        private void OnDisable()
        {
            if (_recording) Finish("interrupted");
        }
    }
}
