# 수사 시스템 (복마판)

Step 2-1에서 만든 수사 기반의 구조와 사용법입니다. 실제 챕터의 지도, 진행 조건, 대사, 정답은 이 문서에 적지 않습니다. 2026-12-29 사용자 검수를 통과했습니다.

## 실행

1. `Assets/_Soulstake/Scenes/Investigation/InvestigationReview.unity`를 엽니다.
2. Play를 누릅니다. 로컬 챕터가 있으면 그것을, 없으면 공개 샘플을 판 초기 상태에서 시작합니다.

| 조작 | 판을 볼 때 | 고개를 들었을 때 |
| --- | --- | --- |
| 밝게 표시된 이웃 장소 클릭 | 탐정 이동 | 고개 숙이기 |
| 메모 장수 클릭 | 장수 안내 (이동하지 않음) | 고개 숙이기 |
| 판 바깥 클릭 | 고개 들기 | 동작 없음 |
| 판 클릭 | 동작 없음 | 고개 숙이기 |
| 악령 클릭 | 고개 들기 | 한마디 듣기 |
| Space | 고개 들기 | 고개 숙이기 |
| F1 | 검수 패널 | 검수 패널 |

고개를 움직이는 도중에 Space나 클릭을 다시 하면 그 자리에서 반대로 돌아갑니다. 대사가 나오는 동안에는 비주얼노벨의 조작만 받습니다. 대사가 끝난 뒤에는 누르고 있던 키와 버튼을 모두 떼야 판의 입력이 열립니다.

조사, 대화, 심문, 확정 추리, 수첩은 자리만 있고 "개발 예정"으로 표시합니다.

### 검수 패널

| 구분 | 기능 |
| --- | --- |
| 일반 플레이 | 앞 이야기부터 이어서 시작, 인트로부터 시작 |
| 검수용 바로가기 | 판 초기 상태에서 시작, 마지막 방법으로 다시 시작, 샘플과 로컬 챕터 전환 |
| 개발용 상태 | 그림자 위치, 방문 수, 특별 대화 조건 메모, 향 |

바로가기와 개발용 상태로 시작하면 왼쪽 위에 "검수용 상태"가 계속 표시됩니다. 이 상태는 `InvestigationSession.IsReviewState`로 구분하며 앞으로 만들 저장 기능에서 제외해야 합니다.

## 구조

```
표(CSV) → InvestigationLoader가 검증 → InvestigationData
입력 → InvestigationPlayer → InvestigationSession(상태 변경) → InvestigationRules(순수 규칙) → InvestigationState
InvestigationPlayer → VnSceneCaller → VnPlayer
InvestigationState → BoardView(화면만)
```

| 위치 | 역할 |
| --- | --- |
| `Scripts/Investigation/Runtime/Data` | 표 읽기와 검증, 챕터 콘텐츠 에셋 |
| `Scripts/Investigation/Runtime/Logic` | 상태, 규칙, 상태를 바꾸는 유일한 통로 |
| `Scripts/Investigation/Runtime/View` | 판, 말, 손, 악령, 클릭 영역, 설정 에셋 |
| `Scripts/Investigation/Runtime` | 진행 순서, 비주얼노벨 호출, 검수 패널 |
| `Scripts/Investigation/Editor` | 로컬 챕터 동기화와 검증 보고서 |

수사 쪽이 비주얼노벨을 참조하고, 반대 방향의 참조는 없습니다.

### 이동 처리

이동하면 위치, 방문, 재생할 장면을 한 번에 확정하고 화면은 그 결과를 뒤따라 그립니다. 애니메이션을 도중에 멈춰도 진행 상태는 바뀌지 않습니다.

1. 이웃한 장소인지 확인
2. 이동 **전** 상태로 재생할 장면 결정, 탐정과 그림자의 위치와 방문 확정
3. 탐정 이동 (0.42초)
4. 장면이 있으면 재생 후 원래 시점으로 복귀
5. 악령의 손이 그림자를 옮김 (전체 1.4초, 0.9초에 내려놓음)

장면이 없으면 3과 5가 함께 진행되고 다음 이동도 바로 할 수 있습니다. 이때 옮기던 그림자는 확정된 자리에 먼저 놓입니다.

그림자는 이동 전 같은 칸이었으면 쉬고, 탐정이 그림자 칸에 들어오면 나란히 서고, 그 밖에는 길을 따라 최단 경로로 한 칸 다가옵니다. 거리가 같으면 번호가 작은 장소를 고릅니다.

### 장면이 끝나지 않았을 때

끝까지 재생한 장면만 완료로 기록합니다. 취소된 장면은 나중에 다시 도착하면 재생되고, 오류가 난 장면은 그 게임에서 다시 시도하지 않습니다. 어느 경우에도 이동은 되돌리지 않습니다. 단, 인트로와 판 소개가 끝까지 재생되지 않으면 판으로 넘어가지 않고 멈춘 뒤 재시작을 안내합니다.

### 저장을 위한 준비

`InvestigationState`는 JSON으로 바꿀 수 있는 값만 가집니다. 버전, 챕터, 두 말의 위치, 방문 순서, 메모 순서, 향(반 마디 단위), 끝난 장면, 재생 중인 장면 목록과 위치, 복귀할 시점이 들어 있습니다. 실제 저장과 불러오기는 아직 없습니다.

## 데이터

콘텐츠 에셋(`InvestigationContent`) 하나가 챕터 하나입니다. 장면은 `VnContent`의 `Scene Collection`을 켜서 연결합니다.

| 표 | 이번 단계에서 하는 일 |
| --- | --- |
| Scenario, String, Character | 재생 |
| 규칙, 장소, 인물, 메모, 악령 대사 | 판, 이동, 초기 메모, 향, 한마디에 사용 |
| 모순, 반론, 조사점, 장면표 | 형식과 참조만 검증 |
| 호출표 | 장면 호출의 기준. 다른 표에 적힌 호출은 일치 여부만 검사 |
| 연출표 | 시점 전환만 적용. 나머지는 미적용 건수로 보고 |

오류가 하나라도 있으면 챕터를 시작하지 않고 화면과 검수 패널에 이유를 표시합니다. 보고서에는 표, 행, ID만 적고 대사 원문은 적지 않습니다.

### 손으로 만드는 표

원본의 조건식과 자연어 지시는 실행하지 않습니다. 이번 단계에 필요한 것만 옮겨 적습니다.

**Calls.csv**: `action,key,order,scene,all,any,source`

- 조건은 `has:메모`, `played:장면`, `visited>=수`이고 앞에 `!`를 붙이면 부정입니다. 여러 개는 `;`로 나눕니다.
- `all`은 모두, `any`는 하나 이상 맞아야 합니다. 비우면 항상 참입니다.
- 한 행동의 모든 행은 재생을 시작하기 전에 한꺼번에 평가합니다.

**Cues.csv**: `text,view,source`. 순번이 아니라 대사 ID에 시점 전환을 연결합니다. 전환이 끝난 뒤 그 대사가 나옵니다.

**Chapter.csv**: `key,value`. `chapter`, `detective`(시작 장소), `shadow`(그림자 시작 장소).

`source`에는 원본 칸의 문구를 그대로 적습니다. 원본이 바뀌면 `invest.source` 오류로 재생을 막으므로 해당 행을 다시 확인하고 문구를 갱신합니다.

### 실제 챕터 연결

1. 원본 CSV 14개를 `_private/investigation/chapter01/CSV/`에 둡니다.
2. 손으로 만든 표 3개를 `Assets/_LocalOnly/Investigation/Chapter01/`에 둡니다.
3. 메뉴 `Soulstake > Investigation > Sync Local Chapter`를 실행합니다. Play를 누를 때도 자동으로 동기화합니다.
4. `Validate Local Chapter`는 결과를 `_private/reports/investigation-validation.txt`에 저장합니다.

원본이 하나라도 없거나, 겹치거나, 읽히지 않으면 이전 사본이 있어도 챕터 전체를 재생하지 않습니다. 세 표는 Git에 없으므로 팀에는 비공개 경로로 전달합니다.

## 설정과 아트 교체

`Data/Investigation/InvestigationSettings.asset`에서 시간, 임시 규칙, 판의 원근, 말과 손의 위치, 색을 바꿉니다.

그림은 `Art/Investigation/Temporary/TODO_*.png`입니다. `Prefabs/Investigation/InvestigationPlayer.prefab`의 판, 장소, 길, 말, 악령, 손, 향, 정보, 버튼, 말풍선이 각각 독립된 오브젝트이므로 그림이나 배치를 바꿀 때 코드와 표는 고치지 않습니다. 현재 배치는 1920×1080 기준의 임시 배치입니다.

## 임시 규칙 (기획 확인 대기)

| 항목 | 현재 값 | 바꾸는 곳 |
| --- | --- | --- |
| 시작 장소의 방문 처리 | 방문한 곳으로 셈 | `StartCountsAsVisited` |
| 첫 방문과 특별 대화가 겹침 | 첫 방문을 먼저, 특별 대화는 다음 이동에 | `TalkWaitsForFirstVisit` |
| 첫 방문 대사의 배경 | 어둡게 한 판 | `DimOpacity` |
| 악령 한마디의 조건과 순서 | 웹 프로토타입의 값 | `LinePriority`와 기준값 |
| 첫 한마디 | 악령을 처음 클릭했을 때 | `FirstLineKey` |
| 손이 움직일 때 고개를 듦 | 그림자를 도착지에 놓고 시점 전환 | 코드 |

## 테스트

`Soulstake.Investigation.Tests.EditMode`와 `.PlayMode`를 실행합니다. 공개 테스트는 실제와 다른 합성 지도와 조건을 씁니다. 실제 챕터 테스트는 로컬 데이터가 없으면 Skip으로 표시되며, 이는 통과가 아니라 미검수입니다.
