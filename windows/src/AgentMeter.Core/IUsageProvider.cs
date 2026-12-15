using AgentMeter.Core.Display;

namespace AgentMeter.Core;

/// <summary>화면에 나오는 순서이기도 합니다(macOS 통합 앱과 같은 Codex → Claude → Agy → OpenCode).</summary>
public enum ProviderId
{
    Codex,
    Claude,

    /// <summary>Antigravity CLI. 개인 계정의 Gemini 한도(Gemini Models 그룹)도 여기에 나옵니다.</summary>
    Agy,

    /// <summary>OpenCode Go 사용량(5시간·주간·월간 한도).</summary>
    OpenCode,
}

/// <summary>
/// 설치·로그인 안내. 이 앱은 직접 로그인하지 않고, 각 공식 CLI 의 로그인 명령을 터미널에서 실행하도록 돕습니다.
/// </summary>
/// <param name="CliName">CLI 실행 파일 이름(예: "codex")</param>
/// <param name="NpmPackage">npm 으로 설치할 수 있으면 패키지 이름(예: "@openai/codex")</param>
/// <param name="WingetId">winget 으로 설치할 수 있으면 패키지 ID(예: "Google.AntigravityCLI")</param>
/// <param name="InstallUrl">명령으로 설치할 수 없을 때 열 설치 안내 페이지</param>
/// <param name="LoginArguments">로그인할 때 CLI 에 넘길 인자(예: "login"). 비어 있으면 CLI 만 실행합니다.</param>
/// <param name="LoginHint">터미널에 먼저 보여 줄 짧은 안내</param>
public sealed record ProviderSetup(string CliName, string? NpmPackage, string? WingetId, string? InstallUrl, string LoginArguments, string LoginHint)
{
    /// <summary>예: "codex login"</summary>
    public string LoginCommand => string.IsNullOrWhiteSpace(LoginArguments) ? CliName : $"{CliName} {LoginArguments}";
}

/// <summary>
/// 한 에이전트(Codex, Claude Code, Antigravity)의 사용량을 조회해 화면용 모델로 돌려줍니다.
/// </summary>
public interface IUsageProvider
{
    ProviderId Id { get; }

    /// <summary>짧은 이름. 예: "Claude"</summary>
    string Name { get; }

    /// <summary>팝업 제목. 예: "Claude Meter"</summary>
    string AppTitle { get; }

    ProviderSetup Setup { get; }

    /// <summary>이 PC 에 표시할 만한지(CLI 가 설치되어 있거나 로그인 정보가 있음).</summary>
    bool IsAvailable();

    /// <summary>설치된 CLI 실행 파일 경로(로그인 명령에 씀). 없으면 null.</summary>
    string? FindCli();

    /// <summary>CLI 가 설치되어 있는지(로그인 여부와 별개).</summary>
    bool IsCliInstalled() => FindCli() is not null;

    /// <summary>사용량을 조회합니다. 실패하면 <see cref="UsageException"/>을 던집니다.</summary>
    Task<MeterView> FetchAsync(CancellationToken cancellationToken = default);
}
