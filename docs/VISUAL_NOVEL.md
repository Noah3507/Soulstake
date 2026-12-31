# 비주얼노벨 시스템

표 데이터로 재생하는 비주얼노벨 엔진의 구조와 사용법입니다. 실제 시나리오의 내용은 이 문서에 적지 않습니다.

## 실행

1. `Assets/_Soulstake/Scenes/VisualNovel/VnReview.unity`를 엽니다.
2. Play를 누릅니다. 로컬 시나리오가 있으면 그것을, 없으면 공개 샘플을 재생합니다.

| 조작 | 동작 |
| --- | --- |
| 화면 클릭, Space, Enter | 타이핑 중이면 글자 완성, 완성된 뒤에는 다음으로 진행 |
| 선택지 클릭 | 분기 선택 |
| F1 또는 오른쪽 위 버튼 | 검수 패널 열기와 닫기 |

검수 패널에서 처음부터 재생, 장면과 구간 바로가기, 연출 모드 전환, 현재 장면과 순번, 데이터 검증 결과를 확인합니다.

| 연출 모드 | 재생 내용 |
| --- | --- |
| 원본만 | Scenario, String, Character |
| 원본 + 승인 연출 (기본) | 원본과 `approved` 연출 |
| [실험] 미승인 제안 포함 | `proposed` 연출까지 포함. 검수 기준으로 쓰지 않음 |

실험 모드에서는 패널을 닫아도 왼쪽 위에 미승인 연출 건수가 계속 표시됩니다. 보류된 연출이 있거나 데이터 오류로 재생하지 않을 때도 같은 자리에 표시됩니다. Play를 시작하면 항상 기본 모드입니다.

## 원본 기준과 구현

개발과 검수의 기준은 원본 기획서, Scenario, String, Character, 가이드, 명령사전입니다. 연출보기는 확인용이고 Q&A는 기준에서 제외합니다. 아래는 가이드와 명령사전의 규칙을 구현과 대조한 결과입니다. 자동 테스트와 사용자 검수를 통과했습니다.

| 원본 규칙 | 구현 |
| --- | --- |
| 같은 장면의 같은 순번은 동시 실행 | 순번이 같은 행을 함께 시작 |
| 효과 행의 `wait`: 0이면 대사와 함께, 1이면 효과가 끝난 뒤 대사 | 화면 효과와 소리 모두 같은 규칙 |
| `wait` 명령: 초를 적으면 그만큼, 비우면 클릭까지 대기 | 구현 |
| 화자는 Character의 이름, `nar`는 나레이션 | 이름 없이 표시 |
| 속마음은 메모에 `속마음`으로 표시하고 노란 글씨로 출력 | 구현. 아래 메모 규칙 참고 |
| 같은 자리에 `show`하면 기존 인물 퇴장 | 구현 |
| 말하는 인물 자동 강조 | 구현 |
| CG는 대사창 아래, `cg_off`는 배경 복귀 | 구현 |
| 배경음 교차 전환, 효과음 한 번 재생 | 구현 |
| 선택지는 같은 순번에 최대 4행 | 5행부터 오류 |
| `jump`는 입력 없이 이동 | 구현 |
| 빈 칸 허용, 명령에 필요한 값만 검사 | 구현 |

### 메모의 취급

메모에서 실행에 쓰는 것은 가이드가 정한 **속마음 표시 하나뿐**입니다. 대사 행의 메모가 `속마음`이거나 `속마음. 추가 설명`처럼 시작하면 노란 글씨로 보여 줍니다. 형식이 다르면 적용하지 않고 `memo.thought` 경고를 냅니다. 그 밖의 메모는 사람이 읽는 설명이므로 명령으로 해석하지 않습니다.

## 구조

```
CSV → CsvTable → VnScenarioLoader(검증, Overlay 병합) → VnScenario → VnRunner(상태) → 화면, 소리
```

| 위치 | 역할 |
| --- | --- |
| `Scripts/VisualNovel/Runtime/Data` | CSV 파싱, 명령 해석, 검증, 연출 데이터 |
| `Scripts/VisualNovel/Runtime/Engine` | 시간과 입력을 받아 상태를 바꾸는 실행기 |
| `Scripts/VisualNovel/Runtime/View` | 상태를 그리는 화면, 소리, 입력, 검수 패널 |
| `Scripts/VisualNovel/Editor` | 로컬 시나리오 동기화, 카탈로그 생성 |
| `Data/VisualNovel/VnSettings.asset` | 속도, 색, 글자 크기, 위치, 미확정 정책 값 |
| `Prefabs/VisualNovel/VnPlayer.prefab` | 게임에 넣는 플레이어 |
| `Prefabs/VisualNovel/VnReview.prefab` | 플레이어에 검수 패널을 더한 프리팹 |

`VnRunner`가 시간과 상태를 모두 관리하고 화면은 매 프레임 상태를 읽어 그립니다. 연출 콜백이 없어 재시작이나 취소 뒤에 이전 재생이 끼어들지 않습니다.

## 다른 시스템에서 사용

```csharp
var report = new VnReport();
var scenario = content.Load(VnStagingMode.Approved, report); // 오류가 있으면 null
player.Finished += result => { /* result.Status, LastScene, Choices */ };
player.Play(scenario, content.Catalog);
player.Clear(); // 마지막 화면을 지울 때
```

### 장면 목록 재생

서로 이어지지 않은 장면은 `VnPlayer.TryPlay(scenario, catalog, scenes, out error)`로 순서대로 재생합니다. `Finished`는 요청마다 한 번 발생하고, `VnResult.CompletedScenes`에 끝까지 재생한 장면이 들어 있습니다. 빈 목록, 없는 장면, 중복 장면, `jump`나 `choice`가 있는 장면은 시작 전에 거절하며 재생 중이던 장면은 그대로 둡니다.

장면 모음은 `VnContent`의 `Scene Collection`을 켭니다. 장면이 이어지지 않는다는 경고만 사라지고 나머지 검증은 같습니다.

### 다른 화면과 함께 사용

| 기능 | 용도 |
| --- | --- |
| `VnRunner.StepCue` | 대사 직전에 호출. 조건을 반환하면 참이 될 때까지 대사를 숨기고 입력을 막음 |
| `VnPlayer.Shown` | 화면과 입력을 함께 끄고 켬. 재생은 취소되지 않음 |
| `VnPlayer.Backdrop` | 검은 바탕. 끄면 뒤 화면이 보임 |

사용 예는 [수사 시스템](INVESTIGATION.md)의 `VnSceneCaller`입니다.

## 실제 시나리오 연결

1. 원본 CSV를 `_private/scenario/`에 둡니다. 파일 이름은 `Scenario.csv` 또는 `아무 이름 - Scenario.csv` 형식이며 String, Character도 같습니다.
2. 메뉴 **Soulstake > Visual Novel > Sync Local Scenario**를 실행합니다. Play를 누를 때도 바뀐 표를 자동으로 가져옵니다.
3. **Validate Local Scenario**로 검증하면 `_private/reports/`에 보고서가 생깁니다.

원본을 정상적으로 쓸 수 없으면 이전에 만든 사본도 재생하지 않고 이유를 표시합니다.

| 상태 | 코드 | 처리 |
| --- | --- | --- |
| 원본 폴더 없음 | `source.folder` | 재생 중단. 이전 사본이 없는 새 PC에서는 공개 샘플 재생 |
| 표 누락 | `source.missing` | 재생 중단 |
| 같은 표가 둘 이상 (`(1)`, `복사본` 포함) | `source.duplicate` | 재생 중단 |
| 파일을 읽을 수 없음 | `source.unreadable` | 재생 중단. Excel 등에서 열려 있는지 확인 |
| 정상 교체 | 없음 | 바뀐 표만 복사 후 재생 |

원본과 이전 사본은 지우지 않습니다. 원본을 되돌려 놓으면 다음 Play부터 다시 재생합니다. 원본은 읽기만 합니다. 사본과 연출 데이터는 Git에서 제외된 `Assets/_LocalOnly/VN/`에 있습니다.

## 연출 데이터 (Overlay.csv)

| 컬럼 | 설명 |
| --- | --- |
| `anchor_text` | 기준 대사 ID. 순번이 바뀌어도 따라감 |
| `anchor_scene`, `anchor_step` | 같은 대사가 여러 번 나올 때의 범위. 대사가 없는 순번은 둘 다 필수 |
| `expect_cmd` | 기준 순번에 있어야 할 명령. `bg` 또는 `bg:대상` |
| `op` | `add` 연출 추가, `repeat` 옆 순번과 같은 연출을 의도적으로 반복, `style` 대사 표현 지정, `hide` 대사 비표시. 표시할 대사가 없으므로 클릭 없이 다음 순번으로 진행 |
| `cmd` ~ `wait` | `add`는 Scenario와 같은 규칙. `style`은 `arg1`에 유형 |
| `qa_ref` | 근거 번호. 과거 Q&A 제안의 이력용이며 비워도 됨 |
| `status` | `proposed`, `approved`, `rejected` |

대사 표현 유형은 `normal`, `thought`, `news`, `sound`, `poem`, `caption`입니다. 원본으로 이관된 연출은 다음과 같이 처리합니다.

| 원본의 상태 | 처리 |
| --- | --- |
| 같은 순번에 같은 연출 | 원본만 실행하고 이관됨으로 알림 |
| 바로 옆 순번에 같은 연출 | 이관인지 반복인지 알 수 없어 **보류**. 원본만 실행하고 화면에 건수 표시. 이관이면 `status`를 `rejected`로, 반복이면 `op`를 `repeat`로 변경 |
| 바로 옆 순번에 시간, 전환, 세기만 다른 연출 | 둘 다 실행하고 화면에 중복 의심 건수 표시 |

바로 옆 순번만 비교하며 장면 경계 너머나 두 순번 이상 떨어진 곳은 비교하지 않습니다.

### 보관과 팀 공유

실제 시나리오에 적용한 승인 연출 2건은 `Assets/_LocalOnly/VN/Overlay.csv`에만 있고 Git에 올라가지 않습니다. 저장소를 새로 받은 PC에서는 적용되지 않으므로 따로 전달해야 합니다.

1. 팀이 접근 권한을 관리하는 비공개 경로로 원본 표 3개(Scenario, String, Character)와 `Overlay.csv`를 함께 전달합니다. 이 저장소, PR, Issue에는 올리지 않습니다. 구체적인 경로는 미정입니다.
2. 받은 사람은 표를 `_private/scenario/`에, `Overlay.csv`를 `Assets/_LocalOnly/VN/`에 둡니다.
3. **Sync Local Scenario**와 **Validate Local Scenario**를 차례로 실행합니다. 오류가 없으면 기본 모드로 재생해 연출을 확인합니다.
4. 연출을 바꾸면 파일 전체를 다시 전달합니다. 여러 사람이 동시에 고치지 않습니다.

## 포엠 표시

표현 유형이 `poem`인 대사는 줄바꿈 단위로 한 줄씩 천천히 나타나 쌓입니다. 마지막 줄이 다 보일 때까지 클릭은 무시하고, 그 뒤 한 번 클릭하면 진행합니다. 현재 속도는 2026-12-22 사용자 검수에서 승인했으며 `VnSettings`의 `Engine > Poem`에서 바꿀 수 있습니다.

| 값 | 기본값 | 의미 |
| --- | --- | --- |
| `PoemMode` | Auto | `Auto`는 시간에 따라, `Click`은 클릭할 때마다 다음 줄 표시 |
| `PoemLineFadeSeconds` | 1 | 한 줄이 나타나는 시간 |
| `PoemLineHoldSeconds` | 1.5 | 한 줄이 다 나타난 뒤 다음 줄까지의 시간 |
| `PoemInDialogueBox` | 켜짐 | 대사창 안에 표시. 끄면 대사창 없이 화면 중앙에 표시 |
| `PoemFadeOutSeconds` | 0 | 중앙 표시일 때 클릭 후 사라지는 시간 |

## 소리 대기 정책

가이드의 `wait=1` 규칙에는 소리 예외가 없으므로 대사 지연은 켜져 있습니다. 다음 순번으로 넘어가는 것까지 막는지는 원본에 없어 꺼 두었습니다. `VnSettings`에서 바꿉니다.

| 값 | 기본값 | 켰을 때 |
| --- | --- | --- |
| `BgmBlocksStep` | 꺼짐 | 배경음 전환이 끝나야 다음 순번으로 진행 |
| `SfxBlocksStep` | 꺼짐 | 효과음이 끝까지 재생돼야 다음 순번으로 진행 |
| `BgmHoldsDialogue` | 켜짐 | `wait=1`인 배경음 행이 같은 순번의 대사를 전환이 끝날 때까지 지연 |
| `SfxHoldsDialogue` | 켜짐 | `wait=1`인 효과음 행이 같은 순번의 대사를 소리가 끝날 때까지 지연 |

효과음 시간은 실제로 재생되는 파일의 길이입니다. 파일이 없으면 임시 음원의 길이를 쓰고, 재생할 소리가 없으면 기다리지 않습니다.

## 그림과 소리 교체

카탈로그 에셋이 있는 폴더에 ID와 같은 이름으로 파일을 넣습니다. 코드와 시나리오는 고치지 않습니다.

| 종류 | 경로 |
| --- | --- |
| 배경, CG | `Background/ID.png`, `Cg/ID.png` |
| 인물 | `Character/인물ID/표정.png` |
| 배경음, 효과음 | `Bgm/ID.wav`, `Sfx/ID.wav` |

- 임시 파일은 이름 앞에 `TODO_`를 붙입니다. 정식 파일을 넣으면 자동으로 우선합니다.
- 파일이 없으면 `TODO_ID`가 적힌 임시 화면이 나옵니다.
- 같은 ID의 파일이 둘 이상이면 고르지 않고 경고합니다.
- 인물의 크기와 위치는 카탈로그의 `Placements`에서 조정합니다.
- Play를 누를 때 자동으로 갱신하며, **Rebuild Resource Catalogs** 메뉴로도 갱신합니다.

미승인 아트는 `Assets/_LocalOnly/VN/` 아래에만 둡니다.

## 공개 저장소 유출 검사

Python 3만 있으면 실행됩니다. 비공개 원본과 대조하므로 원본이 있는 PC에서 실행합니다. 결과에는 파일 이름과 문제 종류만 나오고 실제 문장은 나오지 않습니다.

```powershell
python tools/check_public_safety.py
```

| 옵션 | 검사 대상 |
| --- | --- |
| 없음 | 스테이징한 파일. 커밋 전에 실행 |
| `--since origin/main` | 브랜치의 모든 커밋. Push 전에 실행 |
| `--all` | 추적 파일과 추적 후보 전체 |
| `--text 파일` | PR 본문처럼 공개할 글 |
| `--install-hook` | 이 PC에 `pre-commit`과 `pre-push` hook을 설치. 검사가 실패하면 커밋과 Push가 중단됨 |
| `--push` | 원격에 아직 없는 커밋과 그 메시지. `pre-push` hook이 사용 |

hook은 저장소에 포함되지 않으므로 PC마다 한 번 설치합니다. 기존 Git LFS hook은 `pre-push.next`로 옮겨 이어서 실행합니다. `--no-verify`로 건너뛰지 않습니다. 이미 공개된 커밋은 `--push`의 대상이 아니므로 병합 전에는 `--since origin/main`도 실행합니다.

수사 표에서는 정답 조합, 해금 조건, 장소 연결, 모순의 반응 장소, 같은 장면을 쓰는 주장끼리의 관계도 찾습니다.

검사는 원본 표와 기획 문서만 대조합니다. **웹 프로토타입에만 있는 문장은 찾지 못하므로** 공개 파일에 옮겨 적지 않습니다. 이미지와 음원의 내용은 검사하지 못하므로 사람이 확인합니다. 공개 표 파일은 `Data/VisualNovel/Sample/`과 `Tests/`에만 둘 수 있습니다.

## 테스트

Test Runner에서 EditMode와 PlayMode를 실행합니다. 테스트는 합성 데이터를 사용하며, 로컬 시나리오가 있을 때만 전체 재생 테스트가 추가로 실행됩니다.
