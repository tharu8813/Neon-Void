using System;
using System.Collections;
using System.IO;
using NeonVoid.Combat;
using NeonVoid.Combat.AI;
using NeonVoid.Combat.Projectiles;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.TestTools;
using Stopwatch=System.Diagnostics.Stopwatch;
using Object=UnityEngine.Object;

namespace NeonVoid.Tests.PlayModeTests
{
    /// <summary>Opt-in synthetic workload, not an assertion that a shipping build meets a frame budget.
    /// Uses the real actor, AI, physics, simulation runner and projectile pool. No save IO.</summary>
    public sealed class CombatStressTests
    {
        private PrototypeArena _arena;
        private float _oldCapture;
        private int _oldTarget, _oldVsync;
        private bool _configured;
        private const int WarmupFrames=120;
        private const int SampleFrames=300;

        [Serializable]
        public sealed class Report
        {
            public int schema=1;
            public string environment="Unity PlayMode test / fixed simulation delta";
            public string unityVersion, cpu, gpu, graphicsApi, startedUtc;
            public int ramMb, gpuRamMb, width, height, enemies, survivingEnemies, injectedShotsPerFrame,
                warmupFrames, sampleFrames, gcGen0, gcGen1, gcGen2;
            public long simulationTicks, droppedTicks, createdShots, reusedShots, retainedShots,
                managedBytesStart, managedBytesEnd, managedBytesPeak,
                unityAllocatedBytesStart, unityAllocatedBytesEnd, unityAllocatedBytesPeak;
            public double wallFps, meanFrameMs, p50FrameMs, p95FrameMs, p99FrameMs, maxFrameMs, reuseFraction;
            public bool gcCounterAvailable, cpuTimingAvailable, gpuTimingAvailable;
            public int gcCounterSamples, cpuTimingSamples, gpuTimingSamples;
            public double meanGcAllocatedBytesPerSample, meanCpuFrameMs, meanGpuFrameMs;
        }

        [UnityTest]
        public IEnumerator SmallStressSmokeUsesRealTicksAndReusesShots()
        {
            Report report=null;
            yield return Measure(12,1,36,36,value=>report=value);
            Assert.IsNotNull(report);
            Assert.AreEqual(36,report.sampleFrames);
            Assert.AreEqual(12,report.survivingEnemies);
            Assert.GreaterOrEqual(report.simulationTicks,35);
            Assert.AreEqual(0,report.droppedTicks);
            Assert.Greater(report.reusedShots,0,"warmup should have expired reusable projectiles");
            Assert.Greater(report.meanFrameMs,0);
            Assert.GreaterOrEqual(report.p95FrameMs,report.p50FrameMs);
        }

        [UnityTest, Category("PerformanceStress")]
        public IEnumerator LargeCombatStressReport()
        {
            if(Environment.GetEnvironmentVariable("NEON_VOID_STRESS")!="1")
                Assert.Ignore("Opt-in benchmark: set NEON_VOID_STRESS=1.");
            string output=Environment.GetEnvironmentVariable("NEON_VOID_STRESS_OUTPUT");
            if(string.IsNullOrWhiteSpace(output))
                output=Path.Combine(Application.temporaryCachePath,"NeonVoidStress");
            Directory.CreateDirectory(output);
            foreach(int count in new[]{100,500,1000})
            {
                Report report=null;
                yield return Measure(count,count/100,WarmupFrames,SampleFrames,value=>report=value);
                Assert.IsNotNull(report);
                Assert.AreEqual(SampleFrames,report.sampleFrames);
                string path=Path.Combine(output,$"combat-{count}.json");
                File.WriteAllText(path,JsonUtility.ToJson(report,true));
                Debug.Log($"Neon Void stress evidence: {path}");
            }
        }

        private void Setup(int count)
        {
            _oldCapture=Time.captureDeltaTime;
            _oldTarget=Application.targetFrameRate;
            _oldVsync=QualitySettings.vSyncCount;
            _configured=true;
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=-1;
            var positions=new Vector3[count];
            int side=Mathf.CeilToInt(Mathf.Sqrt(count+4));
            int written=0;
            for(int i=0;written<count;i++)
            {
                float x=(i%side-(side-1)*0.5f)*1.55f;
                float z=(i/side-(side-1)*0.5f)*1.55f;
                if(x*x+z*z<4f) continue;
                positions[written++]=new Vector3(x,1f,z);
            }
            _arena=PrototypeArena.Build(positions);
            _arena.WithoutPlugins();
            _arena.MakePlayerUnkillable();
            // Equal 4-way archetype mix. Test-only HP avoids a declining load as enemies die.
            for(int i=0;i<count;i++)
            {
                var agent=_arena.Enemies[i].gameObject.AddComponent<EnemyAgent>();
                var archetype=EnemyArchetypeCatalog.Of((EnemyArchetypeId)(i%4));
                archetype.MaxHealth=1_000_000f;
                agent.ApplyArchetype(archetype);
            }
            // A real camera, but no shipped scene/HUD/post-processing claim.
            var host=_arena.Track(new GameObject("Stress Camera"));
            var camera=host.AddComponent<Camera>();
            host.transform.SetPositionAndRotation(new Vector3(0f,45f,-30f),
                Quaternion.LookRotation(new Vector3(0f,-45f,30f)));
            camera.orthographic=true;
            camera.orthographicSize=34f;
            camera.farClipPlane=150f;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(0.04f,0.06f,0.10f);
            var light=_arena.Track(new GameObject("Stress Light")).AddComponent<Light>();
            light.type=LightType.Directional;
            light.transform.rotation=Quaternion.Euler(50f,-30f,0f);
            Physics.SyncTransforms();
        }

        private void InjectShots(int frame,int count)
        {
            var request=new DamageRequest {Flat=0.05f,Type=DamageType.True};
            for(int i=0;i<count;i++)
            {
                // Alternate live arena sweeps and unobstructed lifetime-expiry shots.
                // The latter ensure deterministic turnover even in a crowded arena.
                float angle=(frame*count+i)*2.39996323f;
                Vector3 direction=new Vector3(Mathf.Cos(angle),0f,Mathf.Sin(angle));
                Vector3 origin=_arena.Player.transform.position+direction*1.8f;
                if(((frame+i)&1)==0) origin.y=6f;
                var shot=ProjectilePool.Rent(_arena.Runner,"Stress shot",origin,
                    2f*CombatProjectile.BaseRadiusUnits,null);
                shot.Launch(_arena.Player,request,direction,15f,24,1);
            }
        }

        private static ProfilerRecorder TryGcCounter()
        {
            try { return ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame",1); }
            catch(Exception) { return default; }
        }

        private IEnumerator Measure(int enemies,int shots,int warmup,int frames,Action<Report> done)
        {
            ProfilerRecorder gc=default;
            Report result=null;
            try
            {
                Setup(enemies);
                yield return null; // Awake/Start and broadphase settle outside measurement.
                for(int i=0;i<warmup;i++) { InjectShots(i,shots); yield return null; }
                var pool=_arena.Runner.GetComponent<ProjectilePool>();
                Assert.IsNotNull(pool);
                long beforeCreated=pool.CreatedCount, beforeReused=pool.ReusedCount;
                long startTick=_arena.Runner.TickIndex, startDropped=_arena.Runner.DroppedTicks;
                int gen0=GC.CollectionCount(0),gen1=GC.CollectionCount(1),gen2=GC.CollectionCount(2);
                result=new Report {
                    startedUtc=DateTime.UtcNow.ToString("O"),unityVersion=Application.unityVersion,
                    cpu=SystemInfo.processorType,gpu=SystemInfo.graphicsDeviceName,
                    graphicsApi=SystemInfo.graphicsDeviceType.ToString(),
                    ramMb=SystemInfo.systemMemorySize,gpuRamMb=SystemInfo.graphicsMemorySize,
                    width=Screen.width,height=Screen.height,enemies=enemies,injectedShotsPerFrame=shots,
                    warmupFrames=warmup,sampleFrames=frames,
                    managedBytesStart=Profiler.GetMonoUsedSizeLong(),
                    unityAllocatedBytesStart=Profiler.GetTotalAllocatedMemoryLong()
                };
                result.managedBytesPeak=result.managedBytesStart;
                result.unityAllocatedBytesPeak=result.unityAllocatedBytesStart;
                var times=new double[frames];
                var timings=new FrameTiming[1];
                bool frameTiming=FrameTimingManager.IsFeatureEnabled();
                gc=TryGcCounter();
                double gcSum=0,cpuSum=0,gpuSum=0;
                long previous=Stopwatch.GetTimestamp();
                for(int i=0;i<frames;i++)
                {
                    InjectShots(warmup+i,shots);
                    if(frameTiming) FrameTimingManager.CaptureFrameTimings();
                    yield return null;
                    long now=Stopwatch.GetTimestamp();
                    times[i]=(now-previous)*1000.0/Stopwatch.Frequency;
                    previous=now;
                    if(gc.Valid && gc.Count>0)
                    {
                        gcSum+=gc.LastValue;
                        result.gcCounterSamples++;
                    }
                    if(frameTiming && FrameTimingManager.GetLatestTimings(1,timings)>0)
                    {
                        if(timings[0].cpuFrameTime>0 && !double.IsInfinity(timings[0].cpuFrameTime))
                        {cpuSum+=timings[0].cpuFrameTime;result.cpuTimingSamples++;}
                        if(timings[0].gpuFrameTime>0 && !double.IsInfinity(timings[0].gpuFrameTime))
                        {gpuSum+=timings[0].gpuFrameTime;result.gpuTimingSamples++;}
                    }
                    result.managedBytesPeak=Math.Max(result.managedBytesPeak,Profiler.GetMonoUsedSizeLong());
                    result.unityAllocatedBytesPeak=Math.Max(result.unityAllocatedBytesPeak,Profiler.GetTotalAllocatedMemoryLong());
                }
                result.managedBytesEnd=Profiler.GetMonoUsedSizeLong();
                result.unityAllocatedBytesEnd=Profiler.GetTotalAllocatedMemoryLong();
                result.gcGen0=GC.CollectionCount(0)-gen0;
                result.gcGen1=GC.CollectionCount(1)-gen1;
                result.gcGen2=GC.CollectionCount(2)-gen2;
                result.simulationTicks=_arena.Runner.TickIndex-startTick;
                result.droppedTicks=_arena.Runner.DroppedTicks-startDropped;
                result.createdShots=pool.CreatedCount-beforeCreated;
                result.reusedShots=pool.ReusedCount-beforeReused;
                result.retainedShots=pool.RetainedCount;
                long total=result.createdShots+result.reusedShots;
                result.reuseFraction=total>0?result.reusedShots/(double)total:0;
                foreach(var actor in _arena.Enemies) if(actor!=null && actor.IsAlive) result.survivingEnemies++;
                double sum=0;
                foreach(double time in times) sum+=time;
                Array.Sort(times);
                result.meanFrameMs=sum/frames;
                result.wallFps=sum>0?frames*1000.0/sum:0;
                result.p50FrameMs=Percentile(times,0.50);
                result.p95FrameMs=Percentile(times,0.95);
                result.p99FrameMs=Percentile(times,0.99);
                result.maxFrameMs=times[times.Length-1];
                result.gcCounterAvailable=result.gcCounterSamples>0;
                result.cpuTimingAvailable=result.cpuTimingSamples>0;
                result.gpuTimingAvailable=result.gpuTimingSamples>0;
                if(result.gcCounterAvailable) result.meanGcAllocatedBytesPerSample=gcSum/result.gcCounterSamples;
                if(result.cpuTimingAvailable) result.meanCpuFrameMs=cpuSum/result.cpuTimingSamples;
                if(result.gpuTimingAvailable) result.meanGpuFrameMs=gpuSum/result.gpuTimingSamples;
            }
            finally
            {
                if(gc.Valid) gc.Dispose();
                Cleanup();
            }
            yield return null; // Destroy is deferred; never overlap two measured arenas.
            done(result);
        }

        private static double Percentile(double[] sorted,double fraction)
        {
            int index=Math.Max(0,Math.Min(sorted.Length-1,(int)Math.Ceiling(sorted.Length*fraction)-1));
            return sorted[index];
        }

        [Test]
        public void PercentileUsesNearestRank()
        {
            var samples=new[]{1.0,2.0,3.0,4.0,10.0};
            Assert.AreEqual(3.0,Percentile(samples,0.5));
            Assert.AreEqual(10.0,Percentile(samples,0.95));
        }

        [TearDown]
        public void Cleanup()
        {
            if(_arena!=null) { _arena.Dispose();_arena=null; }
            if(!_configured) return;
            Time.captureDeltaTime=_oldCapture;
            Application.targetFrameRate=_oldTarget;
            QualitySettings.vSyncCount=_oldVsync;
            _configured=false;
        }
    }
}
