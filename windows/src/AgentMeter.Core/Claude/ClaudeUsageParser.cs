using System.Text.Json;
using AgentMeter.Core.Common;

namespace AgentMeter.Core.Claude;

public static class ClaudeUsageParser
{
    /// <summary>
    /// Claude Code 의 .credentials.json 에서 OAuth 토큰과 요금제를 읽습니다.
    /// { "claudeAiOauth": { "accessToken": ..., "subscriptionType": ... } } 와 최상위 필드 형식을 모두 받습니다.
    /// </summary>
    public static ClaudeCredentials? ParseCredentials(string json)
    {
        using var document = JsonUtil.TryParseObject(json);
        if (document is null)
        {
            return null;
        }

        var root = document.RootElement;
        var oauth = root.Get("claudeAiOauth");
        var token = TextUtil.NonEmpty(oauth.Get("accessToken").AsString())
            ?? TextUtil.NonEmpty(root.Get("accessToken").AsString());
        if (token is null)
        {
            return null;
        }

        var plan = TextUtil.NonEmpty(oauth.Get("subscriptionType").AsString())
            ?? TextUtil.NonEmpty(root.Get("subscriptionType").AsString());
        return new ClaudeCredentials(token, plan);
    }

    /// <summary>GET /api/oauth/usage 응답을 읽습니다.</summary>
    public static ClaudeUsageSnapshot ParseUsage(string json, string? planType = null)
    {
        using var document = JsonUtil.TryParseObject(json) ?? throw ClaudeErrors.InvalidResponse();
        var root = document.RootElement;

        var primaryWindows = new List<ClaudeQuotaWindow>();
        AddWindow(primaryWindows, "five_hour", "5시간 한도", root.Get("five_hour"));
        AddWindow(primaryWindows, "seven_day", "주간 한도", root.Get("seven_day"));

        var modelWindows = new List<ClaudeQuotaWindow>();
        AddWindow(modelWindows, "seven_day_sonnet", "Sonnet 주간", root.Get("seven_day_sonnet"));
        AddWindow(modelWindows, "seven_day_opus", "Opus 주간", root.Get("seven_day_opus"));

        if (primaryWindows.Count == 0 && modelWindows.Count == 0)
        {
            throw ClaudeErrors.InvalidResponse();
        }

        ClaudeExtraUsage? extraUsage = null;
        var rawExtra = root.Get("extra_usage");
        if (rawExtra.IsObject())
        {
            extraUsage = new ClaudeExtraUsage(
                rawExtra.Get("is_enabled").AsBool() ?? false,
                rawExtra.Get("monthly_limit").AsDouble(),
                rawExtra.Get("used_credits").AsDouble(),
                rawExtra.Get("utilization").AsDouble());
        }

        return new ClaudeUsageSnapshot(TextUtil.NonEmpty(planType), primaryWindows, modelWindows, extraUsage);
    }

    internal static string? ExtractServerMessage(string body)
    {
        using var document = JsonUtil.TryParseObject(body);
        if (document is null)
        {
            return null;
        }
        var root = document.RootElement;
        return root.Get("error").Get("message").AsString() ?? root.Get("message").AsString();
    }

    private static void AddWindow(List<ClaudeQuotaWindow> windows, string id, string label, JsonElement? payload)
    {
        if (payload.Get("utilization").AsDouble() is not { } utilization)
        {
            return;
        }
        windows.Add(new ClaudeQuotaWindow(
            id,
            label,
            Math.Clamp(utilization, 0, 100),
            IsoDate.Parse(payload.Get("resets_at").AsString())));
    }
}
