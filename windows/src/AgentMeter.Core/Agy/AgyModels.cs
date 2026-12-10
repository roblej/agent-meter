using AgentMeter.Core.Common;

namespace AgentMeter.Core.Agy;

public sealed record AgyQuotaBucket(
    string Id,
    string Name,
    string? Description,
    string Window,
    double RemainingFraction,
    DateTimeOffset? ResetsAt)
{
    public int RemainingPercent => Percent.FromFraction(RemainingFraction);

    public int UsedPercent => Math.Max(0, 100 - RemainingPercent);

    public string WindowLabel => Window.ToLowerInvariant() switch
    {
        "5h" => "5시간 한도",
        "weekly" => "주간 한도",
        _ => Name,
    };
}

public sealed record AgyModelGroup(string Id, string Name, string? Description, IReadOnlyList<AgyQuotaBucket> Buckets)
{
    public int HighestUsedPercent => Buckets.Count == 0 ? 0 : Buckets.Max(bucket => bucket.UsedPercent);
}

public sealed record AgyUsageSnapshot(string? Description, IReadOnlyList<AgyModelGroup> Groups)
{
    public IEnumerable<AgyQuotaBucket> AllBuckets => Groups.SelectMany(group => group.Buckets);

    public AgyModelGroup? GeminiGroup => Groups.FirstOrDefault(group =>
        group.Name.Contains("gemini", StringComparison.OrdinalIgnoreCase)
        || group.Buckets.Any(bucket => bucket.Id.Contains("gemini", StringComparison.OrdinalIgnoreCase)));

    /// <summary>상태 표시는 항상 Gemini 그룹을 기준으로 하고, 없으면 전체 버킷을 봅니다(macOS 앱과 같음).</summary>
    private IEnumerable<AgyQuotaBucket> StatusBuckets => GeminiGroup?.Buckets ?? AllBuckets;

    public AgyQuotaBucket? HighestUsedBucket => StatusBuckets
        .OrderByDescending(bucket => bucket.UsedPercent)
        .ThenBy(bucket => bucket.RemainingFraction)
        .FirstOrDefault();

    public int HeadlineUsedPercent => HighestUsedBucket?.UsedPercent ?? 0;

    public int HeadlineRemainingPercent => Math.Max(0, 100 - HeadlineUsedPercent);

    public int? FiveHourRemainingPercent => MinRemaining("5h");

    public int? WeeklyRemainingPercent => MinRemaining("weekly");

    private int? MinRemaining(string window)
    {
        var values = StatusBuckets
            .Where(bucket => bucket.Window.Equals(window, StringComparison.OrdinalIgnoreCase))
            .Select(bucket => bucket.RemainingPercent)
            .ToList();
        return values.Count == 0 ? null : values.Min();
    }
}

public static class AgyErrors
{
    public static UsageException NotFound() => new(
        UsageErrorKind.NotInstalled,
        "agy CLI를 찾지 못했습니다. Antigravity CLI 설치 또는 AGY_PATH 설정을 확인해 주세요.");

    public static UsageException LaunchFailed(string message) => new(
        UsageErrorKind.LaunchFailed,
        $"Agy 사용량 조회를 시작하지 못했습니다: {message}",
        message);

    public static UsageException TimedOut() => new(
        UsageErrorKind.TimedOut,
        "Agy 사용량 응답 시간이 초과되었습니다.");

    public static UsageException CommandFailed(string message) => new(
        UsageErrorKind.CommandFailed,
        $"Agy가 오류를 반환했습니다: {message}",
        message);

    public static UsageException InvalidResponse() => new(
        UsageErrorKind.InvalidResponse,
        "Agy 사용량 응답 형식을 해석하지 못했습니다.");
}
