# Integrated internal QA

Use a clean checkout of the reviewed branch on a Windows PC with the exact Unity Editor in ProjectVersion.txt, Windows Build Support, a valid Hub activation, Python 3 and Git. The official Unity CLI is optional. Close other editors for this project before running (the balance step invokes the editor directly). No license activation or upload occurs.

```powershell
python tools/ci/run_integrated_qa.py --editor "C:\Program Files\Unity\Hub\Editor\6000.3.24f1\Editor\Unity.exe" --version 0.0.0-qa.1
```

By default, the same Editor executable is used for both Unity suites, balance and Windows build. To run only the two Unity suites, use `python tools/ci/run_unity_local.py --editor <Unity.exe>`. The direct path keeps each native NUnit report and Editor log, requiring both plus a zero exit code and validated test counts. It does not generate JUnit; use the optional `--unity-cli unity` integrated argument or the existing CLI runner if JUnit is required. Neither path activates a license. Do not add `-quit` or `-nographics` to the direct test invocation.

The four stages run sequentially: repository integrity and Python tests; both licensed Unity suites; eight controlled balance scenarios; isolated Windows QA build and independent ZIP verification. A failed stage prevents later stages. A unique evidence directory under unity/Logs/integrated-qa/<head>/run-*/ holds each stage's logs, reports and package. The same clean HEAD is checked before and after every stage. The aggregate summary rechecks native NUnit counts and report hashes, balance JSON coverage/hashes, and the Windows report, ZIP identity and digest. Existing individual commands remain usable. Skipped tests remain visible in the counts and require human review (the opt-in export is verified separately). Local evidence is not authenticated and does not automatically satisfy hosted CI.

## Manual checklist for the exact QA package

- [ ] Extract independently verified ZIP, launch on Windows, verify startup and isolated sandbox save path; never import personal or Python legacy saves.
- [ ] Test all five hardware areas, boss telegraph dodge/hit agreement, purification, successful extraction with zero and two new learns, DB movement, and restart.
- [ ] Test four consecutive deaths in disposable slots, retry after simulated IO failure, receipt replay and backup recovery. Do not deliberately damage production saves. Test simultaneous-process protection separately; full locking remains pending.
- [ ] Verify input changes, settings rollback/restart, audio, Korean fonts, onboarding, small windows and high DPI, reduced motion and essential warnings.
- [ ] Collect repeated performance captures on target hardware, comparable workload and 8–12 minute mission duration evidence; review skipped tests and failures.
- [ ] Resolve all ten open decisions in RELEASE_GATES.md, review dependency redistribution notices and signing requirements, and obtain explicit release/main merge approval.

The aggregate automated status may pass, but release_status remains blocked regardless. A human must review the actual evidence and unresolved gates. No real runtime, build, license or manual QA was executed by adding this tool.

## Next verification handoff

At baseline 9aac8b3, push #109 and PR #110 passed repository checks only. PR #110 skipped license, Unity suites and runtime gate. No native execution result was available; the previous review response also reported an insufficient review quota. The direct Editor path reduces setup requirements but does not replace license activation, actual test execution, review or manual approval. Run on the licensed Windows PC and retain the summary.json files, native XML and failing Editor logs. Do not upload any license files, credentials or personal save data. Use the exact head under review.

## Gameplay-polish branch handoff (G7-5)

PR #162 records successful native testing and Windows packaging of older source `d2b3b8917f21943de54e646279bd3b1d1d1180de`. Those results do not cover PR #167. The relevant verifier and short-path staging fixes have been carried forward; fresh commit-bound evidence is mandatory. Use `git switch fix/gameplay-polish-death-recovery` (or a separate clean worktree), `git pull --ff-only`, and record `git rev-parse HEAD` before running the integrated command above. Include the new death, save-delete, minimap, growth, skill and database tests, check all five hardware areas and repeated transitions, and review the ignored opt-ins separately. If Unity fails, retain the exact XML and Editor logs, not only a screenshot of green repository checks. Do not merge based on skipped native jobs.

## Merge candidate checklist (G7-6)

The gameplay-polish PR #167 is a candidate, not an approved release. Repository/Python success is not a native gate. The older PR #162 remains separate: reconcile its still-applicable changes after inspecting both trees; do not use its older test counts for the candidate. Record the full candidate SHA, clean working tree, exact Unity version, suite XML and integrated summary; collect the Windows QA ZIP hash and manual checklist results. Any code change requires fresh evidence for the changed commit. Retain the older branch until its remaining changes and evidence are accounted for. No branch or PR may be described as merged or verified merely because repository-only jobs pass.

## G7 candidate native-validation checkpoint

Repository-only CI #208 for `dd5b9bb301568b4822b719c1f166da016d39d6ca` passed; license, Unity suites and Unity gate were skipped. This is not native evidence. The follow-up audit corrects test inputs and timing rather than adding gameplay features. On a clean checkout of the new PR #167 head, run the integrated Windows command above, then the opt-in stress test in `PERFORMANCE_STRESS.md` with 100/500/1000 enemies. Retain the exact HEAD, XML, logs, summary and ZIP digest. Check no unexpected skips and inspect native failures before further feature work. In particular review pooled callback reentrancy, cooldown expiry, dead-agent revival, adaptive physics completeness, shared navigation, tick ordering and the repeated-area retirement regression. Historical #162 evidence is not current-head evidence. Do not merge before review and explicit approval.

## Native compile feedback for 57b80bc (2026-11-30)

Two user-supplied integrated QA attempts stopped before NUnit execution. The pinned 6000.3.24f1 Editor reported CS1503 in CombatPlayModeTests.cs (NUnit negative collection membership resolved to a string overload). A second attempt actually used 6000.6.10f1 although the project summary still listed 6000.3.24f1; it also reported four CS0619 GetInstanceID errors and detected a changed checkout. Both repository stages passed; balance and Windows packaging did not run. Corrected membership assertions to explicit CollectionAssert APIs, compare collider/projectile objects directly instead of deprecated instance IDs, and count projectile rentals so reuse cannot conceal a second shot. This is a source fix, not a passing native run. Repeat against a clean detached checkout of the new candidate using the exact pinned Editor; preserve the failed logs and do not commit editor-driven upgrade changes. The 6000.6 attempt is not evidence for a supported engine upgrade.

## Native test feedback for c5fcb44 (2026-11-30)

User-supplied integrated QA run `run-oes7g1g6`, pinned project version 6000.3.24f1: repository passed, EditMode 1499/1500 passed, PlayMode 349 passed / 5 failed / 2 skipped (356 total); balance and Windows not run. Compilation succeeded. Corrected missing-plugin report expectation (skipped, not resolved); growth terminal fixtures now activate HUD to subscribe to actual events; halted store regression asserts null snapshot, unchanged faulted file/backup and retained ledger. HUD guards unavailable snapshot without claiming zero clones, while committed phase remains intact. Status-chip membership/revision changes refresh immediately while unchanged timers stay throttled; regression uses deterministic ticks and explicit duration instead of wall-clock wait. These are targeted fixes for six reported failures, not verified passes. Repeat native QA on exact new head.

## Native test feedback for d2f24ac (2026-11-30)

User-supplied integrated QA `run-fji3olsa`, exact head `d2f24ac1f7fdbc110e6c85cfa0695d249d486e4c`, Unity project version 6000.3.24f1: repository passed; EditMode 1500/1500 passed; PlayMode 351 passed, 3 failed, 2 skipped (356 total). All three failures are the growth terminal fixture's active UIDocument missing its real UXML/panel settings, logged by HudController.Bind. The new fixture loads both shipped assets using the same editor-only approach as HudPlayModeTests; direct inactive HUD models remain unchanged. Added non-vacuous purchased-row assertions. No runtime gameplay changes. The three asset-dependent tests are Editor PlayMode cases, not standalone player tests. Balance/Windows stages were not run. Repeat the native run on the corrected head; do not carry forward the earlier pass as current-head evidence.

## H7 — offline integrated evidence revalidation

The integrated runner now checks the entire completed stage set again before publishing automated success. An earlier stage whose recorded log, summary or native report changes during a later stage invalidates the aggregate. A transferred evidence directory may also be revalidated on any machine with Python, without launching Unity or installing a license:

```powershell
python tools/ci/run_integrated_qa.py --verify-evidence "<run directory>" --expected-head "<full reviewed SHA>" --expected-editor-version 6000.3.24f1 --version 0.0.0-qa.1
```

Use identity from the reviewed checkout, not merely the supplied summary. The offline check rejects incomplete or mismatched stage records, changed digests, inconsistent native counts, balance report or Windows archive mismatches, and claims of manual/release approval. It checks internal consistency, not authenticity or proof of which executable ran; the expected editor version is checked against recorded identity, not independently attested by this change. Retain original evidence and review actual gameplay. Repository-only CI is not a substitute for exact-head native tests.

### Integrated evidence cross-checks
The native NUnit verifier rejects embedded failure records and failed/inconclusive suites even if the root claims Passed. Integrated balance verification reconstructs the comparison CSV rows from the eight validated JSON reports, so a matching file hash alone is insufficient. Integrated Windows verification requires a non-null, valid SHA-256 before inspecting the archive. These are internal consistency checks, not proof of origin or execution. Existing skipped-test review and release gates remain mandatory.

## H7 final candidate acceptance checklist (pending)

- [ ] Record exact PR #167 SHA; clean worktree, pinned Editor 6000.3.24f1, Windows Build Support. Direct Editor mode now checks the native startup log's actual engine version for each suite, and integrated revalidation checks it again. Missing, conflicting or wrong startup identity fails closed. Older direct-Editor summaries without this field need fresh evidence; optional CLI reports do not establish actual Editor identity by this check.
- [ ] Full EditMode and PlayMode tests, including all H6/H7 regressions. Review all skips; separately run opt-in controlled combat and stress tests.
- [ ] In a disposable QA slot: 4 deaths including permanent loss, dismiss result, revive and retry, refused/committed save, duplicate receipt, new mission reset; no personal save access.
- [ ] Inspect each hardware area: room markers/minimap, diverse hostile attacks, objective chain, boss warning/phase/defeat feedback, purification, extraction and rewards. Verify UI card identity across rerolls, queued level-up rewards and reset.
- [ ] Record actual playtime and damage/sustain data for each difficulty; export analytical area-difficulty scenarios and plugin pair audit separately. Estimates are not actual playtime. Compare 8–12 min per hardware, do not tune solely from estimates.
- [ ] Repeated area transitions and 100/500/1000-enemy stress; capture FPS/frame-time/GC, retained pool counts and boss subscription counts; inspect reduced motion, audio limits, high contrast, UI scaling and input.
- [ ] Independently verify exact-head Windows QA ZIP, run it on target hardware and review all release gates. Review older PR #162 separately and obtain explicit main merge approval.

This checklist is an acceptance plan, not executed evidence. Keep the candidate stable for native verification rather than treating repository-only CI as release readiness.

## H7 branch reconciliation checkpoint

Compared PR #162 head `7a3af61361f0fecef25ed61b6002b15a81ef63d2` with PR #167 head `d3a7bf8f0a870c1b1bec258a72475d9d5e772d1f`, using common ancestor `d376700ae856705e618aeb7a94e2cbf17b674f19`. All 24 changed blob paths from the older branch (including both sides of material moves) are either identical at the current head (9) or changed on both sides (15). None are untouched relative to the ancestor. This is a tree comparison, not proof of semantic equivalence; inspected the five older commits and their runtime/test hunks individually:
- Save readiness and persisted fixtures: current readiness distinguishes unprepared, deliberate off, unavailable and halted; fixture edits are persisted and extraction asserts success. Roster and audio assertions retain the corrected range and ambience count.
- NUnit known opt-in ignore handling and short-path Windows build staging: retained, with subsequent evidence checks.
- Resources material moves and scene wiring: identical blob paths; hub and board use shipped floor material and newer collision-free beacon consoles. Objective and boss primitives use the shipped wall material. New enemy silhouettes use one area-owned clone of the shipped material rather than relying solely on a shader-name lookup; verify shader variants and actual rendering in Windows separately.
- HUD old hub-only fixture was superseded by an explicit running-mission visibility assertion in the current candidate. Historical QA entries remain in INTEGRATION_QA.md, RELEASE_GATES.md and 07_ROADMAP_QA.md, scoped to their original SHA.

Do not cherry-pick or merge the divergent older branch as a whole. Keep both PRs open until exact-current-head native verification and explicit merge approval. This reconciliation did not execute Unity, verify old raw artifacts, or establish release readiness.

### H7 source cross-check checkpoint
At `0cf497f0ae8cb3303148e2fee1ffeb55f05495be` reviewed recent regression call sites for mission-level notifications, combat observer dispatch, proc queues, enemy material lifecycle, fixed tick reservations, input and HUD subtree ownership against their declared source APIs and fixture construction. This is a targeted static review, not a complete C# compiler or Unity run. The following banked-dash boundary correction and its new regression must be included in exact-head native verification. All acceptance checklist items above remain pending. Repository/Python CI does not establish that any new EditMode or PlayMode test compiled or ran.

## H7 native handoff — freeze candidate before collecting evidence

Repository-only CI #322 passed for `dde2d591d0d7d5cfe1eee63093a0c3d2959e59ba`; native jobs skipped. The subsequent QA-tool-only checkpoint does not change Unity gameplay. Record the full **reviewed PR #167 head** from GitHub, not the historical SHA in this paragraph. The run can now reject a different checkout or project Editor version before any stage begins.

Use a separate clean worktree, with the exact SHA substituted in the first line (no personal or legacy data):

```powershell
$head = "<full reviewed PR #167 head SHA>"
git fetch origin fix/gameplay-polish-death-recovery
if ($LASTEXITCODE -ne 0) { throw "fetch failed" }
git worktree add --detach ../Neon-Void-QA $head
if ($LASTEXITCODE -ne 0) { throw "worktree creation failed" }
Set-Location ../Neon-Void-QA
$editor = "C:\Program Files\Unity\Hub\Editor\6000.3.24f1\Editor\Unity.exe"
python tools/ci/run_integrated_qa.py --editor $editor --expected-head $head --expected-editor-version 6000.3.24f1 --version 0.0.0-qa.1
if ($LASTEXITCODE -ne 0) { throw "QA failed; preserve logs and stop" }
```

The balance stage now requires actual engine startup identity in its native log, both at capture and offline revalidation. Earlier balance summaries without the identity field require fresh evidence. Use direct Editor mode for this handoff; optional CLI suite reports do not independently establish the native startup version. Follow the printed evidence directory, then revalidate using the same reviewed SHA, version and Editor version. Retain failed summaries and native logs as well as successful reports. Do not upload license files, credentials or save data.

| Order | Evidence to collect | State at handoff |
|---|---|---|
| 1 | Repository, C# compile, full EditMode and PlayMode XML/logs | Repository-only success; native pending |
| 2 | Eight controlled combat trials, JSON and comparison CSV | Pending |
| 3 | Windows QA build report, verified ZIP and SHA-256 | Pending |
| 4 | [100/500/1000-enemy opt-in stress](PERFORMANCE_STRESS.md), repeated samples | Pending |
| 5 | [Windows actual gameplay/performance](WINDOWS_PERFORMANCE_QA.md), all five hardware areas and disposable save lifecycle | Pending |
| 6 | Manual gates and ten [policy decisions](RELEASE_GATES.md), separate merge approval | Blocked |

Stop feature churn at this checkpoint. Fix only demonstrated defects or failures until exact-head native evidence is available. Neither automated success nor historical PR #162 results grant approval to merge or release. User previously deferred local QA; when available, the next productive step is the native run above, not another source-only feature cycle.
