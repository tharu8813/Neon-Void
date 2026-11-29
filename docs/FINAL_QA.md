# Integrated internal QA

Use a clean checkout of the reviewed branch on a Windows PC with the exact Unity Editor in ProjectVersion.txt, Windows Build Support, a valid Hub activation, official Unity CLI, Python 3 and Git. Close other editors for this project before running (the balance step invokes the editor directly). No license activation or upload occurs.

```powershell
python tools/ci/run_integrated_qa.py --editor "C:\Program Files\Unity\Hub\Editor\6000.3.24f1\Editor\Unity.exe" --version 0.0.0-qa.1
```

The four stages run sequentially: repository integrity and Python tests; both licensed Unity suites; eight controlled balance scenarios; isolated Windows QA build and independent ZIP verification. A failed stage prevents later stages. A unique evidence directory under unity/Logs/integrated-qa/<head>/run-*/ holds each stage's logs, reports and package. The same clean HEAD is checked before and after every stage. The aggregate summary rechecks native NUnit counts and report hashes, balance JSON coverage/hashes, and the Windows report, ZIP identity and digest. Existing individual commands remain usable. Skipped tests remain visible in the counts and require human review (the opt-in export is verified separately). Local evidence is not authenticated and does not automatically satisfy hosted CI.

## Manual checklist for the exact QA package

- [ ] Extract independently verified ZIP, launch on Windows, verify startup and isolated sandbox save path; never import personal or Python legacy saves.
- [ ] Test all five hardware areas, boss telegraph dodge/hit agreement, purification, successful extraction with zero and two new learns, DB movement, and restart.
- [ ] Test four consecutive deaths in disposable slots, retry after simulated IO failure, receipt replay and backup recovery. Do not deliberately damage production saves. Test simultaneous-process protection separately; full locking remains pending.
- [ ] Verify input changes, settings rollback/restart, audio, Korean fonts, onboarding, small windows and high DPI, reduced motion and essential warnings.
- [ ] Collect repeated performance captures on target hardware, comparable workload and 8–12 minute mission duration evidence; review skipped tests and failures.
- [ ] Resolve all ten open decisions in RELEASE_GATES.md, review dependency redistribution notices and signing requirements, and obtain explicit release/main merge approval.

The aggregate automated status may pass, but release_status remains blocked regardless. A human must review the actual evidence and unresolved gates. No real runtime, build, license or manual QA was executed by adding this tool.
