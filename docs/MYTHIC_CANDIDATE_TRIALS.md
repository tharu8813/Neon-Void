# P8 신화 후보 독립 시험 (D-008)

모든 가설과 계수는 **[초안]**, 실제 신화 카드로 구현·승인된 것이 아니다. 기존 기획서 4종 중 영구 보상이나 사망을 건드리지 않고 검증할 수 있는 병렬 처리와 오버클럭 특이점을 먼저 선택했다. 2차에서 분기 컴파일러와 재부팅 프로토콜의 별도 시험 어댑터를 추가했다.

## 시험 조건

| 항목 | 기본 | 병렬 처리 | 오버클럭 특이점 |
|---|---|---|---|
| 시간 | 480틱 | 동일 | 동일 |
| AD | 시작값 | 동일 | 1.25배 |
| 공속 | 시작값 | 동일 | 기본 +1발/초 |
| 분기 | 없음 | 처음 120틱, 발리당 1개, 피해/효과 각각 0.5배 | 없음 |
| CPU 과열 | 원안 피해 | 동일 | 피해 1.5배 |

실제 `AreaBossBrain`, `BossCatalog.CoreWatcher`, `AreaHazard`, `AreaHazards.For(Cpu)`, `AutoAttacker`, `CombatProjectile`, `PluginProcDirector`를 사용한다. 충분히 높은 HP의 정지 보스와 고정 조준, 과열에 서 있는 플레이어를 사용하는 합성 전장이다. 정식 CPU 구역 전체 공략이나 실제 유저의 회피·생존율은 아니다. 보스 사망을 유도하지 않는다.

- 병렬 처리는 별도 물리 발사 위치에서 같은 플레이어 소유의 추가 탄환을 생성한다. 발리 이벤트에서 한 번만 생성하고 120틱 이후 생성 중지, 별도 CombatActor/재귀 발리/보상 부여 없음. 탄환 자체의 중복 적중 제한과 기존 폭발 발동 경로를 사용한다. 영수증/XP 중복 방지까지 검증한 것은 아니다.
- 오버클럭은 공격 수치와 과열의 피해값만 시험에서 조정한다. 실제 보스 패턴과 과열 반경·경고·발동·휴식은 그대로 유지한다. 무적이나 쿨타임 제거는 없다. 현재 공속 상한은 초안이다.
- 기준 대비 실제 보스 HP 감소, 플레이어 HP 감소, 발리 수, 분기 생성/적중, 보스 공격 해결 수, 과열 적중 수, 폭발 해결 수를 로그로 남긴다. 결과값은 실제 Unity 실행 전 확보되지 않았다.
- 두 신규 일반 PlayMode 테스트는 `BossFightPlayModeTests.ParallelCandidateAddsBoundedSecondOriginAgainstCpuBoss` 및 `OverclockCandidateTradesBossDamageForActualHazardDamage`이다. 라이선스가 있는 Unity에서 실행해야 한다. 자동 저장소 검사는 C# 컴파일 및 실측을 보장하지 않는다.

## 편입 전 게이트

실제 시험 결과, 적어도 두 지역/보스에서 회피를 포함한 플레이, 고밀도 연쇄와 추가 탄환의 비용, XP/영수증 중복 방지, 효과 종료/사망 처리, 최종 계수/레벨/등장 조건 승인. 그 전에는 `PluginCatalog.All()`, `PluginLoadout`, `RewardRollTable`, 저장 스키마 및 원본 Python은 변경하지 않는다. 이 시험은 실제 카드 획득·보상 UI·영구 저장·정식 발동 로직을 구현하지 않는다.

## 2차: 분기 컴파일러와 재부팅 프로토콜

| 후보 | 시험 가설 [초안] | 주요 검증 |
|---|---|---|
| 분기 컴파일러 | 최근 서로 다른 일반 효과 2개, 다음 시도에서 1회 소비, 피해 50% | 반복만으로 충전 불가, 재생 충전 금지, 내부 CD, FIFO 순서, 재진입 차단 |
| 재부팅 프로토콜 | 1회 가설, 치명상 시 1 HP 유지, 이후 120틱 공속 50% 감소 | 일반/보호막/무적 피해는 소비하지 않음, 사망·부활 이벤트 없음, 다음 치명상은 실제 사망 원장에 등록 |

분기 컴파일러는 G10/G17의 Rule과 Damage를 실제 ProcQueue/ProcChainGuard에서 실행한다. CPU 보스 배우에 피해 정의를 직접 적용하는 고정 대상 시험으로, 실제 PluginProcDirector의 연쇄 대상 선택/폭발 범위/추가 반응 재실행은 아니다. 합성 틱으로 제어한다. 첫 재생이 내부 CD에 막히면 나머지를 실행하지 않고 소비한다. 재생 경로의 compiler 재호출 요청을 차단한다.

재부팅은 고정 유한 true 피해, 만료 없는 사전 보호막, 저체력 보너스 없는 공격자에 한정한다. 실제 CombatActor.ReceiveDamage 직전 단발성 차폐로 죽지 않도록 하며 Revive 호출은 없다. 보호 타격 후 기존 상태이상의 실제 틱 만료를 검사한다. 한 번 소비한 객체의 다음 치명상이 RunDeathDirector의 AwaitingCommit으로 진행되는지 검사한다. 실제 저장 서비스 없는 상태만 사용하며 복제 잔량이나 최종 파기를 변경하지 않는다. 일반 AD/AP/치명타/만료 보호막/복합 타격/DoT 통합 및 run별 초기화는 정식 설계 승인 후 필요하다.

신규 일반 PlayMode 3개: CompilerCandidateReplaysDistinctEffectsInOrderWithoutRearming, CompilerCandidateNeedsTwoDistinctOrdinaryResolutions, RebootCandidateProtectsOneLethalHitBeforeDeathRegistration. 4종 독립 시험 코드 작성, 실제 Unity 실행과 승인 전. 정식 카드 로직/보상/저장/복제 수치 변경 없음.

## 3차: 5개 지역 및 복합 후보

- CPU 코어 워처, GPU 렌더 옵저버, RAM 메모리 리치, SSD 스트림 인터셉터, HDD 섹터 콜로서스와 각각의 실제 지역 함정을 같은 480틱 시험에 사용한다. 병렬 처리와 오버클럭을 동시에 적용하고 G06/G10/G12/G17/R06을 현재 최대 레벨까지 부여한다. G10을 위한 별도 정지 표적 1명, 고정 조준, 높은 시험 HP, 함정 위치 1곳(RAM 재배열 제외)으로 위험/공격의 상호작용을 분리한다.
- 실제 기본 발리 이벤트 간격 및 공속 상한, 120틱 분기 기한과 발리당 분기 수, 기존 실제 연쇄/폭발 발동 및 내부 CD 차단, 매 프레임 유한 HP 및 큐 예산을 검사한다. G13/전설 변환을 제외하여 발리와 연사 이벤트 혼합을 방지한다.
- GPU에서 같은 시험 전장에 컴파일러와 재부팅 어댑터도 순차 적용한다. 병렬+오버클럭은 실제 전투 중 동시 적용하나, 나머지 둘은 그 전투 종료 후 별도 큐/고정 true 피해로 적용한다. 관측한 실제 발동 카운터에서 순서를 추정하지 않고 별도 합성 순서와 CD를 사용한다. 따라서 4종의 실시간 통합이나 실제 보상/XP/사망 커밋 보증이 아니다.
- 신규 PlayMode 2개: CombinedCandidatesWithMaxLevelCardsAcrossFiveRegionalBosses, AllFourCandidateAdaptersCanBeExercisedInOneGpuArena. 전체 정식 27종과의 조합, 지역 전체 공략, 회피 및 RAM 위치 이동, 컴파일러의 실제 공간 효과, 재부팅 일반 피해 연결은 후속 검증. Unity 라이선스/실측 및 D-008 승인 필요. 정식 카탈로그/저장 규칙 변경 없음.
