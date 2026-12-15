using AgentMeter.Core.Common;

namespace AgentMeter.Core.Claude;

public sealed record ClaudeQuotaWindow(string Id, string Label, double Utilization, DateTimeOffset? ResetsAt)
{
    public int UsedPercent => Percent.FromUtilization(Utilization);

    public int RemainingPercent => Math.Max(0, 100 - UsedPercent);
}

public sealed record ClaudeExtraUsage(bool IsEnabled, double? MonthlyLimit, double? UsedCredits, double? Utilization)
{
    public int? UsedPercent => Utilization is { } value ? Percent.FromUtilization(value) : null;
}

public sealed record ClaudeUsageSnapshot(
    string? PlanType,
    IReadOnlyList<ClaudeQuotaWindow> PrimaryWindows,
    IReadOnlyList<ClaudeQuotaWindow> ModelWindows,
    ClaudeExtraUsage? ExtraUsage)
{
    public IEnumerable<ClaudeQuotaWindow> AllWindows => PrimaryWindows.Concat(ModelWindows);

    /// <summary>남은 비율이 가장 적은 한도(같으면 사용률이 더 높은 쪽).</summary>
    public ClaudeQuotaWindow? MostConstrainedWindow => AllWindows
        .OrderBy(window => window.RemainingPercent)
        .ThenByDescending(window => window.Utilization)
        .FirstOrDefault();

    public int HeadlineRemainingPercent => MostConstrainedWindow?.RemainingPercent ?? 100;

    public int HeadlineUsedPercent => Math.Max(0, 100 - HeadlineRemainingPercent);

    public int? FiveHourRemainingPercent => PrimaryWindows
        .FirstOrDefault(window => window.Id == "five_hour")?.RemainingPercent;

    public int? WeeklyRemainingPercent => PrimaryWindows
        .FirstOrDefault(window => window.Id == "seven_day")?.RemainingPercent;
}

public sealed record ClaudeCredentials(string AccessToken, string? SubscriptionType);

public static class ClaudeErrors
{
    public static UsageException CredentialsNotFound() => new(
        UsageErrorKind.NotInstalled,
        "Claude Code 로그인 정보를 찾지 못했습니다. 터미널에서 claude 로그인을 확인해 주세요.");

    public static UsageException Unauthorized() => new(
        UsageErrorKind.Unauthorized,
        "Claude Code 인증이 만료되었습니다. 터미널에서 claude를 실행해 다시 로그인해 주세요.");

    public static UsageException RateLimited() => new(
        UsageErrorKind.RateLimited,
        "요청이 너무 많아 잠시 제한되었습니다. 잠시 후 자동으로 다시 조회합니다.");

    public static UsageException Network(string message, Exception? innerException = null) => new(
        UsageErrorKind.Network,
        $"Claude 사용량 조회에 실패했습니다: {message}",
        message,
        innerException: innerException);

    public static UsageException Server(int statusCode, string? message) => new(
        UsageErrorKind.Server,
        string.IsNullOrEmpty(message)
            ? $"Claude API가 오류({statusCode})를 반환했습니다."
            : $"Claude API 오류 ({statusCode}): {message}",
        message,
        statusCode);

    public static UsageException InvalidResponse() => new(
        UsageErrorKind.InvalidResponse,
        "Claude 사용량 응답 형식을 해석하지 못했습니다.");
}
