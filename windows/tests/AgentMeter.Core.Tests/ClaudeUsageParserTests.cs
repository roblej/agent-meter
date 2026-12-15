using AgentMeter.Core;
using AgentMeter.Core.Claude;

namespace AgentMeter.Core.Tests;

/// <summary>mac/Tests/AgentMeterTests/ClaudeUsageParserTests.swift 를 옮긴 테스트입니다.</summary>
public class ClaudeUsageParserTests
{
    [Fact]
    public void ParsesOAuthUsageResponse()
    {
        const string json = """
        {
          "five_hour": {
            "utilization": 33.0,
            "resets_at": "2026-04-11T07:00:00.528743+00:00"
          },
          "seven_day": {
            "utilization": 13.0,
            "resets_at": "2026-04-17T00:59:59.951713+00:00"
          },
          "seven_day_opus": null,
          "seven_day_sonnet": {
            "utilization": 1.0,
            "resets_at": "2026-04-16T03:00:00.951719+00:00"
          },
          "extra_usage": {
            "is_enabled": false,
            "monthly_limit": null,
            "used_credits": null,
            "utilization": null
          }
        }
        """;

        var snapshot = ClaudeUsageParser.ParseUsage(json, planType: "max");

        Assert.Equal("max", snapshot.PlanType);
        Assert.Equal(2, snapshot.PrimaryWindows.Count);
        Assert.Single(snapshot.ModelWindows);
        Assert.Equal(67, snapshot.HeadlineRemainingPercent);
        Assert.Equal(33, snapshot.HeadlineUsedPercent);
        Assert.Equal(67, snapshot.FiveHourRemainingPercent);
        Assert.Equal(87, snapshot.WeeklyRemainingPercent);
        Assert.Equal([("5h", 67), ("7d", 87)], MeterMapper.FromClaude(snapshot).StackedReadout);

        Assert.Equal("5시간 한도", snapshot.PrimaryWindows[0].Label);
        Assert.Equal(67, snapshot.PrimaryWindows[0].RemainingPercent);
        // 0.528743초 = 5,287,430틱
        Assert.Equal(new DateTimeOffset(2026, 4, 11, 7, 0, 0, TimeSpan.Zero).AddTicks(5_287_430), snapshot.PrimaryWindows[0].ResetsAt);

        Assert.Equal("주간 한도", snapshot.PrimaryWindows[1].Label);
        Assert.Equal(87, snapshot.PrimaryWindows[1].RemainingPercent);

        Assert.Equal("Sonnet 주간", snapshot.ModelWindows[0].Label);
        Assert.Equal(99, snapshot.ModelWindows[0].RemainingPercent);
        Assert.False(snapshot.ExtraUsage?.IsEnabled);
    }

    [Fact]
    public void ParsesCredentialsJson()
    {
        const string json = """
        {
          "claudeAiOauth": {
            "accessToken": "sk-ant-oat01-example-token",
            "subscriptionType": "pro"
          }
        }
        """;

        var credentials = ClaudeUsageParser.ParseCredentials(json);

        Assert.Equal("sk-ant-oat01-example-token", credentials?.AccessToken);
        Assert.Equal("pro", credentials?.SubscriptionType);
    }

    [Fact]
    public void ParsesTopLevelCredentials()
    {
        var credentials = ClaudeUsageParser.ParseCredentials("""{ "accessToken": "  token  " }""");

        Assert.Equal("token", credentials?.AccessToken);
        Assert.Null(credentials?.SubscriptionType);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "claudeAiOauth": { "accessToken": "   " } }""")]
    [InlineData("not json")]
    public void RejectsCredentialsWithoutToken(string json)
    {
        Assert.Null(ClaudeUsageParser.ParseCredentials(json));
    }

    [Fact]
    public void RejectsEmptyUsagePayload()
    {
        var error = Assert.Throws<UsageException>(() => ClaudeUsageParser.ParseUsage("{}"));
        Assert.Equal(UsageErrorKind.InvalidResponse, error.Kind);
    }

    [Fact]
    public void RejectsNonJsonUsagePayload()
    {
        var error = Assert.Throws<UsageException>(() => ClaudeUsageParser.ParseUsage("<html>"));
        Assert.Equal(UsageErrorKind.InvalidResponse, error.Kind);
    }

    [Fact]
    public void MostConstrainedWindowDrivesHeadline()
    {
        const string json = """
        {
          "five_hour": { "utilization": 20 },
          "seven_day": { "utilization": 91.5 }
        }
        """;

        var snapshot = ClaudeUsageParser.ParseUsage(json);

        Assert.Equal("seven_day", snapshot.MostConstrainedWindow?.Id);
        Assert.Equal(8, snapshot.HeadlineRemainingPercent);
        Assert.Null(snapshot.PrimaryWindows[0].ResetsAt);
    }

    [Fact]
    public void ClampsUtilizationIntoRange()
    {
        var snapshot = ClaudeUsageParser.ParseUsage("""{ "five_hour": { "utilization": 140 } }""");

        Assert.Equal(100, snapshot.PrimaryWindows[0].UsedPercent);
        Assert.Equal(0, snapshot.HeadlineRemainingPercent);
        Assert.Null(MeterMapper.FromClaude(snapshot).StackedReadout);
    }

    [Fact]
    public void ReadsCredentialsFromConfigDirectoryFirst()
    {
        var files = new Dictionary<string, string>
        {
            [Path.Combine("C:\\custom", ".credentials.json")] = """{ "claudeAiOauth": { "accessToken": "from-config-dir" } }""",
            [Path.Combine("C:\\home", ".claude", ".credentials.json")] = """{ "claudeAiOauth": { "accessToken": "from-home" } }""",
        };
        var environment = new Dictionary<string, string> { ["CLAUDE_CONFIG_DIR"] = "C:\\custom" };
        var client = new ClaudeUsageClient(
            getEnvironmentVariable: name => environment.GetValueOrDefault(name),
            readFile: path => files.GetValueOrDefault(path),
            homeDirectory: "C:\\home");

        Assert.Equal("from-config-dir", client.LoadCredentials()?.AccessToken);
    }

    [Fact]
    public void EnvironmentTokenWinsOverFiles()
    {
        var client = new ClaudeUsageClient(
            getEnvironmentVariable: name => name == "CLAUDE_OAUTH_TOKEN" ? "env-token" : null,
            readFile: _ => """{ "claudeAiOauth": { "accessToken": "file-token" } }""",
            homeDirectory: "C:\\home");

        Assert.Equal("env-token", client.LoadCredentials()?.AccessToken);
    }

    [Fact]
    public void NoCredentialsMeansNotAvailable()
    {
        var client = new ClaudeUsageClient(
            getEnvironmentVariable: _ => null,
            readFile: _ => null,
            homeDirectory: "C:\\home");

        Assert.False(client.HasCredentials());
    }

    [Fact]
    public async Task MapsHttpStatusCodesToErrors()
    {
        var unauthorized = await FetchWithStatus(System.Net.HttpStatusCode.Unauthorized, "{}");
        Assert.Equal(UsageErrorKind.Unauthorized, unauthorized.Kind);

        var limited = await FetchWithStatus(System.Net.HttpStatusCode.TooManyRequests, "{}");
        Assert.Equal(UsageErrorKind.RateLimited, limited.Kind);

        var server = await FetchWithStatus(System.Net.HttpStatusCode.InternalServerError, """{ "error": { "message": "overloaded" } }""");
        Assert.Equal(UsageErrorKind.Server, server.Kind);
        Assert.Equal(500, server.StatusCode);
        Assert.Contains("overloaded", server.Message);
    }

    [Fact]
    public async Task SendsOAuthHeaders()
    {
        HttpRequestMessage? captured = null;
        var handler = new StubHandler(request =>
        {
            captured = request;
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""{ "five_hour": { "utilization": 10 } }"""),
            };
        });
        var client = CreateClient(handler);

        var snapshot = await client.FetchAsync();

        Assert.Equal(90, snapshot.HeadlineRemainingPercent);
        Assert.Equal("pro", snapshot.PlanType);
        Assert.NotNull(captured);
        Assert.Equal("Bearer", captured!.Headers.Authorization?.Scheme);
        Assert.Equal("test-token", captured.Headers.Authorization?.Parameter);
        Assert.Contains("oauth-2025-04-20", captured.Headers.GetValues("anthropic-beta"));
        Assert.Equal("https://api.anthropic.com/api/oauth/usage", captured.RequestUri?.ToString());
    }

    private static async Task<UsageException> FetchWithStatus(System.Net.HttpStatusCode status, string body)
    {
        var client = CreateClient(new StubHandler(_ => new HttpResponseMessage(status) { Content = new StringContent(body) }));
        return await Assert.ThrowsAsync<UsageException>(() => client.FetchAsync());
    }

    private static ClaudeUsageClient CreateClient(HttpMessageHandler handler) => new(
        httpClient: new HttpClient(handler),
        getEnvironmentVariable: _ => null,
        readFile: _ => """{ "claudeAiOauth": { "accessToken": "test-token", "subscriptionType": "pro" } }""",
        homeDirectory: "C:\\home");

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
