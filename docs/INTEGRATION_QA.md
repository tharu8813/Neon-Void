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
