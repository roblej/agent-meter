using System.Text.Json;
using AgentMeter.Core;
using AgentMeter.Core.Codex;

namespace AgentMeter.Core.Tests;

/// <summary>mac/Tests/AgentMeterTests/CodexProtocolParserTests.swift 를 옮기고 Windows 쪽 동작을 더한 테스트입니다.</summary>
public class CodexProtocolParserTests
{
    [Fact]
    public void BuildsSnapshotFromCodexBucket()
    {
        var rateLimits = Json("""
        {
          "rateLimits": { "primary": { "usedPercent": 99 } },
          "rateLimitsByLimitId": {
            "codex": {
              "primary": { "usedPercent": 6, "windowDurationMins": 10080, "resetsAt": 1784780875 },
              "planType": "plus"
            }
          }
        }
        """);
        var usage = Json("""
        {
          "summary": { "lifetimeTokens": 4395658, "currentStreakDays": 3 },
          "dailyUsageBuckets": [
            { "startDate": "2026-07-15", "tokens": 1000 },
            { "startDate": "2026-07-16", "tokens": 2000 }
          ]
        }
        """);
        var seoul = TimeZoneInfo.FindSystemTimeZoneById("Asia/Seoul");
        var now = new DateTimeOffset(2026, 7, 16, 12, 0, 0, TimeSpan.FromHours(9));

        var snapshot = CodexProtocolParser.MakeSnapshot(rateLimits, usage, now, seoul);

        Assert.Equal(6, snapshot.UsedPercent);
        Assert.Equal(94, snapshot.RemainingPercent);
        Assert.Equal("7일 한도", snapshot.WindowLabel);
        Assert.Equal("plus", snapshot.PlanType);
        Assert.Equal(2000, snapshot.TodayTokens);
        Assert.Equal(4_395_658, snapshot.LifetimeTokens);
        Assert.Equal(3, snapshot.CurrentStreakDays);
        Assert.Equal(2, snapshot.DailyUsage.Count);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_784_780_875), snapshot.Primary.ResetsAt);
    }

    [Fact]
    public void UsesPacificDateForAccountDailyUsageByDefault()
    {
        var rateLimits = Json("""{ "rateLimits": { "primary": { "usedPercent": 16 } } }""");
        var usage = Json("""
        {
          "dailyUsageBuckets": [
            { "startDate": "2026-07-15", "tokens": 3967187 },
            { "startDate": "2026-07-16", "tokens": 100 }
          ]
        }
        """);
        var now = new DateTimeOffset(2026, 7, 16, 6, 30, 0, TimeSpan.Zero);

        var snapshot = CodexProtocolParser.MakeSnapshot(rateLimits, usage, now);

        Assert.Equal(3_967_187, snapshot.TodayTokens);
    }

    [Fact]
    public void RejectsMissingPrimaryWindow()
    {
        var error = Assert.Throws<UsageException>(() =>
            CodexProtocolParser.MakeSnapshot(Json("""{ "rateLimits": {} }"""), Json("{}")));
        Assert.Equal(UsageErrorKind.InvalidResponse, error.Kind);
    }

    [Fact]
    public void IncludesSecondaryWindowAndUsesTighterHeadline()
    {
        var rateLimits = Json("""
        {
          "rateLimits": {
            "primary": { "usedPercent": 30, "windowDurationMins": 300 },
            "secondary": { "usedPercent": 85, "windowDurationMins": 10080 }
          }
        }
        """);

        var snapshot = CodexProtocolParser.MakeSnapshot(rateLimits, Json("{}"));
        var view = MeterMapper.FromCodex(snapshot);

        Assert.Equal(15, snapshot.HeadlineRemainingPercent);
        Assert.Equal("5시간 한도", snapshot.Primary.Label);
        Assert.Equal("7일 한도", snapshot.Secondary?.Label);
        Assert.Equal(new[] { "5시간 한도", "7일 한도" }, view.Sections[0].Gauges.Select(gauge => gauge.Label).ToArray());
        Assert.Equal("5시간 70% · 7일 15%", view.Summary);
        Assert.Equal([("5h", 70), ("7d", 15)], view.StackedReadout);
        // macOS 통합 앱처럼 Codex 한도는 제목 없는 큰 카드로 보여 줍니다.
        Assert.True(view.Sections[0].Prominent);
    }

    [Fact]
    public void MissingUsageResultLeavesTokenStatsEmpty()
    {
        var snapshot = CodexProtocolParser.MakeSnapshot(Json("""{ "rateLimits": { "primary": { "usedPercent": 40 } } }"""), usageResult: null);
        var view = MeterMapper.FromCodex(snapshot);

        Assert.Null(snapshot.TodayTokens);
        Assert.Equal("-", view.Metrics[0].Value);
        Assert.Equal("사용 한도", snapshot.WindowLabel);
    }

    [Fact]
    public void KeepsOnlyLastFourteenDaysSorted()
    {
        var buckets = string.Join(",", Enumerable.Range(1, 20).Reverse().Select(day => $$"""{ "startDate": "2026-07-{{day:00}}", "tokens": {{day}} }"""));
        var usage = Json($$"""{ "dailyUsageBuckets": [{{buckets}}] }""");

        var snapshot = CodexProtocolParser.MakeSnapshot(Json("""{ "rateLimits": { "primary": { "usedPercent": 1 } } }"""), usage);

        Assert.Equal(14, snapshot.DailyUsage.Count);
        Assert.Equal("2026-07-07", snapshot.DailyUsage[0].StartDate);
        Assert.Equal("2026-07-20", snapshot.DailyUsage[^1].StartDate);
    }

    [Fact]
    public void RpcStateRequestsUsageAfterInitializeAndCompletes()
    {
        var state = new CodexRpcState();

        Assert.Equal(CodexRpcAction.None, state.Consume("""{"method":"some/notification","params":{}}"""));
        Assert.Equal(CodexRpcAction.SendUsageRequests, state.Consume("""{"id":1,"result":{"userAgent":"codex"}}"""));
        Assert.Equal(CodexRpcAction.None, state.Consume("""{"id":2,"result":{"rateLimits":{"primary":{"usedPercent":5}}}}"""));
        Assert.Equal(CodexRpcAction.Completed, state.Consume("""{"id":3,"result":{"summary":{}}}"""));
        Assert.NotNull(state.RateLimits);
        Assert.NotNull(state.Usage);
    }

    [Fact]
    public void RpcStateCompletesWhenOnlyUsageFails()
    {
        var state = new CodexRpcState();
        state.Consume("""{"id":1,"result":{}}""");
        state.Consume("""{"id":2,"result":{"rateLimits":{"primary":{"usedPercent":5}}}}""");

        var action = state.Consume("""{"id":3,"error":{"code":-32601,"message":"method not found"}}""");

        Assert.Equal(CodexRpcAction.Completed, action);
        Assert.Equal("method not found", state.UsageError);
        Assert.Null(state.Usage);
    }

    [Fact]
    public void RpcStateFailsWhenRateLimitsFail()
    {
        var state = new CodexRpcState();
        state.Consume("""{"id":1,"result":{}}""");

        var action = state.Consume("""{"id":2,"error":{"message":"Not logged in"}}""");

        Assert.True(action.HasFlag(CodexRpcAction.Failed));
        Assert.Equal("Not logged in", state.FatalError);
    }

    [Fact]
    public void RpcStateIgnoresNoise()
    {
        var state = new CodexRpcState();

        Assert.Equal(CodexRpcAction.None, state.Consume(""));
        Assert.Equal(CodexRpcAction.None, state.Consume("WARN something happened"));
        Assert.Equal(CodexRpcAction.None, state.Consume("{ broken json"));
        Assert.False(state.Initialized);
    }

    [Fact]
    public void InitializeMessageIsSingleLineJson()
    {
        var message = CodexRpcState.InitializeMessage("1.2.3");
        using var document = JsonDocument.Parse(message);

        Assert.False(message.Contains('\n'));
        Assert.Equal("initialize", document.RootElement.GetProperty("method").GetString());
        Assert.Equal("1.2.3", document.RootElement.GetProperty("params").GetProperty("clientInfo").GetProperty("version").GetString());
        Assert.All(CodexRpcState.UsageRequestMessages(), line => Assert.False(line.Contains('\n')));
    }

    [Fact]
    public void FindsNativeBinaryInsideNpmPackage()
    {
        var root = Directory.CreateTempSubdirectory("agent-meter-npm-");
        try
        {
            var scope = Path.Combine(root.FullName, "@openai");
            var x64 = Path.Combine(scope, "codex", "vendor", "x86_64-pc-windows-msvc", "codex");
            var arm = Path.Combine(scope, "codex", "vendor", "aarch64-pc-windows-msvc", "codex");
            Directory.CreateDirectory(x64);
            Directory.CreateDirectory(arm);
            File.WriteAllText(Path.Combine(x64, "codex.exe"), "");
            File.WriteAllText(Path.Combine(arm, "codex.exe"), "");

            var found = CodexUsageClient.FindNpmNativeBinary(scope);

            Assert.NotNull(found);
            var expectedTag = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64
                ? "aarch64"
                : "x86_64";
            Assert.Contains(expectedTag, found);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }
}
