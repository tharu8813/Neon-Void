# NEON VOID · Unity Rework

**새 프로젝트 선언 (2026-11-20):** 과거 Godot 프로젝트는 폐기되었고, 여기에는 존재하지 않습니다. `unity/`는 Unity 6.3 LTS 기반의 **신규 개발 출발점**, `python/`은 **절대 수정·삭제하지 않는 레퍼런스 게임**입니다. 현재 위치와 다음 작업은 [`docs/ROADMAP.md`](docs/ROADMAP.md)에 있습니다. 타이틀(`Title`) 씬에서 시작해 세이브 파일을 고르면 루프 씬으로 들어갑니다.

## 60초 온보딩

1. Unity Hub에서 **Unity 6.3 LTS (권장 프로젝트 에디터: `6000.3.24f1`)**와 Windows Build Support를 설치.
2. 이 저장소의 **`unity/` 폴더**를 Unity Hub에서 프로젝트로 추가해 엽니다. 저장소 루트가 아닌 `unity/`를 선택하세요.
3. 최초 패키지 임포트 완료 후 `Tools > Neon Void > Generate Prototype Scene` 선택. 생성되는 씬 `Assets/_NeonVoid/Scenes/Prototype_Bootstrap.unity`를 엽니다.
4. Play로 임시 그레이박스 이동·카메라 테스트를 확인합니다. **실제 게임 완성이나 Unity 기기 검수 완료를 뜻하지 않습니다.**
5. Claude Code를 **저장소 루트**에서 실행하고 `CLAUDE.md` → `docs/00_MASTER_GDD.md` → `docs/ROADMAP.md` 순서로 읽게 하세요.

> Unity Editor는 이 결과물을 만든 환경에서 실행할 수 없어, 에디터 컴파일·씬 생성·실기기 플레이는 미검증입니다. 첫 작업은 반드시 패키지 복원, 컴파일, EditMode/PlayMode 검증을 수행해야 합니다.

## 꼭 읽을 문서

| 문서 | 역할 |
|---|---|
| [`CLAUDE.md`](CLAUDE.md) | 클로드 코드용 작업 헌장·금지사항·완료 조건 |
| [`docs/00_MASTER_GDD.md`](docs/00_MASTER_GDD.md) | **Unity 신작의 최우선 게임 기획 명세** |
| [`docs/01_WORLD_AND_CONTENT.md`](docs/01_WORLD_AND_CONTENT.md) | 5개 하드웨어·적·보스·목표·맵 설계 |
| [`docs/02_COMBAT_AND_STATS.md`](docs/02_COMBAT_AND_STATS.md) | 60Hz 전투·능력치·연쇄·상태이상 계약 |
| [`docs/03_PLUGINS_AND_SKILLS.md`](docs/03_PLUGINS_AND_SKILLS.md) | 기존 27종+신화 초안·액티브 스킬·카드 추첨 |
| [`docs/04_PROGRESSION_AND_SAVE.md`](docs/04_PROGRESSION_AND_SAVE.md) | 복제 3회·4번째 사망·DB·영수증·저장 트랜잭션 |
| [`docs/05_UI_VISUAL_AUDIO.md`](docs/05_UI_VISUAL_AUDIO.md) | UI/UX·연출·아트/사운드 지침 |
| [`docs/06_UNITY_ARCHITECTURE.md`](docs/06_UNITY_ARCHITECTURE.md) | Unity 기술 선택·모듈/폴더 경계·패키지 |
| [`docs/ROADMAP.md`](docs/ROADMAP.md) | **현재 위치와 다음 마일스톤** (빠진 기능·리워크·결정 대기) |
| [`docs/07_ROADMAP_QA.md`](docs/07_ROADMAP_QA.md) | 단계(P0~P9) 게이트와 구현·검증 기록 |
| [`docs/08_DECISIONS_AND_CONFLICTS.md`](docs/08_DECISIONS_AND_CONFLICTS.md) | 확정·초안·미확정, 이전 기획과의 충돌 관리 |
| [`docs/09_EXTERNAL_ASSETS.md`](docs/09_EXTERNAL_ASSETS.md) | **외부 에셋·라이브러리 사용 허용 정책**, 검증·라이선스 |
| [`docs/NEON_VOID_GDD_V1.md`](docs/NEON_VOID_GDD_V1.md) | 역사적 원문 보관. **새 명세와 충돌하면 00~10 우선** |

## 핵심 규칙 요약

3D **수직 탑다운** + 60Hz 규칙 업데이트, 이동방향 Space 대시, 자동사격/마우스 조준, 별도 액티브 스킬 3칸, 5개 하드웨어(CPU·GPU·RAM·SSD·HDD) 자유 순서, 매 의뢰 Lv.1 리셋, 백신 장기 성장, 복제 가능 3회 이후 4번째 사망에서 해당 백신 영구 파기, 정화 1개 후 철수 허용, 출전 플러그인 사망 시 소실, 보관 DB는 복제 사망에 안전.

게임의 목표 분량은 **하드웨어 1개당 평균 8~12분**이며, 전체 5개 정화는 약 40~60분을 목표로 하는 **기획상 추산**입니다. 아직 플레이 테스트로 검증되지 않았습니다.

## 저장 및 안전

Python 레거시 다섯 JSON(`save.json`, `settings.json`, `profile.json`, `antivirus_db.json`, `os_checkpoint.json`)과 기존 소스는 읽기 전용 참고입니다. Unity 신규 저장은 **전혀 다른 별도 경로와 스키마**를 쓰며 자동 가져오기·덮어쓰기·삭제·초기화 금지. 사용자 명시 승인 없는 이전 데이터 변환도 금지합니다. 테스트는 오직 합성 데이터를 임시 경로에서 실행합니다.

## 개발 진행 현황

- [x] 대화 기록과 기존 GDD의 요구사항 재정리 / 충돌 사항 기록
- [x] 신규 Unity 프로젝트 파일 및 임시 C# 그레이박스 생성 코드 배치
- [x] Unity 6.3 패키지 복원·컴파일·씬 생성 실검증 (P0-01)
- [x] 결정적 60Hz 이동·대시·조준·카메라 (P0-02)
- [x] 피해·흡혈·상태이상·프록 큐·스킬 규칙과 전투 연결 (P1)
- [x] 적 AI 추격·정지/속박/구속 준수·공유 피해 진입점 공격 (P2-01)
- [x] 사망 처리·사망 영수증 ID·저장 커밋 대기 (P2-02, 저장 서비스는 의도적 미구현)
- [x] 프로토타입 스킬 3종 Q/E/R 실연결·상태이상 부여·광역 지속 흡혈 (P2-03)
- [x] 플러그인 3종 프록 큐 연결·체인 추적·디버그 오버레이 (P2-04, 27종 중 3종)
- [x] 저장 슬롯·영수증·복제·백신 성장·DB·철수의 구현 경로 (P2)
- [x] CPU 수직 슬라이스 및 의뢰/정화/철수 통합 테스트 코드 (P3)
- [x] 플러그인 카탈로그·보상 카드·스킬·장기 성장 구현 경로 (P4; 전체 실기기 검증과 미확정 정책은 별도)
- [ ] 5개 하드웨어의 목표·AI·보스·절차 맵·환경 함정 완성 및 통합 검증 (P5 진행 중)
- [ ] 정식 UI/UX·연출·오디오·접근성 검증 (P6)
- [ ] 실측 플레이 기반 밸런스 및 8~12분 페이싱 (P7)
- [ ] 신화와 미확정 정책의 승인 및 반영 (P8)
- [ ] Windows 빌드·실기기 QA·릴리스 후보 (P9)

**검증 상태 (2026-11-30):** 기존 main `87aaea5`의 커밋 메시지는 EditMode 1,351/1,351 및 PlayMode 274/274 실행 통과를 기록합니다. GitHub Actions #75의 결과는 성공으로 표시되었으나 Unity 라이선스 확인만 실행되었고 EditMode 잡은 건너뛰었습니다. 이 CI 결과를 실제 테스트 통과나 Windows 배포 승인으로 간주하지 않습니다. 신규 변경은 별도로 검증해야 합니다.

## CI 및 실제 테스트

push/PR 자동 CI는 `.github/workflows/repository-checks.yml`의 **Repository checks and opt-in Unity verification** 입니다. 패키지 구조, Unity 자산 메타데이터, assembly 정의, 패키지 lock 및 Python 검증기 테스트를 수행합니다. 이 성공은 C# 컴파일이나 Unity 실행 검증이 아닙니다.

동일 워크플로의 **Unity verification gate** 및 라이선스 관련 잡은 수동 실행(workflow_dispatch)에서만 동작합니다. 기본 브랜치에 정의가 반영된 후 Actions에서 실행할 수 있습니다. 일반 push/PR의 성공은 저장소 검사에만 해당하며 Unity 검증 잡은 명시적으로 skipped 상태입니다. 공식 Unity CLI로 EditMode와 PlayMode를 실행합니다. 두 모드의 원본 NUnit3 XML과 JUnit XML을 별도 아티팩트로 저장하고, 원본 보고서가 없거나 실제 통과 테스트가 0개이거나 실패/판정 불가/집계 불일치가 있으면 검증을 거부합니다. `Unity verification gate`는 라이선스 확인·검증기 자체 테스트·Unity 테스트가 모두 성공해야 통과합니다.

**Hosted CI:** 해당 러너에서 사용할 수 있고 Unity가 지원하는 라이선스 파일이 있는 경우에만 `UNITY_LICENSE_FILE_BASE64`를 Actions 시크릿으로 등록합니다. 수동 실행 시 미설정 또는 활성화 실패는 명시적인 실패입니다. 자동 저장소 검사와 별도로 실제 Unity 검증 증거를 확보하기 전에는 병합/출시 완료로 보고하지 않습니다. 라이선스 파일은 자격증명이므로 저장소·로그·아티팩트에 넣지 않습니다.

**Unity Personal (권장 로컬 검증):** Unity Hub에서 라이선스를 활성화하고 프로젝트 Editor를 닫습니다. 공식 Unity CLI, Python 3, Git이 설치된 상태에서 검토할 PR의 정확한 커밋을 체크아웃한 뒤 저장소 루트에서 실행합니다.

```powershell
python tools/ci/run_unity_local.py
```

스크립트는 변경 사항이 없는 체크아웃에서만 실행하며, EditMode와 PlayMode의 원본 XML·JUnit·CLI 로그·커밋 SHA·보고서 SHA256·종료 코드를 `unity/Logs/verification/<head>/<run>/`에 기록합니다. 두 모드가 모두 검증되어야 종료 코드 0을 반환합니다. 결과 파일은 Git 추적 대상이 아닙니다. 개인 라이선스 복사, 발급, 반환이나 저장 파일 마이그레이션은 수행하지 않습니다.

로컬 결과는 hosted CI 성공으로 자동 인정되지 않습니다. 공개 저장소의 미검토 PR을 개인 PC의 self-hosted runner에서 자동 실행하지 않습니다. hosted CI를 정상화하려면 해당 러너에서 Unity가 지원하는 라이선스가 별도로 필요합니다.

공식 문서: [Unity 6.3 라이선스 안내](https://docs.unity.com/en-us/engine/6000.3/manual/get-started/install-and-upgrade/licenses-and-activation/manual-license-activation/manual-activation-cmd-win), [Unity CLI 테스트 옵션](https://github.com/Unity-Technologies/skills/blob/main/skills/unity-cli/references/build-run-test.md).

## Windows 내부 QA 패키지 (P9)

[빌드 및 패키징 실행 문서](docs/WINDOWS_QA_BUILD.md)에 따라 라이선스가 있는 Windows PC에서 `python tools/ci/build_windows_qa.py --editor <Unity.exe 경로>`를 실행할 수 있습니다. 원본 체크아웃과 실제 저장을 변경하지 않는 QA 전용 빌드이며 정식 출시가 아닙니다. 실제 빌드 및 Windows 플레이는 별도 확인이 필요합니다.

**제3자 패키지나 에셋을 쓰는 것은 적극 허용합니다.** 단 출처·라이선스·버전·배포 권한 확인 없이 소스 저장소에 넣거나 유료 에셋을 무단 복제하지 않습니다. 자세한 기준은 `docs/09_EXTERNAL_ASSETS.md`에 있습니다.

## 통합 내부 QA

[통합 검증 절차](docs/FINAL_QA.md): 라이선스가 있는 Windows 환경에서 `python tools/ci/run_integrated_qa.py --editor <Unity.exe 경로>`를 실행한다. 저장소 검사, Unity 두 시험, 밸런스 및 내부 QA ZIP을 한 커밋 기준으로 검증하며 출시 승인은 별도다.
