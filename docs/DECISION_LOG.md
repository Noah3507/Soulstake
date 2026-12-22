# 결정 기록

새 항목은 아래에 추가하고, 변경 시 이전 항목을 지우지 않고 변경 이력을 남깁니다.

| 날짜 | 결정 | 비고 |
| --- | --- | --- |
| 2026-12-22 | Unity 6000.3.30f1, Universal 2D (URP), C# 사용 | 버전 변경은 승인 필요 |
| 2026-12-22 | 대상 Windows·macOS, 출시 STOVE·Steam | |
| 2026-12-22 | Public GitHub 저장소, 기본 브랜치 `main` | 초기 커밋 이후 브랜치와 PR 사용 |
| 2026-12-22 | 이미지·음원·영상은 Git LFS, 텍스트 데이터는 일반 Git | `.gitattributes` |
| 2026-12-22 | 미공개 자료는 `_private/`, `Assets/_LocalOnly/`에 보관 | Git 제외 |
| 2026-12-22 | CoplayDev MCP for Unity v10.3.0 사용 | 안정 릴리스 태그 고정, 로컬 HTTP |
| 2026-12-22 | 공통 언어 규칙 확정 (대화·문서 한국어, 코드·Git 영어) | [AGENTS.md](../AGENTS.md) |
| 2026-12-22 | GitHub Flow, Conventional Commits, Squash Merge 권장 | [AI_WORKFLOW.md](AI_WORKFLOW.md) |
| 2026-12-22 | macOS 빌드 모듈 설치와 플랫폼별 빌드 검증 보류 | [OPEN_ISSUES.md](OPEN_ISSUES.md) |
| 2026-12-22 | Unity Cloud 연결 해제 | 필요한 서비스가 생기면 다시 연결 |
| 2026-12-22 | 비주얼노벨은 표 데이터로 재생하고 원본 표는 수정하지 않음 | [VISUAL_NOVEL.md](VISUAL_NOVEL.md) |
| 2026-12-22 | 추가 연출은 대사 ID 기준의 별도 Overlay에 두고 `approved`만 기본 재생 | 원본에 이관되면 중복 실행하지 않음 |
| 2026-12-22 | 명령사전의 17개 명령만 지원, 메모 문구는 실행에 쓰지 않음 | 명령 추가는 명령사전 확정 후 |
| 2026-12-22 | 원본 리소스 ID 유지, 임시 파일은 `TODO_` 접두사 | 파일 이름으로 카탈로그 자동 생성 |
| 2026-12-22 | 1920×1080 임시 기준 해상도, Noto Sans KR (OFL) | 최종 해상도는 미확정 |
| 2026-12-22 | 실제 시나리오는 로컬 전용, 저장소에는 합성 샘플만 포함 | 추적 에셋은 로컬 에셋을 참조하지 않음 |
| 2026-12-22 | 원본 표를 쓸 수 없으면 이전 사본을 재생하지 않음 | PR #3 교차검수 반영 |
| 2026-12-22 | 이관 여부가 모호한 연출은 실행을 보류하고 검수자가 `rejected` 또는 `repeat`로 결정 | PR #3 교차검수 반영 |
| 2026-12-22 | 커밋과 Push 전에 `tools/check_public_safety.py`로 유출 검사 | [VISUAL_NOVEL.md](VISUAL_NOVEL.md) |
