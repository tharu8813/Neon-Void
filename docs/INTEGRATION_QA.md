# Integration QA, pass 1

Baseline b6d0da90f13398e8e92faacc9dabff77fb9e92b4, repository CI #99/#100 passed. These jobs check metadata and Python, not C# compilation. The PR is still open. Source review is partial, not a full compile or test run.

## Checked source contracts

- P8 candidate fixtures: AreaBossCatalog, PluginLoadout.Clear/LevelOf/OwnedCount, PluginGrantVerdict.LevelledUp, StatCaps.Draft, AttackRateMath.IntervalTicks, ProcDrainReport class, actual HitReport fields, PrototypeArena spawn/death director, ShieldLayer.Never and RunDeathLedger phase/registration. These named APIs exist. Runtime assertions, exact timings, all regional scenarios and candidate tuning remain unverified.
- P9: graphics v1 legacy field order and checksum, v2 options, receipt revision/run types, mission phase/CanExtract, key table replacement, QA build scene creation and performance capture public APIs were reviewed. Actual serialization, editor compilation, layout and player build are not verified.

## Fixed during this pass

1. A destroyed Unity target compares equal to null while a CLR reference still exists. Homing distinguishes this from never acquiring a target; disabled or no longer hostile targets are also lost. A lost target keeps its heading, matching the existing draft policy. It does not grant extra reacquisition.
2. AreaBossBrain now consumes the active roster revision introduced in P9, including a late hostile inside the existing captured telegraph. A disabled or changed-team actor is excluded at resolution. Aim remains captured at warning start. Equal-distance fallback uses the first actor in the sorted ID list. No damage/geometry/timing values changed.
3. A default KeyBindingSlot has null strings and enum zero (Rebindable). Reject empty binding/action identity before indexing it in the display-key cache. A valid rebind creates a new table; previous table caches remain valid.

New tests cover the destroyed homing target with a second living enemy, the captured boss attack with late/disabled/changed-team actors, and default-slot/cache/rebind behavior. Tests are authored, not executed in Unity.

## Remaining gates

- Run licensed EditMode and PlayMode against the exact clean head. Review compile errors and native NUnit counts, including candidate fixture failures; do not interpret synthetic tests as actual gameplay.
- Run balance export and Windows QA package on the supported licensed editor, validate evidence, repeat performance captures and manually test onboarding, input, warnings, full mission/extraction/death/restart, save failures, and display rollback.
- Obtain decisions and redistribution approval in RELEASE_GATES.md before release. No main merge, public binary, or new save policy in this pass.

## Pass 2: save transaction integrity

A valid checksum alone does not establish the slot or expected transaction. SaveStore now checks slot identity, exact canonical contents of the temporary and replaced snapshots, and the current committed snapshot before a command and before replacement. Cross-command receipt collisions are refused; same-command receipt replay is unchanged. A failed IO step is retryable only when the original state can still be verified. If the outcome is uncertain, halt and reopen; a committed receipt can then be replayed without reapplying it. Rollback requires the backup to match the prior state; restored bytes are re-read before publishing readiness, and the backup is retained. Foreign slot/product/schema is not automatically overwritten. Six in-memory regression tests cover these cases. This is not a cross-process lock, a power-loss guarantee, or proof of actual runtime behavior. D-001/D-002/D-012/D-017 are unchanged. Actual Unity and NTFS fault testing remain outstanding.

## Pass 3: package integrity and release review

QA packaging now verifies the actual ZIP against every manifest record before publishing. Independent CLI verifies an externally supplied expected commit, editor/version and archive digest without extraction or launch. Windows path aliases, traversal, duplicate entries, file/directory conflicts, unlisted files, metadata identity and payload mismatches are rejected. Six Python synthetic tests extend the existing five. This checks consistency, not authenticity, malware, or executable behavior. The dependency register remains an inventory; no redistribution terms or approvals were inferred. See third_party/README.md and WINDOWS_QA_BUILD.md. Licensed runtime and policy approvals remain blocking.

## Final source review (save lifetime)

Final destruction now clears stat investment rows as well as XP, points and plugins. New run commands in a successor generation require a matching AllocateRunId receipt after that generation's StartNextVaccine receipt. Already committed same-command receipts remain replayable; new purification/death after a successful extraction is refused. No active-run recovery or multiple-death policy is inferred. Older tests which directly seeded the live snapshot in RegisterDeathTests, MovePluginTests and StatInvestmentCommandTests explicitly persist their fixtures in the in-memory filesystem to satisfy the current-state verification; production checks are not weakened. Two additional EditMode tests and an enhanced final destruction test were authored. This is a focused review, not an exhaustive Unity compile. Actual Unity/Windows tests and policy approvals are still required.


## Native Unity and Windows QA on 2026-11-30

The verified source and Windows package identify `d2b3b8917f21943de54e646279bd3b1d1d1180de`. PR #161 was already merged as `d376700`, with the same tree as its head `50e3a8b`. The follow-up branch is `fix/native-unity-qa`. A separate checkout avoided the open Unity project lock. Windows 11 x64 ran Hub 4.0.2, the activated Unity Personal Editor 6000.3.24f1 with Windows Build Support, Python 3.14.10 and Git 2.56.0.

| Stage | Result |
| --- | --- |
| Repository | Package structure, Unity metadata and 43 Python QA tool tests passed. |
| Native Unity | EditMode 1,430 passed. Integrated PlayMode ran 320 successfully and skipped the two configured opt-ins. The separate full run enabled both opt-ins and passed all 322 PlayMode tests with zero skips. Both suites had zero failures and inconclusive results. |
| Controlled balance | Eight scenario reports passed the native NUnit, coverage and result checks. |
| Windows packaging | `0.0.0-qa.1` Windows x64 build succeeded with 0 build errors and 0 build warnings. The ZIP payload, commit, Editor version, PE architecture and SHA-256 passed the independent verifier. |

The initial native run found four EditMode and nine PlayMode failures. Save fixtures now persist the seeded snapshots into their synthetic filesystems before commands run. Save readiness distinguishes an unprepared default director from a failed sandbox open. The chaser test starts inside aggro range, the audio test verifies the independent ambience source and unchanged voice pool, and the HUD test uses the hub to check hidden mission UI. Native NUnit verification recognizes Unity's `Skipped:Ignored` aggregate only for the two identified opt-in tests with matching counts and no failure. Windows build staging now uses a short system temporary path after Unity and Mono failed to open package paths of 260 characters or more. The first runnable player exposed magenta default materials on the hub floor and absent terminal markers. Shared URP materials now ship for runtime primitives, and generated terminals and portals have visible, non-colliding markers. The fresh Editor import still emits a Cinemachine HDRP sample assembly reference diagnostic. The captured project compile logs have no C# errors or compiler warnings.

The exact verified ZIP was extracted and its executable launched. The start screen, Korean text, hub floor and four markers, mouse aim and automatic projectile direction were observed. The sandbox slot reopened across restarts. Master volume changed to 53% and persisted after closing Settings, then quitting. Closing the window while Settings was still open left the preview volume unsaved. The 1280×720 to 1600×900 windowed change was saved and reloaded. An unconfirmed 1280×720 preview rolled back after 15 seconds. High contrast and large text were visible after restart, and the reduced-motion setting was selected and saved.

Physical keyboard movement, dash, skill activation, status effects and key rebinding remain unverified in the Windows player. The desktop automation's keyboard events produced no observed game or rebinding response. All five hardware areas (CPU, GPU, RAM, SSD and HDD), boss attacks and warnings, plugin acquisition and leveling, purification and extraction, permanent growth and DB transfers, three clones and fourth-death destruction remain unverified in direct Windows play. The PlayMode and balance suites ran against their own fixtures. Borderless mode, multi-DPI coverage and audible output were outside the observed sample.

The player completed one `--nv-performance` capture with the hub and settings UI at 1280×720, D3D12, VSync 1, i5-14600KF and RTX 5060. Over 60.003 seconds and 17,971 frames it averaged 299.50 FPS with P95 3.63 ms, P99 4.31 ms and max 47.14 ms. Sampled peaks were 113.68 MiB Unity allocated, 15.80 MiB managed, one actor and six standard projectiles. Simulation receiver CPU time totaled 359.55 ms. Plugin drain time and drain count were both zero in this workload. It measured 3,600 simulation ticks and zero dropped ticks, with 12 dropped ticks already visible before the capture window. Combat performance, startup stall attribution, repeated target hardware measurements and minimum specification remain open.

- Integrated summary, native NUnit XML, Editor logs, validated balance reports, build report, ZIP and player logs are under `unity/Logs/integrated-qa/d2b3b8917f21943de54e646279bd3b1d1d1180de/run-0ne9yokz/`. The raw player performance files are in its `manual/performance/` folder.
- The no-skip native run is under `unity/Logs/verification/d2b3b8917f21943de54e646279bd3b1d1d1180de/run-xbysauxe/`. The opt-in stress reports for 100, 500 and 1,000 enemies are under `unity/Logs/opt-in-verification/d2b3b8917f21943de54e646279bd3b1d1d1180de/stress/`.
- SHA-256 for `NeonVoid-0.0.0-qa.1-win-x64-d2b3b8917f21.zip` is `d6673e895783d525880e6e9a56404ee43658f4bceb4d1045d1ac2e4689af143e`. Earlier runs are retained under their own commit IDs.

**Evidence scope:** imported historical QA record from PR #162. This is not a result for the current gameplay-polish candidate; raw local artifacts were not retrieved in this session.
