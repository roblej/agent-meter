using System.Text.Json;
using AgentMeter.Core.Common;

namespace AgentMeter.Core.Agy;

public static class AgyUsageParser
{
    private const char ByteOrderMark = (char)0xFEFF;

    /// <summary>`agy usage --json` 출력(앞에 로그 줄이 섞여 있어도 됨)을 읽습니다.</summary>
    public static AgyUsageSnapshot Parse(string output)
    {
        using var document = DecodeRoot(output) ?? throw AgyErrors.InvalidResponse();
        var root = document.RootElement;

        var status = root.Get("status").AsString();
        if (status is not null && !status.Equals("SUCCESS", StringComparison.OrdinalIgnoreCase))
        {
            throw AgyErrors.CommandFailed(root.Get("error").AsString() ?? root.Get("response").AsString() ?? status);
        }

        var data = root.Get("command").Get("data");
        if (data.Get("groups") is not { ValueKind: JsonValueKind.Array } rawGroups || rawGroups.GetArrayLength() == 0)
        {
            throw AgyErrors.InvalidResponse();
        }

        var groups = new List<AgyModelGroup>();
        foreach (var groupElement in rawGroups.EnumerateArray())
        {
            JsonElement? rawGroup = groupElement;
            var groupName = rawGroup.Get("name").AsString();
            if (groupName is null || rawGroup.Get("buckets") is not { ValueKind: JsonValueKind.Array } rawBuckets)
            {
                continue;
            }

            var buckets = new List<AgyQuotaBucket>();
            var index = 0;
            foreach (var bucketElement in rawBuckets.EnumerateArray())
            {
                JsonElement? rawBucket = bucketElement;
                var bucketName = rawBucket.Get("name").AsString();
                var fraction = rawBucket.Get("remaining_fraction").AsDouble();
                if (bucketName is not null && fraction is not null)
                {
                    var window = rawBucket.Get("window").AsString() ?? bucketName;
                    var bucketId = rawBucket.Get("id").AsString() ?? $"{groupName}-{window}-{index}";
                    buckets.Add(new AgyQuotaBucket(
                        bucketId,
                        bucketName,
                        TextUtil.NonEmpty(rawBucket.Get("description").AsString()),
                        window,
                        Math.Clamp(fraction.Value, 0, 1),
                        IsoDate.Parse(rawBucket.Get("reset_time").AsString())));
                }
                index++;
            }

            if (buckets.Count == 0)
            {
                continue;
            }

            groups.Add(new AgyModelGroup(
                groupName,
                groupName,
                TextUtil.NonEmpty(rawGroup.Get("description").AsString()),
                buckets.OrderBy(bucket => WindowSortOrder(bucket.Window)).ToList()));
        }

        if (groups.Count == 0)
        {
            throw AgyErrors.InvalidResponse();
        }

        return new AgyUsageSnapshot(TextUtil.NonEmpty(data.Get("description").AsString()), groups);
    }

    /// <summary>
    /// 출력 전체가 JSON 이면 그대로 읽고, 아니면 뒤에서부터 '{' 로 시작하는 줄을 찾아
    /// 그 줄만, 그리고 그 줄부터 끝까지(여러 줄 JSON)를 차례로 시도합니다.
    /// </summary>
    private static JsonDocument? DecodeRoot(string output)
    {
        var text = output.TrimStart(ByteOrderMark);
        if (JsonUtil.TryParseObject(text) is { } direct)
        {
            return direct;
        }

        var lines = text.Split('\n');
        for (var index = lines.Length - 1; index >= 0; index--)
        {
            var line = lines[index].Trim();
            if (!line.StartsWith('{'))
            {
                continue;
            }
            if (JsonUtil.TryParseObject(line) is { } single)
            {
                return single;
            }
            if (JsonUtil.TryParseObject(string.Join('\n', lines[index..])) is { } multiLine)
            {
                return multiLine;
            }
        }
        return null;
    }

    private static int WindowSortOrder(string window) => window.ToLowerInvariant() switch
    {
        "5h" => 0,
        "weekly" => 1,
        _ => 2,
    };
}
