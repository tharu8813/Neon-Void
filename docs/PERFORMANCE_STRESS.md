# Neon Void 전투 성능 스트레스 테스트

## 실행 전

- Unity 6000.3.24f1, 활성화된 라이선스, 현재 PR 브랜치의 깨끗한 체크아웃.
- 다른 Unity 프로세스와 불필요한 부하를 종료한다. 테스트는 실제 저장 슬롯을 사용하지 않는다.
- 일반 PlayMode에는 12명 스모크와 백분위 계산 회귀가 포함된다. 100/500/1000명 측정은 명시적 환경 변수 없이는 Ignore된다.

## Windows PowerShell 예시

```powershell
git rev-parse HEAD
$env:NEON_VOID_STRESS = "1"
$env:NEON_VOID_STRESS_OUTPUT = Join-Path (Get-Location) "unity/Logs/stress"
New-Item -ItemType Directory -Force $env:NEON_VOID_STRESS_OUTPUT | Out-Null
$editor = "C:\Program Files\Unity\Hub\Editor\6000.3.24f1\Editor\Unity.exe"
& $editor -batchmode -projectPath (Join-Path (Get-Location) "unity") `
  -runTests -testPlatform PlayMode `
  -testFilter "NeonVoid.Tests.PlayModeTests.CombatStressTests.LargeCombatStressReport" `
  -testResults (Join-Path $env:NEON_VOID_STRESS_OUTPUT "results.xml") `
  -logFile (Join-Path $env:NEON_VOID_STRESS_OUTPUT "unity.log")
Remove-Item Env:NEON_VOID_STRESS
Remove-Item Env:NEON_VOID_STRESS_OUTPUT
```

Unity Test Framework가 종료를 관리하므로 -quit을 붙이지 않는다. 실제 그래픽 장치가 필요한 측정에서 -nographics를 사용하지 않는다. Windows PowerShell 환경에서는 Unity 프로세스가 끝난 뒤 results.xml, unity.log, 세 JSON을 확인한다. Test Runner GUI로 실행할 때도 환경 변수를 설정한 프로세스에서 Unity를 시작하고 해당 테스트를 선택한다.

## 측정 설계

| 적 | 주입 탄환/프레임 | 워밍업 프레임 | 측정 프레임 |
|---:|---:|---:|---:|
| 100 | 1 | 120 | 300 |
| 500 | 5 | 120 | 300 |
| 1000 | 10 | 120 | 300 |

4개 AI 아키타입을 균등하게 배치하고 테스트 전용 HP로 생존 부하를 유지한다. 실제 AI가 쏘는 탄환에 별도 풀 주입을 더한다. 절반은 전장 충돌, 절반은 비어 있는 높이에서 수명 만료를 유도한다. 로직 프레임은 PrototypeArena의 고정 60Hz 캡처를 사용한다. VSync와 FPS 제한은 시험 중만 끄고 복원한다. 카메라와 조명이 있는 합성 전장이며 정식 씬, HUD, 보스, 실제 게임 전체를 대표하지 않는다.

## 증거 해석

- wallFps는 Stopwatch 경과 시간에 근거한 **PlayMode 테스트 처리량**이다. 실제 출시 빌드 FPS 또는 실시간 시뮬레이션의 catch-up 성능이 아니다.
- mean/p50/p95/p99/maxFrameMs는 동일 측정 프레임의 벽시계 시간(ms). 테스트 코드, 에디터, 측정 오버헤드도 포함된다.
- CPU/GPU frame timing은 Unity FrameTimingManager가 양수의 표본을 제공할 때만 기록한다. 반복/지연된 엔진 표본일 수 있다. 지원 여부 false인 수치 0은 측정값으로 해석하지 않는다.
- GC Allocated In Frame은 ProfilerRecorder의 사용 가능 표본만 평균한다. GC 세대별 수집 횟수, Mono 사용 메모리 및 Unity 추적 할당 메모리를 함께 기록한다. 전체 프로세스 RSS/VRAM 사용량과는 다르다.
- 재사용률 = 측정 구간 재사용 대여 / (신규 생성 + 재사용 대여). 워밍업 대여 제외. retainedShots는 마지막 유휴 보관량.
- 각 JSON의 생존 수, tick 수 및 droppedTicks를 함께 확인한다. 고정 delta에서 droppedTicks=0이어도 실시간 성능 목표 충족을 의미하지 않는다.

## 후속 검증

동일 SHA, 장치, Unity 버전 및 그래픽 설정에서 3회 이상 실행하고 원시 JSON을 보존한다. 정식 Windows Development/Release 빌드의 실시간 프레임, CPU/GPU 병목, GC 및 VRAM은 별도 프로파일링한다. 프레임 목표 및 허용 한계는 측정 근거와 D-011/D-014 승인 이후 확정한다.

### Repeated world lifecycle regression (G7)
The ordinary PlayMode suite includes `HubPlayModeTests.RepeatedAreaFailureAndRetryRetiresEffectsAndReusesPools`: four actual generated-area failure/return/retry cycles, 24 ordinary shots and four boomerangs/fields/laser visuals per cycle, plus a queued on-hit proc. It asserts stable receiver/registry baselines and pool object counts after each return. It is intentionally a short structural regression, not a long-duration memory profile or a substitute for the opt-in 100/500/1000-enemy stress reports. Native results for this candidate are pending.
