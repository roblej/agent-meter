# Agent Meter

메뉴 막대(트레이)에서 AI 코딩 에이전트(Codex, Claude Code, Antigravity)의 사용량과 남은 한도를 한 번에 확인하는 앱입니다.

## 저장소 구성

| 플랫폼 | 디렉터리 | 설명 |
| --- | --- | --- |
| **macOS** | [`mac/`](mac/) | 통합 네이티브 Swift 메뉴 막대 앱 (`AgentMeter`) |
| **Windows** | [`windows/`](windows/) | 작업 표시줄에 표시하는 .NET(WPF) 앱 (`AgentMeter`) ([README](windows/README.md)) |

## 주요 기능 (macOS)

- **단일 통합 메뉴 막대 위젯**: Codex, Claude, Agy 중 원하는 항목을 **1개~3개** 선택해 상단 메뉴 막대에 하나의 클릭 가능한 위젯으로 나란히 표시합니다 (최소 1개 유지).
- **세로 통합 팝오버**: 상단바 위젯을 클릭하면 숨기지 않은 에이전트들의 상세 한도가 세로로 한눈에 표시됩니다.
- **에이전트 숨기기**: 팝오버 하단 **숨기기** 메뉴에서 사용하지 않는 에이전트를 끄면 상단바와 상세 화면 모두에서 숨겨지며 백그라운드 조회도 중단됩니다.
- **에이전트별 상세 지표**:
  - **Codex**: 한도 사용률/남은 비율, 초기화 남은 시간, 일일/누적 토큰, 연속 사용일
  - **Claude**: 5시간/주간 한도, 모델별 주간 한도(Sonnet/Opus), 추가 사용량(Extra Usage) 상태
  - **Agy**: Antigravity(`agy`) 모델 그룹별 5시간/주간 한도 사용률 및 남은 비율

## 요구 사항

- macOS 13 이상 (Apple Silicon / Intel 공용 바이너리)
- 사용하는 에이전트 CLI 로그인 (`codex`, `claude`, `agy`)

## 설치 및 실행

GitHub Releases에 미리 빌드된 앱 바이너리를 내려받아 `~/Applications`에 설치하므로 Xcode가 필요하지 않습니다.

```bash
curl -fsSL https://raw.githubusercontent.com/roblej/agent-meter/main/mac/scripts/install.sh | zsh
```

> **키체인 접근 안내**: Claude가 활성화된 상태에서 최초 조회 시 macOS에서 `Claude Code-credentials` 키체인 접근 허용 팝업이 표시될 수 있습니다. Codex(`codex app-server`)·Agy(`agy usage --json`)와 달리 Claude Code CLI는 비대화형 한도 조회 명령을 제공하지 않아, `AgentMeter`가 macOS 키체인에 저장된 Claude Code OAuth 토큰을 읽기 전용으로 가져와 Anthropic 공식 한도 API(`api.anthropic.com`)를 직접 호출하기 때문입니다. 요청 앱이 `AgentMeter`인지 확인한 뒤 **항상 허용**을 선택해 주세요. Claude를 사용하지 않는 경우 팝오버 하단 **숨기기** 메뉴에서 Claude를 숨기면 키체인 접근이 발생하지 않습니다.

## 로컬 빌드 및 테스트

```bash
make -C mac test
make -C mac app
make -C mac run
```

## Windows

[`windows/`](windows/)의 Windows 앱은 작업 표시줄의 알림 영역 왼쪽 빈칸에 에이전트별 남은 %를 표시하고, 누르면 macOS 앱과 같은 세로 통합 팝업을 엽니다. 절반 넘게 쓴 5시간·주간 한도가 다시 차면 Windows 알림을 보내고, 각 공식 CLI의 설치·로그인을 시작하는 **에이전트 연결** 메뉴도 있습니다. 요구 사항과 동작 방식은 [windows/README.md](windows/README.md)를 참고하세요.

```powershell
irm https://raw.githubusercontent.com/roblej/agent-meter/main/windows/scripts/install.ps1 | iex
```

## 릴리스 배포

`v*` 태그(예: `v0.3.1`)를 푸시하거나 GitHub Actions의 `Release` 워크플로를 수동 실행하면 macOS용 Universal `AgentMeter-mac.dmg`와 Windows용 `AgentMeter-win-x64.zip`·`AgentMeter-win-arm64.zip`을 자동 빌드해 GitHub Releases에 업로드합니다.

macOS에서 수동 설치하려면 DMG를 열고 `AgentMeter.app`을 Applications 폴더로 드래그하세요.
