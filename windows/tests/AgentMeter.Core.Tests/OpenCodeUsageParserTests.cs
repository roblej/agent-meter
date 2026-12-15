using AgentMeter.Core;
using AgentMeter.Core.OpenCode;

namespace AgentMeter.Core.Tests;

/// <summary>mac/Tests/AgentMeterTests/OpenCodeUsageParserTests.swift 를 옮긴 테스트입니다.</summary>
public class OpenCodeUsageParserTests
{
    [Fact]
    public void ParsesAllThreeWindows()
    {
        const string json = """
        {
          "usage": {
            "rolling": { "status": "ok", "percent": 15, "resetsAt": "2026-12-15T21:10:33.000Z" },
            "weekly": { "status": "ok", "percent": 35, "resetsAt": "2026-12-21T00:00:00.000Z" },
            "monthly": { "status": "ok", "percent": 55, "resetsAt": "2027-01-15T16:06:25.000Z" }
          }
        }
        """;

        var snapshot = OpenCodeUsageParser.ParseUsage(json);

        Assert.Equal("Go", snapshot.PlanType);
        Assert.Equal(3, snapshot.Windows.Count);
        Assert.Equal(["rolling", "weekly", "monthly"], snapshot.Windows.Select(window => window.Id));
        Assert.Equal(["5시간 한도", "주간 한도", "월간 한도"], snapshot.Windows.Select(window => window.Label));
        Assert.Equal([15, 35, 55], snapshot.Windows.Select(window => window.UsedPercent));
        Assert.Equal([85, 65, 45], snapshot.Windows.Select(window => window.RemainingPercent));
        Assert.All(snapshot.Windows, window => Assert.Equal("ok", window.Status));
        Assert.All(snapshot.Windows, window => Assert.NotNull(window.ResetsAt));
        Assert.Equal(85, snapshot.RollingRemainingPercent);
        Assert.Equal(65, snapshot.WeeklyRemainingPercent);
        Assert.Equal(45, snapshot.MonthlyRemainingPercent);
        Assert.Equal(45, snapshot.HeadlineRemainingPercent);
        Assert.Equal(55, snapshot.HeadlineUsedPercent);
        Assert.Equal("monthly", snapshot.MostConstrainedWindow?.Id);
        Assert.Equal([("5h", 85), ("7d", 65)], MeterMapper.FromOpenCode(snapshot).StackedReadout);
    }

    [Fact]
    public void ParsesPartialWindows()
    {
        const string json = """
        {
          "usage": {
            "rolling": { "status": "ok", "percent": 25 }
          }
        }
        """;

        var snapshot = OpenCodeUsageParser.ParseUsage(json);

        Assert.Single(snapshot.Windows);
        Assert.Equal(75, snapshot.RollingRemainingPercent);
        Assert.Null(snapshot.WeeklyRemainingPercent);
        Assert.Null(snapshot.MonthlyRemainingPercent);
        Assert.Equal(75, snapshot.HeadlineRemainingPercent);
        Assert.Null(MeterMapper.FromOpenCode(snapshot).StackedReadout);
    }

    [Fact]
    public void ParsesUsagePercentFallbackAndResetsAtSnakeCase()
    {
        const string json = """
        {
          "usage": {
            "rolling": { "usagePercent": 20.4, "resets_at": "2026-12-15T21:10:33Z" },
            "weekly": { "usage_percent": 80.6, "resets_at": "2026-12-21T00:00:00.000Z" }
          }
        }
        """;

        var snapshot = OpenCodeUsageParser.ParseUsage(json);

        Assert.Equal(20, snapshot.Windows[0].UsedPercent);
        Assert.Equal(80, snapshot.Windows[0].RemainingPercent);
        Assert.NotNull(snapshot.Windows[0].ResetsAt);
        Assert.Equal(81, snapshot.Windows[1].UsedPercent);
        Assert.Equal(19, snapshot.Windows[1].RemainingPercent);
    }

    [Fact]
    public void ClampsUsedPercentIntoRange()
    {
        const string json = """
        {
          "usage": {
            "rolling": { "percent": 140 },
            "weekly": { "percent": -12 }
          }
        }
        """;

        var snapshot = OpenCodeUsageParser.ParseUsage(json);

        Assert.Equal(100, snapshot.Windows[0].UsedPercent);
        Assert.Equal(0, snapshot.Windows[0].RemainingPercent);
        Assert.Equal(0, snapshot.Windows[1].UsedPercent);
        Assert.Equal(100, snapshot.Windows[1].RemainingPercent);
        Assert.Equal(0, snapshot.HeadlineRemainingPercent);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{ "usage": {} }""")]
    public void RejectsInvalidOrEmptyUsage(string json)
    {
        var error = Assert.Throws<UsageException>(() => OpenCodeUsageParser.ParseUsage(json));
        Assert.Equal(UsageErrorKind.InvalidResponse, error.Kind);
    }

    [Fact]
    public void ParseExportedCredentialsPrefersActiveEntry()
    {
        const string json = """
        [
          {
            "id": "cred_1",
            "integrationID": "opencode-go",
            "label": "Personal",
            "active": false,
            "value": { "type": "oauth", "access": "inactive-go-token" }
          },
          {
            "id": "cred_2",
            "integrationID": "opencode",
            "label": "Personal",
            "active": true,
            "value": { "type": "key", "key": "active-base-token" }
          }
        ]
        """;

        Assert.Equal("active-base-token", OpenCodeUsageParser.ParseExportedCredentials(json));
    }

    [Fact]
    public void ParseExportedCredentialsPrefersOpenCodeGoWhenBothActive()
    {
        const string json = """
        [
          {
            "id": "cred_1",
            "integrationID": "opencode",
            "active": true,
            "value": { "type": "key", "key": "base-token" }
          },
          {
            "id": "cred_2",
            "integrationID": "opencode-go",
            "active": true,
            "value": { "type": "oauth", "access": "go-oauth-token" }
          }
        ]
        """;

        Assert.Equal("go-oauth-token", OpenCodeUsageParser.ParseExportedCredentials(json));
    }

    [Fact]
    public void ParseExportedCredentialsSupportsTopLevelTokenFields()
    {
        const string json = """
        [
          {
            "id": "cred_1",
            "providerId": "OpenCode-Go",
            "active": true,
            "key": "top-level-key"
          },
          {
            "id": "cred_2",
            "provider_id": "opencode",
            "active": true,
            "secret": "top-level-secret"
          }
        ]
        """;

        Assert.Equal("top-level-key", OpenCodeUsageParser.ParseExportedCredentials(json));
        Assert.Null(OpenCodeUsageParser.ParseExportedCredentials("{}"));
    }

    [Fact]
    public void ParseExportedCredentialsReturnsNullWhenAllEntriesInactive()
    {
        const string json = """
        [
          {
            "id": "cred_1",
            "integrationID": "opencode-go",
            "active": false,
            "value": { "type": "oauth", "access": "inactive-go-token" }
          },
          {
            "id": "cred_2",
            "integrationID": "opencode",
            "active": false,
            "value": { "type": "key", "key": "inactive-base-token" }
          }
        ]
        """;

        Assert.Null(OpenCodeUsageParser.ParseExportedCredentials(json));
    }

    [Fact]
    public void ParseExportedCredentialsAcceptsOmittedActive()
    {
        const string omittedOnly = """
        [
          {
            "id": "cred_1",
            "integrationID": "opencode-go",
            "value": { "type": "oauth", "access": "omitted-active-token" }
          }
        ]
        """;

        Assert.Equal("omitted-active-token", OpenCodeUsageParser.ParseExportedCredentials(omittedOnly));

        const string withActive = """
        [
          {
            "id": "cred_1",
            "integrationID": "opencode-go",
            "value": { "type": "oauth", "access": "omitted-active-token" }
          },
          {
            "id": "cred_2",
            "integrationID": "opencode",
            "active": true,
            "value": { "type": "key", "key": "active-base-token" }
          }
        ]
        """;

        Assert.Equal("active-base-token", OpenCodeUsageParser.ParseExportedCredentials(withActive));
    }

    [Fact]
    public void ParseAuthFilePrefersOpenCodeGo()
    {
        const string json = """
        {
          "opencode": { "type": "api", "key": "base-key" },
          "opencode-go": { "type": "api", "key": "go-key" }
        }
        """;

        Assert.Equal("go-key", OpenCodeUsageParser.ParseAuthFile(json));
    }

    [Fact]
    public void ParseAuthFileFallsBackToOpenCodeAndAccessToken()
    {
        const string json = """
        {
          "opencode": { "type": "oauth", "access": "access-token" }
        }
        """;

        Assert.Equal("access-token", OpenCodeUsageParser.ParseAuthFile(json));
        Assert.Null(OpenCodeUsageParser.ParseAuthFile("not json"));
    }

    [Fact]
    public async Task EnvironmentTokenWinsOverFiles()
    {
        HttpRequestMessage? captured = null;
        var handler = new StubHandler(request =>
        {
            captured = request;
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""{ "usage": { "rolling": { "percent": 10 }, "weekly": { "percent": 30 } } }"""),
            };
        });
        var client = new OpenCodeUsageClient(
            httpClient: new HttpClient(handler),
            getEnvironmentVariable: name => name == "OPENCODE_GO_API_KEY" ? "env-token" : null,
            readFile: _ => """{ "opencode-go": { "type": "api", "key": "file-token" } }""",
            homeDirectory: "C:\\home",
            localAppData: "C:\\local",
            locateCli: () => null);

        Assert.True(client.HasCredentials());
        await client.FetchAsync();
        Assert.Equal("env-token", captured?.Headers.Authorization?.Parameter);
    }

    [Fact]
    public async Task FallsBackToLegacyAuthJson()
    {
        HttpRequestMessage? captured = null;
        var handler = new StubHandler(request =>
        {
            captured = request;
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""{ "usage": { "rolling": { "percent": 10 }, "weekly": { "percent": 30 } } }"""),
            };
        });
        var files = new Dictionary<string, string>
        {
            [Path.Combine("C:\\local", "opencode", "auth.json")] = """{ "opencode": { "type": "api", "key": "local-token" } }""",
        };
        var client = new OpenCodeUsageClient(
            httpClient: new HttpClient(handler),
            getEnvironmentVariable: _ => null,
            readFile: path => files.GetValueOrDefault(path),
            homeDirectory: "C:\\home",
            localAppData: "C:\\local",
            locateCli: () => null);

        Assert.True(client.HasCredentials());
        await client.FetchAsync();
        Assert.Equal("local-token", captured?.Headers.Authorization?.Parameter);
    }

    [Fact]
    public async Task SendsRequiredHeadersAndParsesUsage()
    {
        HttpRequestMessage? captured = null;
        var handler = new StubHandler(request =>
        {
            captured = request;
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""
                { "usage": { "rolling": { "percent": 10 }, "weekly": { "percent": 30 } } }
                """),
            };
        });
        var client = CreateClient(handler);

        var snapshot = await client.FetchAsync();

        Assert.Equal(70, snapshot.HeadlineRemainingPercent);
        Assert.Equal("Go", snapshot.PlanType);
        Assert.NotNull(captured);
        Assert.Equal("Bearer", captured!.Headers.Authorization?.Scheme);
        Assert.Equal("test-token", captured.Headers.Authorization?.Parameter);
        Assert.Contains("application/json", captured.Headers.Accept.ToString());
        Assert.Equal("AgentMeter/1.0", captured.Headers.UserAgent.ToString());
        Assert.Equal("https://opencode.ai/zen/go/v1/usage", captured.RequestUri?.ToString());
    }

    [Fact]
    public async Task MapsHttpStatusCodesToErrors()
    {
        var unauthorized = await FetchWithStatus(System.Net.HttpStatusCode.Forbidden, "{}");
        Assert.Equal(UsageErrorKind.Unauthorized, unauthorized.Kind);

        var limited = await FetchWithStatus(System.Net.HttpStatusCode.TooManyRequests, "{}");
        Assert.Equal(UsageErrorKind.RateLimited, limited.Kind);

        var server = await FetchWithStatus(
            System.Net.HttpStatusCode.InternalServerError,
            """{ "error": { "message": "overloaded" } }""");
        Assert.Equal(UsageErrorKind.Server, server.Kind);
        Assert.Equal(500, server.StatusCode);
        Assert.Contains("overloaded", server.Message);
    }

    private static async Task<UsageException> FetchWithStatus(System.Net.HttpStatusCode status, string body)
    {
        var client = CreateClient(new StubHandler(_ => new HttpResponseMessage(status) { Content = new StringContent(body) }));
        return await Assert.ThrowsAsync<UsageException>(() => client.FetchAsync());
    }

    private static OpenCodeUsageClient CreateClient(HttpMessageHandler handler) => new(
        httpClient: new HttpClient(handler),
        getEnvironmentVariable: name => name == "OPENCODE_GO_API_KEY" ? "test-token" : null,
        readFile: _ => null,
        homeDirectory: "C:\\home",
        localAppData: "C:\\local",
        locateCli: () => null);

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
