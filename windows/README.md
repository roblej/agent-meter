# Agent Meter for Windows

<img src="docs/icon.png" width="72" align="right" alt="Agent Meter 아이콘">

Windows 작업 표시줄에서 AI 코딩 에이전트(Codex, Claude Code, Antigravity)의 남은 사용 한도를 한 번에 확인하는 앱입니다. macOS 통합 앱(`mac/`, AgentMeter)과 같은 디자인입니다.

<img src="docs/taskbar.png" alt="작업 표시줄 표시 예시" width="380">

- **작업 표시줄 위젯**: 알림 영역(`^`) 바로 왼쪽 빈칸에 macOS 상단바 위젯과 같은 모양으로 표시합니다. 칸마다 **에이전트 로고 + 남은 %**(가장 빠듯한 한도 기준)를 쓰고, 칸 사이는 얇은 구분선으로 나눕니다.
  - 로고: 꽃 = Codex(GPT), 빛살 = Claude, 별 = Agy(Antigravity · Gemini, `5h / 7d` 두 줄)
  - 40% 이하는 주황, 15% 이하는 빨강 글자로 바뀝니다. 불러오는 중·오류일 때는 로고 대신 기호가 나옵니다.
- **세로 통합 팝업**: 위젯을 누르면 하나의 팝업에 에이전트별 구역이 세로로 쌓입니다. 구역마다 요금제 배지, 업데이트 시각, 개별 새로고침이 있고 한도 게이지, 초기화까지 남은 시간, 모델별 한도, Codex 토큰 통계, Claude 추가 사용량을 보여 줍니다. 길면 스크롤됩니다. 다른 곳을 누르거나 위젯을 다시 누르면 닫힙니다.
- **숨기기**: 팝업 아래쪽 **숨기기** 메뉴(또는 오른쪽 클릭 → 에이전트 숨기기)로 에이전트를 위젯과 팝업에서 뺄 수 있습니다(최소 1개 표시). 숨긴 에이전트는 자동 조회하지 않습니다.
- **트레이 아이콘(대체 표시)**: 작업 표시줄에 자리가 없거나(앱 아이콘이 많을 때, 세로 작업 표시줄) "작업 표시줄에 표시"를 끄면, 가장 빠듯한 남은 %를 그린 트레이 아이콘 하나로 대신 보여 줍니다.
- **한도 알림**: 절반 넘게 쓴 5시간·주간 한도가 초기화되어 다시 차면 Windows 알림을 보냅니다(아래 "한도 알림에 대해" 참고).
- **자동 갱신**: 5분마다, 그리고 절전 모드에서 깨어날 때 다시 조회합니다.
- **자동 숨김**: 설치되지 않은 에이전트는 표시하지 않습니다(설치·로그인은 "에이전트 연결" 참고).
- 라이트/다크 모드를 따르고, Windows 시작 시 자동 실행을 켤 수 있습니다.

## 요구 사항

- Windows 10 1809 이상 또는 Windows 11 (x64 / ARM64)
- 확인하려는 에이전트의 **공식 CLI에 로그인**되어 있어야 합니다(아래 "에이전트 연결" 참고).

| 에이전트 | 조회 방식 | Windows에서 찾는 위치 |
| --- | --- | --- |
| Claude Code | `%USERPROFILE%\.claude\.credentials.json`의 OAuth 토큰으로 `api.anthropic.com/api/oauth/usage` 호출 | `CLAUDE_OAUTH_TOKEN` / `CLAUDE_CODE_OAUTH_TOKEN` 환경 변수, `CLAUDE_CONFIG_DIR`, `~\.claude` |
| Codex (GPT) | `codex app-server --stdio` JSON-RPC (`account/rateLimits/read`, `account/usage/read`) | `CODEX_PATH`, npm 전역 설치(`%APPDATA%\npm`), `PATH` |
| Agy (Antigravity CLI) | `agy usage --json` | `AGY_PATH`, `%LOCALAPPDATA%\agy\bin`(공식 설치 위치), `PATH`, winget 설치 폴더 |

- **GPT**: Codex 칸이 ChatGPT 계정으로 로그인한 Codex의 5시간·주간 한도를 보여 줍니다. ChatGPT 웹 채팅 한도나 OpenAI API 요금은 아닙니다.
- **Gemini**: Agy 칸에 함께 나옵니다.
  - Google이 [2026년 6월 18일부터 개인 계정의 Gemini CLI 사용을 종료](https://developers.google.com/gemini-code-assist/docs/deprecations/code-assist-individuals)하고 [Antigravity CLI로 옮겼습니다](https://developers.googleblog.com/en/an-important-update-transitioning-gemini-cli-to-antigravity-cli/). 그래서 개인 계정의 Gemini 코딩 한도는 Antigravity 한도입니다.
  - Agy 팝업의 **Gemini Models** 구역이 그 값이고, 작업 표시줄의 Agy `5h / 7d` 숫자도 이 그룹 기준입니다.
  - 같은 구역의 **Claude and GPT models**는 Antigravity 안에서 Claude·GPT를 쓸 때의 한도로, Claude Code나 Codex 한도와는 별개입니다.
  - Gemini 앱(gemini.google.com) 채팅 한도나 Gemini API 요금은 나오지 않습니다.
- **토큰**: 로그인 정보는 **읽기만** 하고 다른 곳으로 보내지 않습니다. Claude는 macOS와 달리 키체인 대신 `.credentials.json` 파일을 읽어서 권한 창이 뜨지 않습니다.

### 에이전트 연결(로그인)

이 앱은 Anthropic·OpenAI·Google 로그인을 직접 다루지 않고, **각 공식 CLI의 로그인 명령을 터미널 창에서 실행**하도록 돕습니다. 비밀번호는 공식 CLI와 브라우저에만 입력됩니다.

- 작업 표시줄 표시 오른쪽 클릭 → **에이전트 연결** → 에이전트 선택
- 또는 팝업에 오류가 있을 때 나오는 **로그인 / 설치 후 로그인** 버튼

| 에이전트 | 설치(없을 때) | 로그인 |
| --- | --- | --- |
| Claude | `npm install -g @anthropic-ai/claude-code` | `claude` 실행 후 안내에 따라 로그인(다시 로그인은 `/login`) |
| Codex | `npm install -g @openai/codex` | `codex login` (브라우저에서 ChatGPT 계정) |
| Agy (Antigravity CLI, Gemini 포함) | `winget install Google.AntigravityCLI` (winget이 없으면 [설치 안내](https://antigravity.google/docs/cli/install)) | `agy` 실행 후 안내에 따라 Google 계정 로그인 |

- **Agy 설치:** winget 설치 창을 닫으면 로그인 창(`agy`)이 이어서 열립니다.

npm이 없으면 Node.js 설치 페이지를 엽니다. 로그인을 마치고 터미널 창을 닫으면 앱이 바로 다시 조회해 작업 표시줄에 그 에이전트가 나타납니다(또는 오른쪽 클릭 → **모두 새로고침**).

## 설치

PowerShell에서 실행합니다(관리자 권한 필요 없음).

```powershell
irm https://raw.githubusercontent.com/roblej/agent-meter/main/windows/scripts/install.ps1 | iex
```

- `%LOCALAPPDATA%\Programs\AgentMeter`에 설치하고 시작 메뉴에 **Agent Meter** 바로가기를 만듭니다.
- 다른 저장소의 릴리스를 쓰려면 실행 전에 `$env:AGENT_METER_REPO = "owner/agent-meter"`를 설정합니다.
- 제거: 저장소의 `windows\scripts\install.ps1 -Uninstall`을 실행합니다.

> 코드 서명이 없는 실행 파일이라 처음 실행할 때 SmartScreen 경고가 뜰 수 있습니다. **추가 정보 → 실행**을 누르면 됩니다.

## 사용법

| 동작 | 결과 |
| --- | --- |
| 작업 표시줄 위젯 클릭 | 통합 팝업 열기/닫기 |
| 작업 표시줄 위젯 오른쪽 클릭 | 사용량 보기, 모두 새로고침, 작업 표시줄에 표시, 시작 시 실행, 한도가 다시 차면 알림, 에이전트 숨기기, 에이전트 연결, 종료 |
| 팝업 구역의 ↻ / 아래쪽 **새로고침** | 그 에이전트만 / 표시 중인 에이전트 모두 다시 조회 |
| 팝업 아래쪽 **숨기기** / `⋯` | 에이전트 숨기기(최소 1개 표시) / 작업 표시줄 표시·시작 시 실행·한도 알림·에이전트 연결·종료 |
| (대체 표시일 때) 트레이 아이콘 클릭 / 오른쪽 클릭 | 통합 팝업 열기/닫기 / 설정 메뉴 |
| `AgentMeter.exe` 다시 실행 | 이미 실행 중이면 통합 팝업을 엽니다 |
| `AgentMeter.exe --quit` | 실행 중인 앱을 정상 종료합니다 |
| `AgentMeter.exe --test-notification` | 한도 알림 예시를 한 번 보냅니다(알림이 뜨는지 확인) |

- 설정 파일: `%APPDATA%\AgentMeter\settings.json`
- 진단 로그: `%LOCALAPPDATA%\AgentMeter\logs\agent-meter.log`(토큰 같은 비밀 값은 기록하지 않습니다)

### 작업 표시줄 표시에 대해

- Windows에는 작업 표시줄에 글자를 넣는 공식 API가 없어서, TrafficMonitor 같은 앱처럼 작업 표시줄 창 안에 투명한 작은 창을 넣는 방식을 씁니다. 작업 표시줄 자동 숨기기나 전체 화면 앱에서는 작업 표시줄과 함께 숨습니다.
- 탐색기가 다시 시작되면 1초 안에 다시 붙습니다.
- 주 모니터의 작업 표시줄에만 표시합니다.
- 작업 표시줄에 앱 아이콘이 많아 자리가 없으면 트레이 아이콘으로 바뀝니다. Windows 11은 새 트레이 아이콘을 `^`(숨겨진 아이콘) 안에 넣으므로, **설정 → 개인 설정 → 작업 표시줄 → 기타 시스템 트레이 아이콘**에서 `AgentMeter`를 켜 두면 항상 보입니다.

### 한도 알림에 대해

- **알리는 때**: 남은 비율이 **50% 이하**였던 한도가 초기화 시각이 지나 다시 차면 알립니다. 넉넉하게 남은 상태에서 초기화될 때는 알리지 않습니다.
  - 예: "Claude 한도가 다시 찼습니다 · 이제 5시간 100% 남았습니다."
  - 같은 에이전트의 한도가 함께 차면 알림 하나로 묶습니다.
- **알림 시점**: 그런 한도의 초기화 시각 30초 뒤에 그 에이전트를 바로 다시 조회하므로, 5분 자동 갱신을 기다리지 않습니다.
- **알리지 않는 경우**: 숨긴 에이전트, 앱이 꺼져 있던 동안의 초기화. 앱을 켠 뒤 처음 조회한 값은 비교 기준으로만 씁니다.
- **끄기**: 오른쪽 클릭 메뉴나 팝업 `⋯`의 **한도가 다시 차면 알림**. 다시 켜면 확인용 알림이 한 번 옵니다.
- **시작 메뉴 바로가기**: 설치형(MSIX)이 아닌 Windows 앱은 시작 메뉴 바로가기가 있어야 알림이 화면에 배너로 뜹니다. 없으면 알림 센터에만 쌓입니다. 그래서 앱이 켜질 때 시작 메뉴의 **Agent Meter** 바로가기를 이 실행 파일에 맞춰 만들거나 고칩니다.
- **알림이 안 보이면**: `AgentMeter.exe --test-notification`으로 확인합니다. 그래도 안 뜨면 **설정 → 시스템 → 알림**에서 방해 금지가 꺼져 있는지, Agent Meter 알림이 켜져 있는지 확인합니다.

## 개발

[.NET 10 SDK](https://dotnet.microsoft.com/download)가 필요합니다.

```powershell
winget install Microsoft.DotNet.SDK.10
```

```powershell
dotnet test windows/AgentMeter.slnx
```

```powershell
dotnet run --project windows/src/AgentMeter.App -- --show-popup
```

CLI가 설치되지 않은 PC에서 세 에이전트 화면을 모두 보려면 가짜 데이터로 실행합니다. `AGENT_METER_THEME=dark`(팝업), `AGENT_METER_TASKBAR_THEME=dark`(작업 표시줄 글자색)로 테마를 고정할 수 있습니다.

```powershell
dotnet run --project windows/src/AgentMeter.App -- --demo --show-popup=codex
```

데모 모드에서 `AGENT_METER_DEMO_REFILL=1`을 설정하면 Codex 5시간 한도(8% 남음)가 실행 45초 뒤 초기화됩니다. 약 75초 뒤 한도 알림이 오는지 확인할 수 있습니다.

```powershell
$env:AGENT_METER_DEMO_REFILL = "1"; dotnet run --project windows/src/AgentMeter.App -- --demo
```

배포용 zip 만들기(`windows/dist/`):

```powershell
./windows/scripts/publish.ps1 -Runtime x64,arm64
```

배포 ZIP에는 .NET 런타임이 포함되어 별도 런타임 설치 없이 실행할 수 있습니다. ZIP의 `licenses/`에는 빌드에 사용된 런타임 패키지의 라이선스와 제3자 고지가 들어 있습니다.

### 구조

```
windows/
  AgentMeter.slnx
  src/AgentMeter.Core/        # 모델 · 파서 · 조회 클라이언트 (UI 의존성 없음, macOS 코드와 1:1 대응)
    Claude/ Codex/ Agy/       #   에이전트별 Swift 코드를 옮긴 부분
    Display/                  #   팝업·트레이용 공통 화면 모델과 포맷터
  src/AgentMeter.App/         # WPF 앱
    Taskbar/                  #   작업 표시줄 표시(작업 표시줄 안의 투명 창)
    Tray/                     #   대체 표시용 트레이 아이콘(NotifyIcon)
    Windows/                  #   세로 통합 팝업
    Infrastructure/           #   설정, 로그, 시작 시 실행, Windows 알림(ToastNotifier), 시작 메뉴 바로가기
  tests/AgentMeter.Core.Tests/ # Swift 테스트를 옮긴 xUnit 테스트 + Windows 동작 테스트
  scripts/                    # publish.ps1, install.ps1, generate-assets.ps1
```

- 파서와 문구는 macOS 앱과 같게 유지합니다. macOS 쪽 파서를 고치면 `AgentMeter.Core`의 같은 파일과 테스트도 같이 고쳐 주세요.
- 팝업 헤더 아이콘은 각 macOS 앱의 `Resources/AppIcon-source.png`를 잘라 만든 것입니다. 아이콘을 바꾸면 `windows/scripts/generate-assets.ps1`을 다시 실행합니다.

### macOS 버전과 다른 점

화면 구성(상단바 위젯 · 세로 통합 팝업 · 숨기기 메뉴)은 macOS 통합 앱(`mac/Sources/AgentMeter/MenuContentView.swift`, `StatusBarRenderer.swift`)을 따릅니다. 바뀌는 점은 아래와 같습니다.

- 메뉴 막대 대신 작업 표시줄 빈칸에 표시하고, 자리가 없으면 남은 %를 그린 트레이 아이콘으로 대신합니다.
- Windows 작업 표시줄은 색을 쓸 수 있어, 남은 양이 적으면 숫자를 주황·빨강으로 바꿉니다.
- 공식 CLI 설치·로그인을 터미널에서 시작하는 "에이전트 연결" 메뉴를 추가했습니다(Agy 는 winget 으로 설치).
- 절반 넘게 쓴 한도가 다시 차면 Windows 알림을 보냅니다(macOS 판에는 없음).
- Codex 응답에 보조 한도(`secondary`, 예: 주간)가 있으면 함께 보여 주고, 대표 숫자는 둘 중 더 빠듯한 값을 씁니다.
- Codex `account/usage/read`만 실패하면 한도는 그대로 보여 주고 토큰 통계만 `-`로 둡니다.
- Agy 출력에 로그 줄과 여러 줄 JSON이 섞여 있어도 읽습니다.
