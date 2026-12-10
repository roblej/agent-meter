using System.Globalization;
using System.Text.Json;
using AgentMeter.Core.Common;

namespace AgentMeter.Core.Codex;

public static class CodexProtocolParser
{
    /// <summary>
    /// account/rateLimits/read 와 account/usage/read 결과로 스냅샷을 만듭니다.
    /// usageResult 가 null 이면(사용량 API 를 지원하지 않는 버전 등) 토큰 통계는 비워 둡니다.
    /// </summary>
    /// <param name="now">오늘 날짜 계산 기준 시각(테스트용).</param>
    /// <param name="timeZone">일일 사용량 날짜 기준 시간대. 기본값은 OpenAI 집계 기준인 미국 태평양 시간입니다.</param>
    public static CodexUsageSnapshot MakeSnapshot(
        JsonElement rateLimitsResult,
        JsonElement? usageResult,
        DateTimeOffset? now = null,
        TimeZoneInfo? timeZone = null)
    {
        var rateLimit = PreferredRateLimit(rateLimitsResult);
        var primary = ParseWindow(rateLimit.Get("primary")) ?? throw CodexErrors.InvalidResponse();
        var secondary = ParseWindow(rateLimit.Get("secondary"));

        var summary = usageResult.Get("summary");
        var dailyUsage = new List<CodexDailyUsage>();
        if (usageResult.Get("dailyUsageBuckets") is { ValueKind: JsonValueKind.Array } rows)
        {
            foreach (var row in rows.EnumerateArray())
            {
                JsonElement? item = row;
                var startDate = item.Get("startDate").AsString();
                var tokens = item.Get("tokens").AsInt64();
                if (startDate is not null && tokens is not null)
                {
                    dailyUsage.Add(new CodexDailyUsage(startDate, tokens.Value));
                }
            }
        }
        var sorted = dailyUsage.OrderBy(day => day.StartDate, StringComparer.Ordinal).ToList();

        long? todayTokens = null;
        if (usageResult is not null)
        {
            var zone = timeZone ?? PacificTimeZone.Value;
            var todayKey = TimeZoneInfo.ConvertTime(now ?? DateTimeOffset.UtcNow, zone)
                .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            todayTokens = sorted.FirstOrDefault(day => day.StartDate == todayKey)?.Tokens ?? 0;
        }

        return new CodexUsageSnapshot(
            primary,
            secondary,
            TextUtil.NonEmpty(rateLimit.Get("planType").AsString()),
            todayTokens,
            summary.Get("lifetimeTokens").AsInt64(),
            summary.Get("currentStreakDays").AsInt64(),
            sorted.TakeLast(14).ToList());
    }

    private static JsonElement? PreferredRateLimit(JsonElement result)
    {
        var codexBucket = result.Get("rateLimitsByLimitId").Get("codex");
        if (codexBucket.IsObject())
        {
            return codexBucket;
        }
        var rateLimits = result.Get("rateLimits");
        return rateLimits.IsObject() ? rateLimits : null;
    }

    private static CodexRateWindow? ParseWindow(JsonElement? window)
    {
        if (window.Get("usedPercent").AsInt64() is not { } usedPercent)
        {
            return null;
        }
        return new CodexRateWindow(
            (int)Math.Clamp(usedPercent, 0, 100),
            window.Get("windowDurationMins").AsInt64(),
            IsoDate.FromUnixSeconds(window.Get("resetsAt").AsInt64()));
    }

    private static readonly Lazy<TimeZoneInfo> PacificTimeZone = new(() =>
    {
        foreach (var id in new[] { "America/Los_Angeles", "Pacific Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
            }
        }
        return TimeZoneInfo.CreateCustomTimeZone("Pacific", TimeSpan.FromHours(-8), "Pacific", "Pacific");
    });
}
