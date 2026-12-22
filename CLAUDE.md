# Claude Code 지침

언어, Git, PR, 보안을 포함한 공통 규칙은 아래 파일을 따릅니다. 이 문서에는 Claude Code에만 해당하는 내용만 둡니다.

@AGENTS.md

## Claude Code 전용

- 역할은 확정된 프롬프트의 구현과 자동 테스트입니다. 설계 교차검수는 Claude 일반 채팅이 담당합니다.
- 작업 전 `docs/PROGRESS.md`와 `docs/OPEN_ISSUES.md`를 확인합니다.
- Unity MCP 도구를 쓰기 전에 연결된 인스턴스가 Soulstake인지 확인합니다.
- MCP로 만든 임시 GameObject와 에셋은 검증 후 삭제하고 씬이 원래 상태인지 확인합니다.
- Unity Editor를 임의로 종료하지 않습니다.
- MCP 등록은 `--scope local`만 사용하고 `.mcp.json`을 커밋하지 않습니다.
