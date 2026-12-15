using System.Text.Json;
using AgentMeter.Core.Common;

namespace AgentMeter.Core.Codex;

public static class CodexProtocolParser
{
    /// <summary>account/rateLimits/read 결과로 스냅샷을 만듭니다.</summary>
    public static CodexUsageSnapshot MakeSnapshot(JsonElement rateLimitsResult)
    {
        var rateLimit = PreferredRateLimit(rateLimitsResult);
        var primary = ParseWindow(rateLimit.Get("primary")) ?? throw CodexErrors.InvalidResponse();
        var secondary = ParseWindow(rateLimit.Get("secondary"));

        return new CodexUsageSnapshot(
            primary,
            secondary,
            TextUtil.NonEmpty(rateLimit.Get("planType").AsString()));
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
}
