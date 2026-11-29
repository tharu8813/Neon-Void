# Windows QA build (P9)

Internal test package only. It is not a public release, does not imply redistribution approval, and does not prove gameplay. Windows 64-bit is the temporary D-014 target.

## Build on a licensed Windows PC

Install the exact Unity editor in ProjectVersion.txt and Windows Build Support through Unity Hub; activate it normally. Install Python 3 and Git. Check out the reviewed commit with a clean working tree. From the repository root:

```powershell
python tools/ci/build_windows_qa.py --editor "C:\Program Files\Unity\Hub\Editor\6000.3.24f1\Editor\Unity.exe" --version 0.0.0-qa.1
```

The default version is 0.0.0-qa, not a release version. A disposable Git archive of only unity/, the third-party inventory and release gates is used. URP and the generated gameplay loop scene are created there, not in the original working tree. Windows x64, strict build options, explicit loop startup scene, zero build errors and matching editor version/commit are required. The QA player uses a separate company/product identity (NeonVoidQA/NeonVoid-QA) and sandbox saves. The existing automatic successor policy and all game rules are unchanged. Do not copy personal or legacy saves into that directory.

Output: unity/Builds/WindowsQA/<head>/build-*/. Contains player/, build-report.json, unity.log, summary.json, a QA ZIP and its .sha256 file on success. The ZIP includes the full player layout, build report, QA instructions, source inventory, release gates and per-file manifest (the manifest does not hash itself). It excludes raw Editor logs and original project data. Extract the entire archive before opening the executable; verify SHA-256 first. No installer, signing, automatic GitHub release, license activation or publishing. ZIP order/metadata are stable but Unity player output is not claimed bit-reproducible.

The validator checks required files, nonempty data, x64 PE headers, expected scene/identity/version, native BuildReport success and zero errors. It is not a substitute for binary malware review, dependency auditing, signing or an actual launch. Run the existing licensed EditMode/PlayMode verifier separately and collect Windows play evidence as listed in RELEASE_GATES.md. The supplied inventory is a review input, not a third-party license grant. Do not distribute until review and approval.

Python CI exercises synthetic binary headers and manifest/hash logic only. The real build requires Unity and the Windows module and has not yet been executed for this change.

## Performance capture

After extracting a successful QA ZIP, run `NeonVoid-QA.exe --nv-performance` to collect a local 60-second capture after warm-up. See [performance capture](WINDOWS_PERFORMANCE_QA.md). No public telemetry or minimum specification claim.

## Independent package verification (no Unity required)

Before extracting a QA package, run the following using the expected full Git commit, version, Unity editor version and SHA-256 from separately retained build evidence (not values copied from an untrusted archive):

```powershell
python tools/ci/verify_windows_qa.py <QA.zip> --head <full-commit> --version 0.0.0-qa.1 --unity-version 6000.3.24f1 --sha256 <64-hex-digest>
```

The builder now also invokes this content validator before publishing its temporary ZIP. It checks Windows-safe names, case collisions, file/directory collisions, regular unencrypted entries, required player/metadata, build report identity, exact manifest coverage, streamed sizes/SHA-256 and x64 PE signatures. CRC is checked by ZIP reads. No extraction or executable launch. The outer digest is independently supplied; a manifest and digest produced by an untrusted party are not authenticity or safety guarantees. Keep the package internal until rights and release decisions are reviewed. Actual Windows build and gameplay evidence are still required.
