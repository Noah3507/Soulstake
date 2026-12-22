# 악령대국 (Soulstake)

2D 비주얼노벨 · 추리 · 보드게임을 결합한 PC 게임 프로젝트입니다.

| 항목 | 내용 |
| --- | --- |
| 팀 | 삼거리 탐정 사무소 |
| 엔진 | Unity 6000.3.30f1, Universal 2D (URP) |
| 언어 | C# |
| 대상 플랫폼 | Windows, macOS |
| 출시 플랫폼 | STOVE, Steam |

## 실행 방법

1. Git과 [Git LFS](https://git-lfs.com)를 설치하고 `git lfs install`을 한 번 실행합니다.
2. 저장소를 복제합니다: `git clone https://github.com/Noah3507/Soulstake.git`
3. Unity Hub에서 **6000.3.30f1**을 설치합니다. 다른 버전으로 열지 않습니다.
4. Unity Hub의 **Add project from disk**로 폴더를 열고 패키지 복원을 기다립니다.
5. `Assets/Scenes/SampleScene.unity`를 엽니다. 현재는 템플릿 기본 씬이며 게임 기능은 없습니다.

macOS 빌드에는 Unity Hub에서 해당 에디터의 macOS Build Support 모듈이 필요합니다.

## 폴더 구조

- `Assets/_Soulstake/`: 게임 개발용 에셋과 코드
- `Assets/Scenes`, `Assets/Settings`: Unity 템플릿의 기본 씬과 URP 2D 설정
- `docs/`: 공개가 승인된 개발 문서
- `_private/`, `Assets/_LocalOnly/`: 로컬 전용. Git에서 제외됨

이 저장소는 **Public**입니다. 미공개 기획서, 시나리오 원본, 미승인 아트·음원, 인증 정보는 커밋하지 않습니다.

## Unity MCP (AI 개발 도구)

[CoplayDev MCP for Unity](https://github.com/CoplayDev/unity-mcp) **v10.3.0**을 `Packages/manifest.json`에 태그로 고정했습니다. 연결 설정은 개발자별 로컬 설정이며 저장소에 넣지 않습니다.

1. Python 3.10 이상과 [uv](https://docs.astral.sh/uv/)를 설치합니다.
2. Unity에서 **Window > MCP for Unity**를 열어 HTTP Local 서버를 시작합니다. 기본 주소는 `http://127.0.0.1:8080`입니다.
3. 프로젝트 폴더에서 Claude Code에 등록한 뒤 Claude Code 세션을 다시 시작합니다.

   ```
   claude mcp add --scope local --transport http UnityMCP http://127.0.0.1:8080/mcp
   ```

서버를 외부 네트워크에 노출하지 않습니다. 익명 텔레메트리를 끄려면 환경 변수 `UNITY_MCP_DISABLE_TELEMETRY=true`를 설정합니다.

## 문서

- [AI 공통 개발 규칙](AGENTS.md)
- [AI 협업 및 교차검수 절차](docs/AI_WORKFLOW.md)
- [개발 계획](docs/DEVELOPMENT_PLAN.md)
- [진행 상황](docs/PROGRESS.md)
- [결정 기록](docs/DECISION_LOG.md)
- [미확정 사항](docs/OPEN_ISSUES.md)
