# Gameplay polish and release recovery (2026-11-30)

User-reported runtime defects take precedence over feature expansion. Existing code is not proof of working gameplay. Preserve the approved three clones / fourth death destruction rule, separate mission/vaccine progression, three skill slots, plugin stacking and extraction/save transaction rules.

| Stage | Scope | Acceptance gate |
| --- | --- | --- |
| G1 | Death result and recovery, save-slot deletion | Successful committed surviving death closes result, restores controls and collision; failed commit retries, final destruction returns to title; occupied and corrupt slots can be deleted only with confirmation, backup cannot resurrect a deleted slot. |
| G2 | Combat hit and navigation integrity | Basic shots and skills hit visible valid enemies before/after room activation; walls block attacks; no stuck or untargetable actors; enemy chase/retreat/charge stays on traversable terrain; tests use built scene colliders. |
| G3 | Encounter pacing and progression | Distinct hardware rosters and readable attacks with telegraph/recovery, limited simultaneous pressure, fewer early enemies and HP, early meaningful level-up. Rebalance XP with reduced enemy counts, track kill time, survival and mission duration. |
| G4 | Exploration and combat feedback | Verify existing minimap, fog/question marks and special markers, enemy/player world HP, player mana, buff/debuff stacks/durations, damage feedback and readability with camera/occlusion. |
| G5 | Terminal and save UI/UX | Skill loadout, plugin DB and vaccine growth with clear comparisons, feedback, navigation, input focus, resolution scaling and coherent Korean text. |
| G6 | Hardware art and replayability | Distinct layout silhouettes, readable routes, landmarks, floor/wall materials, lighting, encounter placement, objective/reward variation; validate seeds and performance. |
| G7 | Full game pass | Test title -> save -> hub -> mission -> all hardware/bosses -> reward/extract/death -> relaunch; no progression blockers, balanced builds and meaningful choices; human playtest for fun, visual/readability polish; native Unity EditMode/PlayMode and Windows build evidence. |

## This change
- G1 partial: guard against stale synchronous death notification parking a revived actor; restore previous collider state and transform; result dismissal immediately releases UI/input; Enter fallback only for committed surviving death.
- Added PlayMode regressions for event ordering and previously disabled colliders.
- Main already contains implementations of save deletion, minimap, actor vitals and differentiated encounters. They remain unverified in the shipped game; do not mark them complete until tested.
- Existing PR #162 native Unity jobs were skipped at inspection. Keep independent changes separate; reconcile its diff rather than blindly merging. Repository-only Python CI is not evidence of native Unity success.
- Numerical tuning and art direction are provisional until real playtesting; target existing 8–12 minute mission pacing and first meaningful level-up early in the first area. Do not reduce enemy population without considering XP and rewards.


## G1 follow-up
- Keep deletion visible for every slot; disabled for genuinely empty slots. Shift + 1–3 opens confirmation without starting a mission. Escape cancels. Temporary-only slots are cleanable without preventing a new game.
- Verify each live/backup/temp deletion before continuing and preserve the recoverable copy until the final operation. Quarantined forensic files remain intentionally untouched; this is not a secure disk erase.
- Added six EditMode cases for temporary-only, unreadable and interrupted deletion/retry; expanded the existing committed death PlayMode regression with immediate dismissal and live collision checks.
- Native verification remains outstanding; do not claim G1 complete on repository-only checks.

## G2 first combat pass
- Read player projectile/laser/boomerang aim from the current routed simulation tick instead of previous render-frame facing (manual/test actors retain authored transform aim). Recalculate facing from the achieved movement position.
- Enemy navigation tests planar body radius and subdivides long steps; normal movement can slide along an open axis, while a committed charge never reroutes. Blocked retreat no longer becomes pursuit. Same-cell pursuit no longer returns an unconditional zero vector.
- Solid scenery wins equal-distance sweep ties and laser initial wall overlap stops just as an ordinary shot does.
- Added body clearance/long-step regression, muzzle wall parity and generated room enemy hit-before/after-wake regressions. Native tests and direct gameplay still require execution; this is not closure of G2.

## G2 second combat pass
- Cancel stale charge state on lost/replaced target, root, stun and interrupted line of sight during warning; preserve a recovery interval. A committed dash cannot damage a target behind/sideways or through cover, and one successful intent per charge remains the limit.
- Suppress additional attack intents during an existing ordinary windup; independent ally support still runs. Clear pending attacks when an agent is disabled, reconfigured or dead. Resolve charge contact at the same position as the decision and recheck range/LOS for charge and ranged attacks.
- Added six pure brain regression cases and a PlayMode disable/re-enable warning regression. Native Unity execution remains required; balance numbers and the actual player-reported scene are not yet certified.

## G3 first pacing pass (draft tuning)
- Nominal normal/elite count changes from 24/3 to 16/2; per-kill XP rises from 16/32 to 24/48. The three-objective full clear stays at 720 XP, and two objectives still give 680. Five normal kills (formerly seven), or three plus an objective, reach mission level 2. Permanent vaccine XP and level curves unchanged.
- New generator version 3 records changed placements; older versions keep the historical population budget (not a promise of replaying old builds' entire gameplay). A generation shortfall now retries rather than silently reducing XP. Size and environment population modifiers remain in effect.
- First-area HP/attack multipliers change from 0.70/0.80 to 0.60/0.70; first-area elite HP multiplier 1.65 to 1.45. Existing three-clears interpolation, mutation and later stats preserved. Values are provisional, not measured combat times.
- Fix late enemy kill XP after purification using the current area's original index, including the fifth area. Added first-level, old-budget, 100-seed room-density and late-kill regression cases. Native execution and human pacing checks pending.

## G3 second pacing pass (hardware combat profiles)
- Generated CPU chasers: quicker 18-tick windup with 90-degree frontal contact sector. GPU ranged: 3-shot fan, 5 after two purifications, 14-degree intervals, longer warning and cooldown; each shot receives an equal share of the original attack request. RAM support: ally-only regeneration (0.6 HP per periodic event for 120 ticks) plus reduced empower. SSD charger: faster committed dash, 30-tick warning and longer recovery; SSD ranged: faster single projectile. HDD guardian: 160-degree frontal sweep with 20% slow for 60 ticks on nonlethal health damage.
- Telegraph fan rays and contact arcs share the exact data used by attack resolution. No new permanent effects or summon XP sources. Existing base archetypes and save formats retained.
- Added hardware profile validation across all roles and mission stages, symmetric fan checks and real projectile/ally status PlayMode regressions. Numerical tuning and actual Unity execution remain pending.

## G4 first UI pass (exploration map)
- Separate unknown markers from objective/hazard/boss roles, show visited-room remaining enemies and cleared state, highlight current room, preserve exploration while modal overlays cover the HUD. Exploration resets on area rebinding; no save changes.
- Show explored/total rooms, objective progress, locked/open boss and phase-driven purification/extraction destination at its actual cell. Map still shows dimmed overall floor connectivity; no undiscovered enemy counts or positions. Increased map panel to 260 x 195 map content height.
- Added PlayMode exploration/survivor/reset and phase/destination regression cases. Unity runtime and final screenshot/layout verification still pending.

## G4 second UI pass (combat readability)
- Show actual positive HP restored through a presentation-only actor event; buffer recovery separately from damage, split mixed shield/HP loss into distinct entries, preserve bounded grouping and suppress stale damage labels while modal UI covers combat.
- Fix overhead fill flex growth, add separate shield bar, player HP/MP numeric values, capsule-top positioning, attack-warning border, control-priority status chips with remaining duration and stack counts, maximum four visible effects plus overflow. Existing LOS checks retained. Accessibility styles included.
- Added two pure buffer tests and one actual-heal event PlayMode regression. No combat arithmetic or save changes; runtime rendering and performance verification pending.

## G5 first terminal pass (skills)
- Skill browser search by display name, key or role, attack/movement/survival filters, compact actual mana/effective cooldown summaries and result count. Preserve range and damage detail.
- Show exact before/after slot changes using SkillSlots.Equip without applying the result; keep equip/swap action outside the scroll view; disable actions when unavailable, already equipped or filtered out. Slot selection resets preview, and reopening resets search/filter. No new equip rules or save changes.
- Added pure filter/summary regression. Real UI interaction, layout and Unity tests remain pending.

## G5 second terminal pass (plugin database)
- Split owned-instance browser and detail pane; combine ownership, grade (including unknown), key/name/effect search and deterministic sorting. Render up to 30 rows per page without imposing any ownership limit. Show saved level, current catalogue ceiling and level multiplier, separate same-definition counts by holding, current and proposed destination/risk, and instance ID. Base effect text is explicitly labelled; no claim of exact runtime stacking or rerolled stats.
- Move only the selected instance via existing acknowledged save command; guard action by terminal reach and current availability. No changes to ownership or level rules. Added combined filter/sort/identity regression. Native UI and commit verification remain pending.

## G5 third terminal pass (vaccine growth)
- Add 1/5/10-step atomic investment choices, actual allocation-based multi-step previews, exact costs/shortfalls and historical spent points. Show point allocation progress, affordable/invested filters, and draft combat caps where known. Clearly label permanent values before combat modifiers/caps; no new cap enforcement or growth rules.
- Confirm free redistribution before committing; cancel/close clears confirmation. Guard purchase and reset with fresh hub/terminal/availability checks; existing acknowledged transaction remains authoritative. Added batch preview/shortfall and cache invalidation tests. Unity execution and final layout testing pending.

## G6 first environment pass (terrain readability)
- Extend the existing hardware terrain motifs with world-aligned panel bevels, height-aware wall rails and top/side shading, using the actual wall height. Muted stationary decor preserves warning contrast.
- Add deterministic corridor circuit inlays with five motif-specific geometries and thresholds only at actual room/corridor boundaries. Skip hazard and station cells. Budget 512 edges / 8192 vertices, combined into the existing landmark renderer and material; no physics objects, extra lights, gameplay RNG or map seed changes. Existing landmark toggle and destruction lifecycle retained.
- Added geometry invariants across five hardware types and three sizes; extend material integration test. Real shader compilation, screenshots and frame-time measurements remain pending. This pass changes visual architecture, not room topology.

## G6 second environment pass (hardware topology)
- Generator v4 preserves the v1-v3 room placement and tree-carving code path. CPU keeps compact pursuit layouts and HDD keeps the original broad chambers/limited branch network; GPU may add two detour-saving crosslinks, RAM one nearby-bank shortcut, SSD one aligned straight transfer lane. Optional routes never run through unrelated rooms or directly join the entrance/original farthest room; maximum 12 new floor cells per link, at least six cells of detour reduction, within the existing floor budget. Optional links are skipped when no valid candidate exists.
- All objectives, boss, enemy and hazard placement still run on the final terrain, followed by the existing validator and deterministic fallback. No gameplay RNG is consumed for links. Added 40-seed-per-hardware regression for versioned footprint, bounded additions, reproducibility and reachability. Real Unity tests and play pacing remain pending.

## G7 first integration audit
- Confirmed previous repository-only checks, not C# compilation or native Unity tests. Corrected generated area contact/charge LOS mismatch: one effective brain config drives both perception and intent, ordinary warnings cancel on loss of sight, standalone chargers also respect cover. Legacy standalone contact policy unchanged. Added two pure and one real-collider regression; isolate GPU projectile and RAM ally tests from player's automatic fire; fix static test helper invocation in minimap test (compile error). SaveConnection test revival assertions retained after checking RunDeathDirector's synchronous revive-on-ack path.
- Native verification remains blocked in this session: the workflow intentionally requires manual dispatch and a supported license secret, or a local Unity Hub-licensed editor. No verified result from either route yet. PR #162 remains separate and unmerged. Do not promote this branch to a verified release.

## G7 second integration audit (balance evidence)
- The prior balance exporter still used unscaled base archetypes and a fixed x2.5 elite multiplier. Extract the actual generated-enemy stat pipeline into one shared method, including hardware pattern, stage, elite overrides, mutation and LOS. Runtime values unchanged. Export five stage variants, real per-event full-clear XP, generator version and separate generated-encounters.csv with theoretical DPS/TTK and per-projectile/all-projectile damage. Remove misleading per-area comparison with whole-mission 8–12 minute target. Existing nominal growth/reward reports retained.
- Add cross-hardware/role scaling and mutation assertions, plus a built-area five-normal-death XP integration regression (scripted kills, not a measured time trial). No additional numerical tuning without native evidence. Actual export, Unity tests, combat duration, human skill/dodge/route data still pending.

## G7 third integration audit (mission lifecycle)
- Reject direct duplicate mission starts before allocating run ids. Do not reset a settled death ledger until the new run id is allocated and the flow accepts the new mission. Preserve pending-death refusal and explicitly non-persistent prototype play. Persistent halted/unavailable or failed allocation no longer falls back to guessed ids. Refuse re-entry for a destroyed vaccine, including direct calls bypassing HUD.
- Extend hub death/retry regression with real actor collision, death model dismissal and new-run XP/ledger reset. Extend fourth-death and duplicate-start checks; add temporary-store corruption during next allocation to assert the previous committed result, clone count and run identity are preserved. Tests drive the hub/model and actual save store, not the rendered title/terminal UI; native execution and manual end-to-end Windows play remain pending.

## G7 fourth integration audit (presentation allocations)
- Reuse four status labels plus overflow per overhead plate; update bars, numeric amounts, warnings and visibility only when values change. Avoid per-frame actor component lookup and duplicate camera projection by caching controller references per roster revision and converting the already projected screen point. Spread first LOS recheck intervals without changing combat RNG. Prune retired/dead/nonhostile plates even while covered or without a camera; clear destroyed-area minimap references on unbind/HUD disable. Existing projectile/effect/laser pools remain intact.
- Add real UXML PlayMode regression for slot reuse, covered actor retirement and HUD cleanup. Existing stress profiler reports CPU/GPU/GC/frame-time and pool reuse when run with Unity. No frame-rate gain or allocation measurement claimed; native validation remains pending.

## G7 fifth audit (native QA readiness, not execution)
- PR #162 documents native Unity/Windows evidence for older commit d2b3b8917f21943de54e646279bd3b1d1d1180de. Do not attribute those results to the gameplay-polish branch. Port the still-relevant strict NUnit opt-in aggregate handling and short temporary Windows staging; keep report and ZIP validation. Use existing Resources materials for generated decks and prototype station/body fallback, preserving material GUIDs and newer portal/terminal/enemy visual components rather than overwriting them with the earlier prototype markers. Require the extraction regression to acknowledge its actual commit.
- The current environment has no Unity Editor, Windows player or workflow-dispatch connector action. Ordinary checks on a827e38 were green, all native jobs skipped. Run integrated QA on the exact new clean branch with activated Editor 6000.3.24f1 and Windows Build Support; no claim that the new C# compiles or tests pass. PR #162 is separate and conflicts with main; no blind merge or release approval.

## G7 sixth audit (merge candidate handoff)
- Prior exact head 20a4e9c446382dec62e702fdb9183c6ea388955f: both repository/Python checks succeeded; native Unity suites, license and gate skipped. PR #167 was mergeable against main 58e64ce92f0d210afbbcaf4333c960dc2ff17c08, not native-verified. Automated review did not run due to quota. PR #162 is separate, conflicting and has evidence only for older source; keep it for reconciliation, not automatic merge/delete.
- Final focused source audit: cross-checked shared stat caps, skill library/slots, roster/mana types, generator distance APIs, XP budgets, save state and enemy charge config. Growth content identity now includes batch/cost/shortfall/ownership values even if all previews are unaffordable (regression added). Normalize absent or disabled player references and compare managed identity in overhead HUD cleanup. This is not an exhaustive compilation audit.
- Merge prerequisites: exact candidate native compilation and EditMode/PlayMode results (review any skips), controlled balance and verified Windows x64 package, disposable-slot gameplay checks, independent review of failures and release decisions, explicit merge approval. No main mutation or branch deletion before evidence; stop adding speculative features and resolve real test failures when available.

## G7 follow-up: reconcile PR #162 without replacing new gameplay
- Reviewed all 17 changed paths in #162 against ac30346. The save readiness distinction, persisted fixtures, native NUnit handling, staging, runtime material GUID moves, floor/station/body materials and newer HUD assertions are already covered. New enemy body presentation supersedes the older sphere fallback; new FloorBeacon console/rings supersede old cube/cylinder markers. Apply shipped NV_Wall to the existing console and disable its primitive collider immediately; retain ring and progress visuals. Extend real hub test to check all four terminals and all five portals, console material, ring renderers and no enabled decorative colliders. Strengthen initial enemy target and independent ambience source assertions.
- Preserve the historical #162 QA records verbatim with explicit scope notes in the main QA documents. The older report is not proof of current compilation or a release; raw files remain local. No merge or deletion of #162 while the exact combined candidate is unverified. No native tests run here.

## G7 focused follow-up: explicit enemy initialization
- EnemyAgent.ApplyArchetype configures CombatActor immediately, whereas Start previously applied the same stats again unless area navigation was attached. CombatActor.Configure fills HP, so an explicitly configured standalone/spawned enemy hit before Start could regain health on its first frame. Track successful application and skip only the redundant Start application; serialized archetype initialization and deliberate subsequent ApplyArchetype calls retain their behavior. Added a pre-Start damage regression using the GPU profile. No numerical balance changes. Prior b85c8d0 ordinary CI passed, native suites skipped; new test not executed in this environment.

## G7 focused follow-up: same-frame area retirement
- MotherboardDirector.TakeTheAreaAway previously queued Destroy while area actors and colliders remained active until the end of the Unity frame. Multiple simulation ticks per render frame could therefore see the retired area. Deactivate the root before deferred destruction, player movement and AreaLeft notification, triggering existing OnDisable roster/receiver/subscription cleanup immediately. Extend the hub death/retry regression to assert the retired actors are inactive and absent from the combat roster during AreaLeft, rather than only checking eventual destruction after four frames. Runner-owned projectiles/effects outside the area root are unchanged; this is not a comprehensive transient-effect cleanup. Prior f05633b repository checks passed, native execution skipped; new regression has not run here.

## G7 focused follow-up: transient combat effect retirement
- On accepted area entry, area retirement and accepted hub return, retire active runner-owned ordinary projectiles, boomerangs, persistent damage fields and laser visuals. Existing despawn/pool return paths unregister ticks, clear owners and hit ledgers and release boomerang attack holds exactly once. Retain idle objects for reuse. The scan is scoped to the shared mission runner's active descendants and runs only on transitions; it is not a global scene search. No mid-area lifetime or damage changes, no removal of timed actor statuses, no guarantee for arbitrary effects outside the runner hierarchy.
- Added four-kind cancellation/idempotency/reuse regression and extended the actual hub death transition test to require old projectiles inactive at AreaLeft. Prior c877dff repository checks passed; native tests skipped. New C# and tests require actual Unity verification.

## G7 focused follow-up: new mission transient state
- PluginProcDirector.BeginMission now resets pending proc events/internal cooldowns, charge/fever, timers, burst progress, dash contact history, damage-condition counter and reseeds the reward stream from the accepted run before rebuilding the loadout. Session diagnostic totals retained. Hub's accepted start clears actor statuses/shields/skill cooldowns and reseeds the surviving actor's combat RNG; clears queued shots/attack hold and dash/input latches after pooled effects are retired. Accepted hub return clears queued shots and dash state. Same-run area changes retain actor status/cooldown and plugin progression; no new health/mana refill or changes to permanent stats or skill definitions. This is a provisional boundary policy, not a new approved balance rule. Direct mission-only prototype calls that bypass the hub do not get the player-specific hub reset.
- Added hub retry regression without revive, checking cooldown, shield, status, timer, burst, banked dash and equipped skill/base stats/HP/MP preservation. Prior dd8e76d repository-only checks passed; native suite still skipped. New C# and regression not executed here.

## G7 focused follow-up: shield expiry and current tick identity
- CombatActor now expires shields on its actual logic tick even without a hit and clears shields before revival notification. ShieldStack prunes expired layers before grants and positive hits, avoids source lookup for independent stacks, compacts expiry in stable linear time, rejects infinite grants and avoids expiry timestamp wrap. Approved newest-first / independent-layer / inclusive expiry policy retained; no stack count cap introduced. Runner.TickIndex now exposes the executing tick instead of the clock's already-reserved end-of-frame catch-up index, so shield grants/hits and other callers use consistent timestamps.
- Added two EditMode regressions (expired refresh/absorption and 2000-layer expiry), infinite grant assertion, and two PlayMode regressions (actor expiry and multi-tick runner identity). Prior 6b1575e ordinary CI passed; current native compile/tests still not executed. Status aggregate/chain behavior and numerical balance unchanged in this slice.

## G7 focused follow-up: status expiry and periodic lifecycle
- Independent applications bypass source search; expiry and cleanse compact survivors in stable linear order. Status revision invalidates actor stats for direct apply/remove/clear/expiry, while unchanged-magnitude timer refreshes do not force recalculation. Revive clears queued periodic events from the prior life. Per-instance firing, expiry-before-event, stack limits, magnitudes, and event ordering remain unchanged.
- Added two EditMode and two PlayMode regressions for interleaved expiry/firing, revision, direct cleanse, and synchronous revive. Previous a240416 PR repository check passed; Unity jobs skipped. New native tests and performance profiling are not run here.

## G7 focused follow-up: checked proc resolution and refusal reporting
- ProcQueue/ProcTriggerRouter expose checked resolution while preserving the legacy action handler API. Dequeued but skipped work is counted separately and still consumes the unchanged drain budget. Missing/suppressed plugin, missing actor/owner, and direct damage/mark on dead targets cannot create phantom effect-resolution triggers or advance burst counters; dead registered targets remain legal chain/explosion anchors. Refusal-only ticks are drained and reported immediately. Existing FIFO, cooldown reservation at enqueue, ancestry, occurrence/depth/event limits and damage rules unchanged. No change to no-neighbour chain semantics in this slice.
- Four EditMode regressions cover checked FIFO/budget, refusal-only reporting, failed resolution/R04 isolation and suppression. Previous 612e8bf PR repository CI #184 passed; Unity jobs skipped. Native compilation, tests and performance measurement remain pending.

## G7 focused follow-up: cooldown retention and indexed effect lookup
- Prune expired per-target cooldown reservations once per 60 simulation ticks, only after the queue is empty; active cooldowns, enqueue reservations, FIFO and authored cooldown lengths unchanged. Pruning assumes monotonic simulation ticks and fixed cooldown durations within a run. Keep dictionary capacity for reuse rather than claiming immediate heap release.
- Active effect lookup uses a lazily rebuilt carry-order index; grant, suppression, restoration and clear invalidate it, and level changes read the live card. Preserve first-match semantics for duplicate ids. Added two cooldown and one lookup EditMode regression. Previous b8fb77b PR CI #186 passed repository checks; Unity tests skipped. Native verification and measured profiling remain outstanding.

## G7 focused follow-up: adaptive combat physics scratch buffers
- Overlap and non-initial-overlap sweep leases learn a larger retained buffer after saturation (16 up to 128 entries, with spare capacity when possible), while the first saturated query still obtains authoritative full results. Subsequent dense queries reuse the learned storage. Initial-overlap sweep fallback and complete-query fallback at retention limit remain intact; the retention cap is not a target cap. Return clears only written buffer slots, nested leases remain independent, and sweep sorting/scenery precedence are unchanged. Unity overlap order remains unspecified, as before.
- Extended two existing PlayMode cases for warm-buffer reuse and added above-retention-limit completeness regression. Prior 1cfddad PR CI #188 passed repository checks; Unity jobs skipped. Native tests and measured GC/frame timings remain outstanding.
