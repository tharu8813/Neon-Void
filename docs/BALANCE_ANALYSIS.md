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
| area-scenarios.csv | 5개 하드웨어 × 3개 고정 seed × 6개 빌드 |
| growth.csv | 1~5구역 명목 의뢰 XP와 성공 철수 시 영구 XP/레벨/포인트 |
| reward-weights.csv | 승인된 D-006 가중치의 정규화 비율 |
| reward-screens.csv | 실제 RewardRoller 1만 화면씩, 희귀도/폴백/천장 포함 가뭄 |
| assumptions.txt | 가정과 구역 생성 실패 기록 |

### 가정 및 한계

- 기본 백신, 기본 AD 1계수 및 초당 2발, 현재 초안 공격속도 상한을 사용한다. 10회 AD/발사속도 투자와 5+5, G04/G06 레벨 1/3의 고정 패시브 비교만 포함한다. 플러그인 조합 전체의 실전 DPS가 아니다. 스킬/발동형 플러그인/연쇄/광역/치명타 분산/보호막/재생/실제 명중률은 제외.
- 구역은 3목표·기본 크기·적 비율의 실제 생성 결과에서 적 유형·정예·목표를 센다. 공유 기본 보스/장치 체력 및 정예 2.5배(씬 기본값)를 사용한다. 씬 오버라이드나 변이 적용은 제외한다. 모든 적을 한 번씩 순차 처치하는 연속 DPS 근사이므로 실제 전투 시뮬레이션이 아니다.
- 이동/회피/진행 간격에 대한 비교용 시나리오: 공격 가동률 80%와 부가 90초, 또는 50%와 부가 180초. 별도 목표 점유와 보스 등장 시간 포함. 480~720초 범위 판정은 **가정한 모델**에 한한다. 정식 플레이 시간 목표 달성을 선언하지 않는다.
- 성장 XP는 명목 예산(구역 전체)과 구역당 3개 목표의 성공 철수 가정이다. 실제 적별 반올림 및 목표 수, 사망 정산, 이전 영구 XP는 제외.
- 보상 분석은 3난이도 × 3정화 단계 × 4행운 값에서 고정 조건으로 1만 화면을 연속 추첨한다. 소유 제외 및 리롤은 적용하지 않는다. 완료 가뭄과 끝에 남은 미완료 가뭄을 별도 기록한다. 가중치 자체는 실제 표시 확률이 아니다.
- `-1` TTK는 해당 모델에서 처치 불가를 의미한다. 모든 값은 실제 Unity 실행 후에만 측정 또는 생성된다. CPU/GPU 실측 및 실제 플레이 로그는 별도 확보해야 한다.
