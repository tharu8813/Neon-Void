# P7 밸런싱 분석 도구

기존 초안 수치를 변경하지 않고 비교용 CSV를 출력한다. Unity Editor 메뉴 **Neon Void > QA > Export Balance Report**, 또는 활성화된 Unity Editor에서 프로젝트를 열고 다음 배치 실행:

```powershell
$editor = "C:\Program Files\Unity\Hub\Editor\6000.3.24f1\Editor\Unity.exe"
& $editor -batchmode -quit -projectPath (Join-Path (Get-Location) "unity") -executeMethod NeonVoid.EditorTools.BalanceReportExporter.Export -logFile (Join-Path (Get-Location) "unity/Logs/balance-export.log")
```

기본 출력은 `unity/Logs/balance/`. 환경 변수 `NEON_VOID_BALANCE_OUTPUT`으로 변경 가능. 실제 저장 및 게임 데이터는 쓰지 않는다.

| 파일 | 내용 |
|---|---|
| dps.csv | 기본 공격 기대 피해, 실제 틱 반올림, DPS, 연속 근사 TTK |
| boss-patterns.csv | 5개 보스의 패턴별 경고/회복 틱 및 기본 백신 대상 피해 |
| area-scenarios.csv | 5개 하드웨어 × 3개 고정 seed × 5개 진행도 × 6개 빌드 |
| reward-economy.csv | 20개 시드 × 2개 선택 정책 × 5개 진행도 (생성 실패 제외), 누적 의뢰 XP/보상/리롤/플러그인 성장 |
| growth.csv | 1~5구역 명목 의뢰 XP와 성공 철수 시 영구 XP/레벨/포인트 |
| reward-weights.csv | 승인된 D-006 가중치의 정규화 비율 |
| reward-screens.csv | 실제 RewardRoller 1만 화면씩, 희귀도/폴백/천장 포함 가뭄 |
| assumptions.txt | 가정과 구역 생성 실패 기록 |

### 가정 및 한계

- 기본 백신, 기본 AD 1계수 및 초당 2발, 현재 초안 공격속도 상한을 사용한다. 10회 AD/발사속도 투자와 5+5, G04/G06 레벨 1/3의 고정 패시브 비교만 포함한다. 플러그인 조합 전체의 실전 DPS가 아니다. 스킬/발동형 플러그인/연쇄/광역/치명타 분산/보호막/재생/실제 명중률은 제외.
- 구역은 3목표·기본 크기·적 비율의 실제 생성 결과에서 적 유형·정예·목표를 센다. 실제 생성 적·정예와 하드웨어/진행도별 보스 수치, 기본 장치 체력을 사용한다. 씬 오버라이드나 변이 적용은 제외한다. 모든 적을 한 번씩 순차 처치하는 연속 DPS 근사이므로 실제 전투 시뮬레이션이 아니다.
- 이동/회피/진행 간격에 대한 비교용 시나리오: 공격 가동률 80%와 부가 90초, 또는 50%와 부가 180초. 별도 목표 점유와 보스 등장 시간 포함. 480~720초 범위 판정은 **가정한 모델**에 한한다. 정식 플레이 시간 목표 달성을 선언하지 않는다.
- 성장 XP는 명목 예산(구역 전체)과 구역당 3개 목표의 성공 철수 가정이다. 실제 적별 반올림 및 목표 수, 사망 정산, 이전 영구 XP는 제외.
- 보상 분석은 3난이도 × 3정화 단계 × 4행운 값에서 고정 조건으로 1만 화면을 연속 추첨한다. 소유 제외 및 리롤은 적용하지 않는다. 완료 가뭄과 끝에 남은 미완료 가뭄을 별도 기록한다. 가중치 자체는 실제 표시 확률이 아니다.
- `-1` TTK는 해당 모델에서 처치 불가를 의미한다. 모든 값은 실제 Unity 실행 후에만 측정 또는 생성된다. CPU/GPU 실측 및 실제 플레이 로그는 별도 확보해야 한다.

## P7 복합 효과 분석 2차

기존 메뉴가 다음 CSV도 출력한다.

| 파일 | 내용 |
|---|---|
| plugin-effects.csv | 전체 카탈로그의 레벨별 실제 설정, 발동 조건, 단일 유효 대상 피해, 발사/상태/보호막 데이터 |
| plugin-pairs.csv | 서로 다른 레벨 1 카드 쌍의 고정 패시브 기본탄 DPS 및 추가 발사 정보 |
| skills.csv | 실제 스킬 에셋의 단일 대상 전 이벤트 피해, 회복/보호막, 쿨다운 및 마나 제한 |
| skill-sets.csv | 서로 다른 3스킬 조합의 공유 마나 수요 및 지속 평균 효과 |
| sustain.csv | 가정상 흡혈/모든 피해 흡혈 각 10%, 실제 체력/보호막 정책 적용 비교 |

- 카드 쌍의 DPS는 고정 패시브 및 일반 주탄만 계산한다. 변환이 있으면 빈칸, 랜덤/조건부/성장/발동은 별도 표시 또는 원시 설정으로 남긴다. 추가탄의 적중 효과 배율은 기본 피해 배율이 아니다. 연쇄/폭발은 유효 대상 1명당 피해만 제공하며 발동 빈도나 적 수를 임의로 확정하지 않는다. G09의 체력 비례 보호막은 authored_amount가 0이어도 실전에서 0이라는 의미가 아니다.
- 스킬 프로필은 기본 및 AP/스킬 가속/마나 재생 각 10회 투자 예시. 범위와 장판은 한 대상이 모든 피해 이벤트에 노출된 가정이다. 공유 마나 비율은 regen / 전체 쿨다운 기준 수요를 최대 1로 제한한 평균 모델이며 캐스팅 순서, 초기 마나 소진, 상태이상, 적중 여부, 과회복/보호막 흡수율을 시뮬레이션하지 않는다. 회복과 보호막은 DPS에 합산하지 않는다.
- 흡혈 비교는 실제 LifestealMath 및 현재 정책을 사용하되 저체력 피해 증폭과 실제 회복 가능 체력은 제외한다. 광역+지속 효율을 한 번만 적용한다. 모든 결과는 Unity 실행 후 생성되며 기존 플레이 규칙과 밸런스 수치는 유지한다.

## P7 실제 전투 기반 비교 (3차)

PlayMode 테스트 `CombatBalanceTrialTests`의 소규모 기본 공격 및 스킬/발동 검증은 일반 테스트에 포함된다. 긴 보고서만 명시적으로 활성화한다.

```powershell
$env:NEON_VOID_BALANCE_TRIAL = "1"
$env:NEON_VOID_BALANCE_OUTPUT = Join-Path (Get-Location) "unity/Logs/balance-trials"
New-Item -ItemType Directory -Force $env:NEON_VOID_BALANCE_OUTPUT | Out-Null
$editor = "C:\Program Files\Unity\Hub\Editor\6000.3.24f1\Editor\Unity.exe"
& $editor -batchmode -projectPath (Join-Path (Get-Location) "unity") `
  -runTests -testPlatform PlayMode `
  -testFilter "NeonVoid.Tests.PlayModeTests.CombatBalanceTrialTests.ExportControlledCombatTrials" `
  -testResults (Join-Path $env:NEON_VOID_BALANCE_OUTPUT "results.xml") `
  -logFile (Join-Path $env:NEON_VOID_BALANCE_OUTPUT "unity.log")
Remove-Item Env:NEON_VOID_BALANCE_TRIAL
Remove-Item Env:NEON_VOID_BALANCE_OUTPUT
```

기존 6개와 극한 조합 2개(아래 4차), 총 8개 시나리오를 각각 1800 프레임 동안 실행하여 trial-*.json을 출력한다. 실제 CombatActor, AutoAttacker, PlayerSkillCaster, PluginProcDirector, 물리 및 풀을 사용한다. 초기 자동 부여 카드는 비우고 지정된 카드만 부여한다. 정지 표적 3명, 고정 60Hz delta, 기본 +Z 조준이며 대부분 체력 100000으로 유지한다. 유한 체력 시나리오만 중앙 표적 120 HP로 첫 처치 시간을 관찰한다. 스킬 시나리오에는 명시적 시험용 스킬 3개, 30프레임마다 시도, 60프레임마다 12의 고정 받는 피해를 적용한다. 실제 에셋/적 AI/보스/플레이어 조작은 재현하지 않는다. 난수/물리 결과가 매 반복에서 완전히 동일하다고 주장하지 않는다.

- 실제 체력 감소량(DamageTaken), HitLanded 분류 및 플러그인별 resolved 카운터를 분리한다. Skill origin에는 발동형 플러그인 피해도 포함된다. HitLanded 합계와 DamageTaken 합계를 더하지 않는다.
- 설정된 발사 간격과 실제 ShotFired 이벤트 간격(최소/최대)을 기록한다. ShotFired는 주탄 발리와 연사 이벤트이며 탄환 개수는 아니다. 3차에서 의심한 카운트다운 경계는 5차에서 수정했으며, 기본 조합은 설정 간격과 관측 최소/최대 간격이 정확히 일치하는지 검사한다.
- 명목 기본탄 기대 피해/DPS는 시작 스탯 기준이며 추가탄, 변환, 이동, 비적중, 스킬, 발동 피해를 포함하지 않는다. 실측 DPS는 모든 시험 표적의 실제 체력 감소 합계/실제 틱 시간이다.
- 시전 성공/거부, 실제 소비 마나, 최저/최종 마나, 받은 피해, 최종 체력, 최대 보호막 잔량 및 피해 결과에서 계산된 흡혈량을 기록한다. 흡혈량은 실제 회복량이 아니며 과회복이 있을 수 있다. 처치하지 못하면 killTick=-1. 보호막 생성/흡수 누계가 아니라 관측 최대 잔량이다.
- 실제 Unity 실행 전 결과값을 확정하거나 밸런스 수치를 변경하지 않는다.

## P7 극한 조합 검증 (4차)

- 일반 PlayMode에 720프레임 스모크 2개를 추가한다. 기존 opt-in 내보내기에 동일 조합의 1800프레임 보고서 2개를 추가한다. `max_chain_shield`는 연쇄/폭발/부식/공속/실행 차폐/주기 차폐, `all_max`는 승인된 카탈로그 전체 27종을 사용한다. 랜덤 레어 추가 지급 카드는 마지막에 부여한다.
- 실제 중복 획득으로 카드별 현재 정의상 최대 레벨까지 올리고, 추가 획득 거절과 보유 수를 검증한다. 초안 레벨/공속 상한을 확정하는 작업은 아니다. 기본 공격속도 보너스 +1000, 적중 흡혈 및 모든 피해 흡혈 각각 250%는 의도적으로 과도한 시험값이며 실제 게임 설정에 적용하지 않는다.
- 매 프레임 HP/마나 상하한, 유한한 피해/회복/보호막 값, 보호막 레이어 합계와 공격 간격 상한을 검사한다. 순수 일반 발리 조합에서만 실제 발사 간격 하한을 비교한다(전체 조합에는 연사/변환이 포함됨). 연쇄/폭발 발동 및 내부 CD 차단이 관측되어야 하며, proc drain 자원 초과 오류는 Unity 일반 테스트에서 실패로 취급한다.
- JSON schema 2: extremeFixture, ownedCards, peakShieldLayers, minimumObservedInterval 추가. 기존 6개 시나리오의 시험 스탯과 카드 레벨은 유지한다. 해체 등 공격자 없는 상태이상 피해는 DamageTaken에만 기록될 수 있으므로 전체 조합에서 HitLanded 합계가 실제 체력 감소를 초과하지 않는지 검사한다. 정지 표적 시험으로 모든 이동/처치/보상 트리거 발동을 보장하지 않는다. Unity 미실행, 실측 결과 없음. 수치 조정 및 병합은 보류한다.

## P7 공격 판정 수정 (5차)

- 기본 공격과 연사 카운트다운에서 0이 되는 틱에 바로 발사 가능하도록 변경한다. 설정 30틱은 실제 30틱, 상한의 6틱은 6틱, 연사 3틱은 3틱이 목표다. 기존에는 각각 31/7/4틱이었다(코드상 계산).
- 정지 중에는 두 카운트다운 모두 계속 멈춘다. 기능고장으로 실패한 공격은 시도 당시 간격을 소비한다. 부메랑은 귀환과 간격 만료를 모두 만족해야 다음 기본 발리가 가능하며, 이미 얻은 연사는 별도다. 진행 중 쿨다운을 버프 변경 시 재산정하거나 연사 사이 빈 큐의 정책을 바꾸지 않는다.
- 극소 양수 공격속도에서 정수 변환 전 최대 간격을 제한해 오버플로가 1틱 공격으로 바뀌지 않게 한다. 상한/기본 공격속도/연사 설정값과 저장 규칙은 유지한다.
- PlayMode 정확 간격 5개 및 기존 기본 밸런스 스모크 강화, EditMode 극소 속도 3개 케이스 추가. 실제 Unity 실행 및 밸런스 재측정은 아직 필요하다.

## P7 실측 증거 수집 및 결과 검증 (6차)

활성화된 Windows Unity Hub 환경에서 에디터의 실제 설치 경로를 지정한다. 프로젝트는 닫고 clean checkout에서 실행한다.

```powershell
python tools/ci/run_balance_trials.py --editor "C:\Program Files\Unity\Hub\Editor\6000.3.24f1\Editor\Unity.exe"
```

- 매번 새로운 `unity/Logs/balance-verification/<head>/run-*/`에 native XML, Unity 로그, 8개 JSON, 비교 CSV와 SHA-256 해시를 담은 summary.json을 기록한다. 종료 코드, opt-in 테스트의 실제 Passed, 전체 JSON 검증, 프로젝트 버전, 동일 clean HEAD를 확인해야 성공한다. 라이선스 자동 활성화/저장 경로 변경은 하지 않는다.
- 이미 확보한 결과는 `python tools/ci/verify_balance_trials.py <directory> --native-report <results.xml> --unity-version 6000.3.24f1 --output <new-comparison.csv>`로 독립 검증할 수 있다. 파일 집합·카드 및 레벨·유한값·카운터·발사 간격·피해 집계·DPS·스킬 시도·스트레스 발동을 검증한다. 1800프레임에 실제 1800±1틱을 요구한다. 현재 schema 2와 현재 초안 레벨 3을 대상으로 한다.
- 비교 CSV는 관측 DPS, 발사/스킬/마나/처치/차폐/흡혈 요청량을 분리한다. 시험 스탯·표적이 다른 행 사이 우열을 단정하지 않는다. 독립 검증은 파일의 내부 일관성만 확인하며 파일의 진위/동일 커밋을 독립적으로 증명하지 않는다. 로컬 실행 요약도 전체 EditMode/PlayMode 및 Windows 플레이 검증을 대체하지 않는다.
- 자동 Python CI에서 합성 데이터만으로 검사기의 정상·누락·skip·오류 사례를 검증한다. 실제 Unity 결과나 8~12분 플레이 실측, 밸런스 수치 변경은 아직 없다. P8의 신화 편입·영구 소유권 및 중단 정책은 승인 전 변경하지 않는다.

## H5 의뢰 보상 경제 비교 (미실행 분석 모델)

GDD v1의 8~12분은 **하드웨어당** 목표이며, 전체 다섯 구역은 40~60분이다. area-scenarios.csv의 범위 판정은 전투·가동률·부가 시간 가정에 한한다. 실제 플레이 검증이 아니다.

reward-economy.csv는 20개 독립 시드에서 하드웨어 순서를 순환하고, 각 시드의 동일한 생성 레이아웃과 보상 시드를 두 정책으로 재생한다. 각 5개 구역의 3목표/기본 크기·적 비율, 보통 난이도·외부 행운 0, 생성 리스트 순서 처치 → 보급/정예 이벤트 → 목표 → 보스 → 정화를 가정한다. 첫 후보 선택/리롤 없음과 최고 등급 선택/상위 등급 미등장 시 화면당 1회 리롤/보급 리롤 획득 정책을 비교한다. 이 비교는 세 선택의 결합 효과이며 리롤 단독 인과 효과는 아니다. 실제 RewardSession, RewardRoller, PluginLoadout, MissionRunState와 구역별 이벤트/반올림 XP를 사용한다. 초기 상위 등급 화면 수는 리롤 전 기준이며, 선택 등급·빈 화면·보유 수·총 플러그인 레벨·지급/잔여 리롤은 구분한다. 각 행은 누적값이다. 죽음·실패·전투 시간·학습 소지·스킬 교체·환경 변이·실제 플레이어 선택은 제외하며, 생성 실패는 assumptions.txt에 기록한다. 최대 40개 모델 의뢰/200개 행은 Unity Editor 실행 전에는 결과가 아니다.

## H5 난이도와 초반 XP 비교

난이도는 기존 보상 조건에 이미 사용되었지만 생성 적/보스 능력치에는 반영되지 않았다. D-011 및 docs/01의 실제 HP/피해 배율은 미확정이므로 쉬움 적 HP/AD 85%/85%, 어려움 112%/110%, 보통 100%/100%, 생성 보스 HP 쉬움 90%/어려움 110%만 초안으로 적용한다. 기존 진행도·정예·변이 보정에 곱하며, 보스 방어/패턴 피해/경고, 적 공격 간격, 목표/지형/XP/보상 확률은 변경하지 않는다. 보스 프리팹 오버라이드는 기존대로 유지한다. `difficulty-profiles.csv`는 3난이도·5진행도·하드웨어/역할별 일반/정예 및 일반 적 최대 변이 비교, `onboarding-xp.csv`는 첫 구역 생성 리스트 순서의 첫 레벨 도달 처치 수와 목표만으로 달성 가능 여부를 기록한다. 실제 동선·플레이 시간이나 피해량 측정은 아니며 기존 분석의 보통 기준은 유지한다.
