# Windows QA performance capture (P9)

This opt-in monitor is added to the generated internal Windows QA loop scene by WindowsQaBuild. It is not automatically present in ordinary editor scenes. It does not activate in the Editor or a different product identity.

Build the QA package as in WINDOWS_QA_BUILD.md, extract it, then from that folder run:

```powershell
.\NeonVoid-QA.exe --nv-performance
```

Ten seconds of warm-up, then 60 seconds of recording. Start at the hub, enter a mission and exercise actual combat; run a separate capture for a repeatable scenario (idle hub, CPU combat, GPU boss, heavy proc load, etc.). Keep resolution, quality, VSync/FPS and test sequence fixed, and record the scenario separately. For unrestricted throughput testing, set VSync off and FPS unlimited before launching. No synthetic combat is injected; no automation of gameplay, uploads, or changes to save policy. The existing QA sandbox is still used.

Reports are under the QA player's Unity persistentDataPath, in performance/<UTC timestamp>-<random id>/. frames.csv contains each measured late-update interval in milliseconds, simulation receiver stepping CPU wall time, plugin drain wall time (a subset of simulation time; do NOT add them), resolved/blocked events, drains and budget failures, and observed mission phase (0 hub, 1 motherboard, 2 area, 3 extracted, 4 failed). It includes frame stalls and probe overhead; this is not GPU timing or exact present-to-present latency. summary.json includes commit, QA version, Unity version, non-unique CPU/GPU model, memory capacity, initial screen/settings, elapsed time, mean FPS computed from total elapsed intervals, nearest-rank p50/p95/p99/max, counts over 16.67/33.33/50ms, simulation and dropped ticks, proc totals, and roughly 1 Hz sampled peak registered actor/standard projectile/boomerang counts and Unity-allocated/managed-used memory. Registered actors include dead actors still registered. Sampled peaks are lower bounds, not exact peaks; allocated memory is not process RSS or GPU usage. No device identifiers, machine names or personal save contents are collected.

Capture is bounded by 30,000 frames. A capacity stop or early exit is marked incomplete; only status=complete represents a full duration. A crash can leave no report. CPU/GPU model and initial settings are local evidence, not minimum specification approval; settings changes during capture invalidate comparisons. Reports are generated after recording, not during the measured interval. Do not use this report as a substitute for Unity Profiler/actual Windows play, verify repeated samples on target hardware, and retain raw reports for the reviewed commit. Actual performance, optimization claims and minimum specifications remain unverified.

Synthetic EditMode tests cover nearest-rank statistics, invalid intervals and gated counter reset. Unity runtime execution and actual measured FPS are not established by repository CI.

## P9 hot path comparison

Compare this change against the previous QA build (`e876f92`) using the same hardware, graphics settings and repeatable combat sequence. Registration membership is now a hash lookup rather than scanning both lists; stable upper-bound search reduces priority comparisons, but list insertion/removal still shifts elements. Proc ancestry shares immutable parents rather than copying arrays; formatting is lazy and cached, and empty budget refusal collections reuse an empty array. These are structural reductions, not measured speedups. Compare simulation and proc wall times, p95/p99 and dropped ticks under similar workload counts. Use Unity Profiler separately for GC allocations. Do not infer improvement if workloads differ.

## P9 actor and query comparison

Compare `7425211` against the new commit in the same mission and settings. Active actor ID lookup is shared, and sorted hostile snapshots are built once per team per roster revision. Each enemy copies only the hostile snapshot when stale. The registry is global like the prior scene search; disabled actors are now excluded and late spawns/team changes become visible without explicit refresh. Death alone does not remove an actor. Ordinary projectile sweeps, homing acquisition and support overlap share the existing scoped physics scratch pool; dense and initial-overlap fallback remains intentionally allocating to avoid dropping results. This reduces retained per-projectile arrays and scene-search allocations, not the number of physics queries. Verify dense overlap, wall/penetration, homing and actual AI targeting in Unity, then compare sampled workload, p95/p99, simulation cost and GC allocations. No measured improvement is claimed.

## P9 HUD comparison

Compare `cf7c546` against the new commit using idle hub, sustained damage numbers, and graphics/key settings. Empty damage frames skip slot iteration and tree lookup; visibility changes are conditional and existing labels survive damage-number toggles. Key labels and conflicts are cached per immutable binding table, and the session control guide is rebuilt when that table changes. No measured rendering speedup is claimed; profile UI layout, GC and frame distribution on the QA player.
