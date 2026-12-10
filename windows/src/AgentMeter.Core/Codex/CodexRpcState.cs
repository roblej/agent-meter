using System.Globalization;
using System.Text.Json;
using AgentMeter.Core.Common;

namespace AgentMeter.Core.Codex;

[Flags]
internal enum CodexRpcAction
{
    None = 0,

    /// <summary>initialize 응답을 받았으니 initialized 알림과 조회 요청을 보내야 합니다.</summary>
    SendUsageRequests = 1,

    /// <summary>필요한 응답을 모두 받았습니다.</summary>
    Completed = 2,

    /// <summary>복구할 수 없는 오류를 받았습니다.</summary>
    Failed = 4,
}

/// <summary>
/// codex app-server 의 줄 단위 JSON-RPC 응답을 따라가는 상태 기계입니다.
/// 프로세스 입출력과 분리해 두어 테스트에서 줄을 직접 넣어 볼 수 있습니다.
/// </summary>
internal sealed class CodexRpcState
{
    public const int InitializeId = 1;
    public const int RateLimitsId = 2;
    public const int UsageId = 3;

    public bool Initialized { get; private set; }

    public JsonElement? RateLimits { get; private set; }

    public JsonElement? Usage { get; private set; }

    /// <summary>initialize 또는 rateLimits 요청이 실패한 이유.</summary>
    public string? FatalError { get; private set; }

    /// <summary>usage 요청만 실패한 이유(한도 정보는 보여 줄 수 있음).</summary>
    public string? UsageError { get; private set; }

    /// <summary>id 없이 온 오류 등, 시간 초과 시 참고로 보여 줄 마지막 오류.</summary>
    public string? LastError { get; private set; }

    public CodexRpcAction Consume(string line)
    {
        var action = CodexRpcAction.None;
        var trimmed = line.Trim();
        if (trimmed.Length == 0 || trimmed[0] != '{')
        {
            return action;
        }

        using (var document = JsonUtil.TryParseObject(trimmed))
        {
            if (document is null)
            {
                return action;
            }

            var root = document.RootElement;
            var id = ReadId(root);

            if (root.Get("error") is { } error)
            {
                var message = TextUtil.NonEmpty(((JsonElement?)error).Get("message").AsString()) ?? error.GetRawText();
                LastError = message;
                switch (id)
                {
                    case InitializeId:
                    case RateLimitsId:
                        FatalError = message;
                        break;
                    case UsageId:
                        UsageError = message;
                        break;
                }
            }

            var result = root.Get("result");
            if (id == InitializeId && result is not null && !Initialized)
            {
                Initialized = true;
                action |= CodexRpcAction.SendUsageRequests;
            }
            else if (id == RateLimitsId && result.IsObject())
            {
                RateLimits = result!.Value.Clone();
            }
            else if (id == UsageId && result.IsObject())
            {
                Usage = result!.Value.Clone();
            }
        }

        if (FatalError is not null)
        {
            action |= CodexRpcAction.Failed;
        }
        else if (RateLimits is not null && (Usage is not null || UsageError is not null))
        {
            action |= CodexRpcAction.Completed;
        }
        return action;
    }

    public static string InitializeMessage(string version) => JsonSerializer.Serialize(new Dictionary<string, object?>
    {
        ["id"] = InitializeId,
        ["method"] = "initialize",
        ["params"] = new Dictionary<string, object?>
        {
            ["clientInfo"] = new Dictionary<string, object?>
            {
                ["name"] = "agent-meter",
                ["title"] = "Agent Meter",
                ["version"] = version,
            },
        },
    });

    public static IEnumerable<string> UsageRequestMessages()
    {
        yield return JsonSerializer.Serialize(new Dictionary<string, object?> { ["method"] = "initialized" });
        yield return JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = RateLimitsId,
            ["method"] = "account/rateLimits/read",
            ["params"] = null,
        });
        yield return JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = UsageId,
            ["method"] = "account/usage/read",
            ["params"] = null,
        });
    }

    private static int? ReadId(JsonElement root)
    {
        if (!root.TryGetProperty("id", out var id))
        {
            return null;
        }
        return id.ValueKind switch
        {
            JsonValueKind.Number when id.TryGetInt32(out var number) => number,
            JsonValueKind.String when int.TryParse(id.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) => number,
            _ => null,
        };
    }
}
