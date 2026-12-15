using System.Text.Json;
using AgentMeter.Core.Common;

namespace AgentMeter.Core.OpenCode;

public static class OpenCodeUsageParser
{
    private const char ByteOrderMark = (char)0xFEFF;

    /// <summary>GET https://opencode.ai/zen/go/v1/usage 응답을 읽습니다.</summary>
    public static OpenCodeUsageSnapshot ParseUsage(string json, string? planType = "Go")
    {
        using var document = JsonUtil.TryParseObject(json) ?? throw OpenCodeErrors.InvalidResponse();
        var root = document.RootElement;
        if (root.Get("usage") is not { ValueKind: JsonValueKind.Object } usage)
        {
            throw OpenCodeErrors.InvalidResponse();
        }

        var windows = new List<OpenCodeQuotaWindow>();
        AddWindow(windows, "rolling", "5시간 한도", usage.Get("rolling"));
        AddWindow(windows, "weekly", "주간 한도", usage.Get("weekly"));
        AddWindow(windows, "monthly", "월간 한도", usage.Get("monthly"));

        if (windows.Count == 0)
        {
            throw OpenCodeErrors.InvalidResponse();
        }

        return new OpenCodeUsageSnapshot(TextUtil.NonEmpty(planType), windows);
    }

    /// <summary>`opencode auth export` 출력(JSON 배열)에서 사용할 토큰을 고릅니다.</summary>
    public static string? ParseExportedCredentials(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json.TrimStart(ByteOrderMark));
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var candidates = new List<Candidate>();
            var index = 0;
            foreach (var entryElement in document.RootElement.EnumerateArray())
            {
                JsonElement? entry = entryElement;
                var matched = false;
                var isGo = false;
                foreach (var field in new[] { "integrationID", "providerId", "provider_id", "id" })
                {
                    var value = TextUtil.NonEmpty(entry.Get(field).AsString())?.ToLowerInvariant();
                    if (value == "opencode-go")
                    {
                        matched = true;
                        isGo = true;
                    }
                    else if (value == "opencode")
                    {
                        matched = true;
                    }
                }
                if (!matched)
                {
                    index++;
                    continue;
                }

                var valueNode = entry.Get("value");
                var token = TextUtil.NonEmpty(valueNode.Get("access").AsString())
                    ?? TextUtil.NonEmpty(valueNode.Get("key").AsString())
                    ?? TextUtil.NonEmpty(entry.Get("access").AsString())
                    ?? TextUtil.NonEmpty(entry.Get("key").AsString())
                    ?? TextUtil.NonEmpty(entry.Get("secret").AsString());
                if (token is not null)
                {
                    var activeFlag = entry.Get("active").AsBool();
                    if (activeFlag == false)
                    {
                        index++;
                        continue;
                    }
                    var active = activeFlag ?? false;
                    candidates.Add(new Candidate(token, active, isGo, index));
                }
                index++;
            }

            return candidates
                .OrderByDescending(candidate => candidate.Active)
                .ThenByDescending(candidate => candidate.IsGo)
                .ThenBy(candidate => candidate.Index)
                .FirstOrDefault()?.Token;
        }
    }

    /// <summary>~/.local/share/opencode/auth.json (또는 %LOCALAPPDATA%\opencode\auth.json)을 읽습니다.</summary>
    public static string? ParseAuthFile(string json)
    {
        using var document = JsonUtil.TryParseObject(json.TrimStart(ByteOrderMark));
        if (document is null)
        {
            return null;
        }

        var root = document.RootElement;
        foreach (var target in new[] { "opencode-go", "opencode" })
        {
            foreach (var property in root.EnumerateObject())
            {
                if (!property.Name.Equals(target, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                JsonElement? value = property.Value;
                var token = value.IsObject()
                    ? TextUtil.NonEmpty(value.Get("access").AsString())
                        ?? TextUtil.NonEmpty(value.Get("key").AsString())
                    : TextUtil.NonEmpty(value.AsString());
                if (token is not null)
                {
                    return token;
                }
            }
        }
        return null;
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

    private static void AddWindow(List<OpenCodeQuotaWindow> windows, string id, string label, JsonElement? payload)
    {
        var used = payload.Get("percent").AsDouble()
            ?? payload.Get("usagePercent").AsDouble()
            ?? payload.Get("usage_percent").AsDouble();
        if (used is not { } value)
        {
            return;
        }
        var resetsAt = payload.Get("resetsAt").AsString() ?? payload.Get("resets_at").AsString();
        windows.Add(new OpenCodeQuotaWindow(
            id,
            label,
            Percent.FromUtilization(value),
            TextUtil.NonEmpty(payload.Get("status").AsString()),
            IsoDate.Parse(resetsAt)));
    }

    private sealed record Candidate(string Token, bool Active, bool IsGo, int Index);
}
