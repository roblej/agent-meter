namespace AgentMeter.Core.OpenCode;

public sealed record OpenCodeQuotaWindow(
    string Id,
    string Label,
    int UsedPercent,
    string? Status,
    DateTimeOffset? ResetsAt)
{
    public int RemainingPercent => Math.Max(0, 100 - UsedPercent);
}

public sealed record OpenCodeUsageSnapshot(
    string? PlanType,
    IReadOnlyList<OpenCodeQuotaWindow> Windows)
{
    /// <summary>남은 비율이 가장 적은 한도(같으면 사용률이 더 높은 쪽).</summary>
    public OpenCodeQuotaWindow? MostConstrainedWindow => Windows
        .OrderBy(window => window.RemainingPercent)
        .ThenByDescending(window => window.UsedPercent)
        .FirstOrDefault();

    public int HeadlineRemainingPercent => MostConstrainedWindow?.RemainingPercent ?? 100;

    public int HeadlineUsedPercent => Math.Max(0, 100 - HeadlineRemainingPercent);

    public int? RollingRemainingPercent => RemainingPercent("rolling");

    public int? WeeklyRemainingPercent => RemainingPercent("weekly");

    public int? MonthlyRemainingPercent => RemainingPercent("monthly");

    private int? RemainingPercent(string id) => Windows
        .FirstOrDefault(window => window.Id == id)?.RemainingPercent;
}

public static class OpenCodeErrors
{
    public static UsageException CredentialsNotFound() => new(
        UsageErrorKind.NotInstalled,
        "OpenCode 로그인 정보를 찾지 못했습니다. 터미널에서 opencode auth login을 실행해 주세요.");

    public static UsageException Unauthorized() => new(
        UsageErrorKind.Unauthorized,
        "OpenCode 인증이 만료되었습니다. 터미널에서 opencode auth login을 실행해 다시 로그인해 주세요.");

    public static UsageException RateLimited() => new(
        UsageErrorKind.RateLimited,
        "요청이 너무 많아 잠시 제한되었습니다. 잠시 후 자동으로 다시 조회합니다.");

    public static UsageException Network(string message, Exception? innerException = null) => new(
        UsageErrorKind.Network,
        $"OpenCode 사용량 조회에 실패했습니다: {message}",
        message,
        innerException: innerException);

    public static UsageException Server(int statusCode, string? message) => new(
        UsageErrorKind.Server,
        string.IsNullOrEmpty(message)
            ? $"OpenCode API가 오류({statusCode})를 반환했습니다."
            : $"OpenCode API 오류 ({statusCode}): {message}",
        message,
        statusCode);

    public static UsageException InvalidResponse() => new(
        UsageErrorKind.InvalidResponse,
        "OpenCode 사용량 응답 형식을 해석하지 못했습니다.");
}
