namespace AgentMeter.Core.Codex;

public sealed record CodexDailyUsage(string StartDate, long Tokens);

public sealed record CodexRateWindow(int UsedPercent, long? WindowDurationMinutes, DateTimeOffset? ResetsAt)
{
    public int RemainingPercent => Math.Max(0, 100 - UsedPercent);

    /// <summary>예: 10080분 → "7일 한도", 300분 → "5시간 한도", 정보 없음 → "사용 한도"</summary>
    public string Label
    {
        get
        {
            if (WindowDurationMinutes is not { } minutes)
            {
                return "사용 한도";
            }
            var days = minutes / (60 * 24);
            if (days > 0)
            {
                return $"{days}일 한도";
            }
            var hours = minutes / 60;
            return hours > 0 ? $"{hours}시간 한도" : $"{minutes}분 한도";
        }
    }

    public string? ShortTag
    {
        get
        {
            if (WindowDurationMinutes is not { } minutes)
            {
                return null;
            }
            var days = minutes / (60 * 24);
            if (days > 0)
            {
                return $"{days}d";
            }
            var hours = minutes / 60;
            return hours > 0 ? $"{hours}h" : $"{minutes}m";
        }
    }
}

public sealed record CodexUsageSnapshot(
    CodexRateWindow Primary,
    CodexRateWindow? Secondary,
    string? PlanType,
    long? TodayTokens,
    long? LifetimeTokens,
    long? CurrentStreakDays,
    IReadOnlyList<CodexDailyUsage> DailyUsage)
{
    public int UsedPercent => Primary.UsedPercent;

    public int RemainingPercent => Primary.RemainingPercent;

    public string WindowLabel => Primary.Label;

    /// <summary>보조 한도(예: 주간)가 있으면 둘 중 더 빠듯한 쪽을 대표값으로 씁니다.</summary>
    public int HeadlineRemainingPercent => Secondary is null
        ? Primary.RemainingPercent
        : Math.Min(Primary.RemainingPercent, Secondary.RemainingPercent);
}

public static class CodexErrors
{
    public static UsageException NotFound() => new(
        UsageErrorKind.NotInstalled,
        "Codex CLI를 찾지 못했습니다. Codex CLI 설치(npm install -g @openai/codex) 또는 CODEX_PATH 설정을 확인해 주세요.");

    public static UsageException LaunchFailed(string message) => new(
        UsageErrorKind.LaunchFailed,
        $"Codex 사용량 조회를 시작하지 못했습니다: {message}",
        message);

    public static UsageException TimedOut() => new(
        UsageErrorKind.TimedOut,
        "Codex 사용량 응답 시간이 초과되었습니다.");

    public static UsageException Server(string message) => new(
        UsageErrorKind.Server,
        $"Codex가 오류를 반환했습니다: {message}",
        message);

    public static UsageException InvalidResponse() => new(
        UsageErrorKind.InvalidResponse,
        "Codex 사용량 응답 형식을 해석하지 못했습니다.");
}
