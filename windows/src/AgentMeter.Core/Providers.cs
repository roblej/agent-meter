using System.Globalization;
using AgentMeter.Core.Agy;
using AgentMeter.Core.Claude;
using AgentMeter.Core.Codex;
using AgentMeter.Core.Common;
using AgentMeter.Core.Display;
using AgentMeter.Core.OpenCode;

namespace AgentMeter.Core;

/// <summary>각 에이전트의 설치·로그인 안내(터미널에서 실행할 공식 명령).</summary>
public static class ProviderSetups
{
    public static readonly ProviderSetup Claude = new(
        "claude",
        "@anthropic-ai/claude-code",
        null,
        null,
        "",
        "Claude Code가 열리면 안내에 따라 로그인하세요. 이미 로그인되어 있으면 /login 으로 다시 로그인할 수 있습니다. 끝나면 이 창을 닫으세요.");

    public static readonly ProviderSetup Codex = new(
        "codex",
        "@openai/codex",
        null,
        null,
        "login",
        "브라우저가 열리면 ChatGPT 계정으로 로그인하세요. 끝나면 이 창을 닫으세요.");

    /// <summary>
    /// Antigravity CLI. Windows 공식 설치: winget install Google.AntigravityCLI (agy.exe 는 %LOCALAPPDATA%\agy\bin).
    /// Google 이 2026-06 부터 개인 계정의 Gemini CLI 를 Antigravity CLI 로 옮겼으므로, 개인 Gemini 한도도 여기서 봅니다.
    /// </summary>
    public static readonly ProviderSetup Agy = new(
        "agy",
        null,
        "Google.AntigravityCLI",
        "https://antigravity.google/docs/cli/install",
        "",
        "Antigravity CLI가 열리면 안내에 따라 Google 계정으로 로그인하세요. 로그인 뒤 /usage 로 한도를 볼 수 있습니다. /quit 으로 나간 다음 이 창을 닫으세요.");

    public static readonly ProviderSetup OpenCode = new(
        "opencode",
        "opencode-ai",
        null,
        "https://opencode.ai",
        "auth login",
        "OpenCode CLI가 열리면 안내에 따라 로그인하세요. 이미 로그인되어 있으면 opencode auth login 으로 다시 로그인할 수 있습니다. 끝나면 이 창을 닫으세요.");
}

public sealed class ClaudeProvider(ClaudeUsageClient? client = null) : IUsageProvider
{
    private readonly ClaudeUsageClient _client = client ?? new ClaudeUsageClient();

    public ProviderId Id => ProviderId.Claude;

    public string Name => "Claude";

    public string AppTitle => "Claude Meter";

    public ProviderSetup Setup => ProviderSetups.Claude;

    public bool IsAvailable() => _client.HasCredentials() || FindCli() is not null;

    public string? FindCli() =>
        ExecutableLocator.FindOnPath("claude")
        ?? ExecutableLocator.FirstExisting(
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "claude.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm", "claude.cmd"),
        ]);

    public async Task<MeterView> FetchAsync(CancellationToken cancellationToken = default) =>
        MeterMapper.FromClaude(await _client.FetchAsync(cancellationToken).ConfigureAwait(false));
}

public sealed class CodexProvider(CodexUsageClient? client = null) : IUsageProvider
{
    private readonly CodexUsageClient _client = client ?? new CodexUsageClient();

    public ProviderId Id => ProviderId.Codex;

    public string Name => "Codex";

    public string AppTitle => "Codex Meter";

    public ProviderSetup Setup => ProviderSetups.Codex;

    public bool IsAvailable() => _client.IsInstalled();

    public string? FindCli() => CodexUsageClient.Locate()?.Path;

    public async Task<MeterView> FetchAsync(CancellationToken cancellationToken = default) =>
        MeterMapper.FromCodex(await _client.FetchAsync(cancellationToken).ConfigureAwait(false));
}

public sealed class AgyProvider(AgyUsageClient? client = null) : IUsageProvider
{
    private readonly AgyUsageClient _client = client ?? new AgyUsageClient();

    public ProviderId Id => ProviderId.Agy;

    public string Name => "Agy";

    public string AppTitle => "Agy Meter";

    public ProviderSetup Setup => ProviderSetups.Agy;

    public bool IsAvailable() => _client.IsInstalled();

    public string? FindCli() => AgyUsageClient.Locate();

    public async Task<MeterView> FetchAsync(CancellationToken cancellationToken = default) =>
        MeterMapper.FromAgy(await _client.FetchAsync(cancellationToken).ConfigureAwait(false));
}

public sealed class OpenCodeProvider(OpenCodeUsageClient? client = null) : IUsageProvider
{
    private readonly OpenCodeUsageClient _client = client ?? new OpenCodeUsageClient();

    public ProviderId Id => ProviderId.OpenCode;

    public string Name => "OpenCode";

    public string AppTitle => "OpenCode Meter";

    public ProviderSetup Setup => ProviderSetups.OpenCode;

    public bool IsAvailable() => FindCli() is not null || _client.HasCredentials();

    public string? FindCli() => OpenCodeUsageClient.Locate();

    public async Task<MeterView> FetchAsync(CancellationToken cancellationToken = default) =>
        MeterMapper.FromOpenCode(await _client.FetchAsync(cancellationToken).ConfigureAwait(false));
}

/// <summary>에이전트별 스냅샷을 공통 화면 모델로 바꿉니다. 문구는 macOS 앱과 맞췄습니다.</summary>
public static class MeterMapper
{
    public static MeterView FromClaude(ClaudeUsageSnapshot snapshot)
    {
        var sections = new List<MeterSection>();
        if (snapshot.PrimaryWindows.Count > 0)
        {
            sections.Add(new MeterSection("전체 사용 한도", snapshot.PrimaryWindows.Select(ToGauge).ToList()));
        }
        if (snapshot.ModelWindows.Count > 0)
        {
            sections.Add(new MeterSection("모델별 주간 한도", snapshot.ModelWindows.Select(ToGauge).ToList()));
        }

        var notes = new List<MeterNote>();
        if (snapshot.ExtraUsage is { IsEnabled: true } extra)
        {
            notes.Add(new MeterNote(MetricIcon.Plus, "추가 사용량(Extra Usage) 활성화됨", ExtraUsageDetail(extra)));
        }

        var summaryWindows = snapshot.PrimaryWindows.Count > 0 ? snapshot.PrimaryWindows : snapshot.ModelWindows;
        IReadOnlyList<(string Label, int Percent)>? stacked =
            snapshot.FiveHourRemainingPercent is { } fiveHour && snapshot.WeeklyRemainingPercent is { } weekly
                ? [("5h", fiveHour), ("7d", weekly)]
                : null;

        return new MeterView
        {
            PlanBadge = TextUtil.NonEmpty(snapshot.PlanType)?.ToUpperInvariant(),
            Sections = sections,
            Notes = notes,
            HeadlineRemainingPercent = snapshot.HeadlineRemainingPercent,
            Summary = string.Join(" · ", summaryWindows.Select(window => $"{MeterText.ShortLabel(window.Label)} {window.RemainingPercent}%")),
            StackedReadout = stacked,
        };

        static MeterGauge ToGauge(ClaudeQuotaWindow window) => new(window.Label, window.RemainingPercent, window.ResetsAt);
    }

    public static MeterView FromCodex(CodexUsageSnapshot snapshot)
    {
        var windows = new List<CodexRateWindow> { snapshot.Primary };
        if (snapshot.Secondary is not null)
        {
            windows.Add(snapshot.Secondary);
        }
        var ordered = windows.OrderBy(window => window.WindowDurationMinutes ?? long.MaxValue).ToList();
        IReadOnlyList<(string Label, int Percent)>? stacked = ordered.Count >= 2
            ? ordered.Take(2).Select(window => (window.ShortTag ?? MeterText.ShortLabel(window.Label), window.RemainingPercent)).ToList()
            : null;

        return new MeterView
        {
            PlanBadge = TextUtil.NonEmpty(snapshot.PlanType)?.ToUpperInvariant(),
            Sections = [new MeterSection("사용 한도", ordered.Select(window => new MeterGauge(window.Label, window.RemainingPercent, window.ResetsAt)).ToList(), Prominent: true)],
            HeadlineRemainingPercent = snapshot.HeadlineRemainingPercent,
            Summary = string.Join(" · ", ordered.Select(window => $"{MeterText.ShortLabel(window.Label)} {window.RemainingPercent}%")),
            StackedReadout = stacked,
        };
    }

    public static MeterView FromAgy(AgyUsageSnapshot snapshot)
    {
        var sections = snapshot.Groups
            .Select(group => new MeterSection(
                group.Name,
                group.Buckets.Select(bucket => new MeterGauge(bucket.WindowLabel, bucket.RemainingPercent, bucket.ResetsAt)).ToList(),
                group.Description))
            .ToList();

        var parts = new List<string>();
        if (snapshot.FiveHourRemainingPercent is { } fiveHour)
        {
            parts.Add($"5시간 {fiveHour}%");
        }
        if (snapshot.WeeklyRemainingPercent is { } weekly)
        {
            parts.Add($"주간 {weekly}%");
        }
        var summary = parts.Count > 0 ? string.Join(" · ", parts) : $"{snapshot.HeadlineRemainingPercent}%";
        if (parts.Count > 0 && snapshot.GeminiGroup is not null)
        {
            summary = "Gemini " + summary;
        }

        // macOS 상단바와 같이 5시간·주간이 모두 있으면 두 줄, 5시간만 있으면 "5h NN%" 로 보여 줍니다.
        IReadOnlyList<(string Label, int Percent)>? stacked = null;
        string? compactText = null;
        if (snapshot.FiveHourRemainingPercent is { } five && snapshot.WeeklyRemainingPercent is { } week)
        {
            stacked = [("5h", five), ("7d", week)];
        }
        else if (snapshot.FiveHourRemainingPercent is { } fiveOnly)
        {
            compactText = $"5h {fiveOnly}%";
        }

        return new MeterView
        {
            InfoTitle = snapshot.Description is null ? null : "Antigravity 한도 안내",
            InfoText = snapshot.Description,
            Sections = sections,
            HeadlineRemainingPercent = snapshot.HeadlineRemainingPercent,
            Summary = summary,
            StackedReadout = stacked,
            CompactText = compactText,
        };
    }

    public static MeterView FromOpenCode(OpenCodeUsageSnapshot snapshot)
    {
        var sections = new List<MeterSection>();
        if (snapshot.Windows.Count > 0)
        {
            sections.Add(new MeterSection(
                "전체 사용 한도",
                snapshot.Windows.Select(window => new MeterGauge(window.Label, window.RemainingPercent, window.ResetsAt)).ToList()));
        }

        IReadOnlyList<(string Label, int Percent)>? stacked =
            snapshot.RollingRemainingPercent is { } rolling && snapshot.WeeklyRemainingPercent is { } weekly
                ? [("5h", rolling), ("7d", weekly)]
                : null;

        return new MeterView
        {
            PlanBadge = TextUtil.NonEmpty(snapshot.PlanType)?.ToUpperInvariant(),
            Sections = sections,
            HeadlineRemainingPercent = snapshot.HeadlineRemainingPercent,
            Summary = string.Join(" · ", snapshot.Windows.Select(window => $"{MeterText.ShortLabel(window.Label)} {window.RemainingPercent}%")),
            StackedReadout = stacked,
        };
    }

    private static string? ExtraUsageDetail(ClaudeExtraUsage extra)
    {
        if (extra.UsedCredits is { } used && extra.MonthlyLimit is { } limit)
        {
            return string.Format(CultureInfo.InvariantCulture, "사용 {0:0.00} / 한도 {1:0.00}", used, limit);
        }
        return extra.UsedPercent is { } percent ? $"{percent}% 사용" : null;
    }
}
