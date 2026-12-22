# 진행 상황

최종 갱신: 2026-12-22

## Step 0: 프로젝트 초기 환경

**상태: 완료** (2026-12-22 사용자 승인, [PR #1](https://github.com/Noah3507/Soulstake/pull/1) 병합). 플레이어 빌드 검증은 [후속 단계로 이월](OPEN_ISSUES.md)합니다.

| 항목 | 결과 | 확인 방법 |
| --- | --- | --- |
| Unity 6000.3.30f1, 컴파일 오류 없음 | 완료 | 실행 확인 |
| Force Text, Visible Meta Files | 완료 | 설정 파일 및 Editor 확인 |
| URP 2D (UniversalRP, Renderer2D) 유지 | 완료 | 실행 확인 |
| 기본 씬 Play 모드 진입과 종료, 콘솔 오류 0건 | 완료 | 실행 확인 |
| Git, Git LFS, 제외 규칙 | 완료 | 규칙 검사 |
| 폴더 구조와 기준 문서 | 완료 | 파일 확인 |
| MCP for Unity v10.3.0 서버와 Bridge 연결 | 완료 | 실행 확인 |
| MCP로 Editor, 씬, Hierarchy, Console 조회 | 완료 | MCP 호출 |
| MCP로 임시 GameObject 생성, 확인, 삭제와 씬 보존 | 완료 | MCP 호출 |
| 공통 언어, Git, PR 규칙 문서화 | 완료 | 파일 확인 |
| Unity Cloud 연결 해제 (사용 중인 서비스 없음) | 완료 | 실행 확인 |
| Claude Code 세션 안에서 UnityMCP 도구 호출 | 완료 | 실행 확인 (아래 상세) |
| README 간소화, 설정 안내를 [SETUP.md](SETUP.md)로 분리 | 완료 | 파일 확인 |
| Windows 플레이어 빌드 | 미검수 | Step 0에서 빌드하지 않음 |
| macOS 빌드 | 미검수 | 후속 단계로 보류, 빌드 모듈 미설치 |

### Claude Code 세션의 UnityMCP 직접 호출 결과 (2026-12-22)

별도 HTTP 요청 없이 세션에 등록된 MCP 도구와 리소스만 사용했습니다.

| 항목 | 결과 |
| --- | --- |
| 연결 대상 | Soulstake 인스턴스 1개 |
| Editor | 6000.3.30f1, idle, 컴파일 및 Play 모드 아님 |
| 활성 씬과 Hierarchy | `Assets/Scenes/SampleScene.unity`, 루트 2개 (Main Camera, Global Light 2D) |
| Console | 검증 시작 시 오류와 경고 0건. 컴포넌트 조회 후 MCP 패키지 경고 1건 ([OPEN_ISSUES.md](OPEN_ISSUES.md)) |
| 임시 GameObject | 생성, Transform과 SpriteRenderer 확인, 삭제 완료 |
| 씬 보존 | 삭제 후 미저장 변경 표시가 남아 저장하지 않고 씬을 다시 열어 복원. Hierarchy 동일, 씬 파일 변경 없음 |

게임 코드가 없으므로 자동 테스트는 추가하거나 실행하지 않았습니다.

## 다음 단계

임시 UI 기반 비주얼노벨의 범위 확정과 기술 설계. [협업 절차](AI_WORKFLOW.md) 1단계부터 진행합니다.
