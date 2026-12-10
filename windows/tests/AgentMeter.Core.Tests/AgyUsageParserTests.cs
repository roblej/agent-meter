using AgentMeter.Core;
using AgentMeter.Core.Agy;

namespace AgentMeter.Core.Tests;

/// <summary>mac/Tests/AgentMeterTests/AgyUsageParserTests.swift 를 옮긴 테스트입니다.</summary>
public class AgyUsageParserTests
{
    [Fact]
    public void ParsesGroupsAndSortsWindows()
    {
        const string json = """
        {
          "conversation_id": "",
          "status": "SUCCESS",
          "response": "Gemini Models\tWeekly Limit Remaining\t98%\t2026-12-12T05:43:43Z",
          "command": {
            "name": "usage",
            "data": {
              "description": "Within each group, models share a weekly limit and a 5-hour limit.",
              "groups": [
                {
                  "name": "Gemini Models",
                  "description": "Models within this group: Gemini 4 Neon, Gemini 4 Carbon",
                  "buckets": [
                    {
                      "id": "gemini-weekly",
                      "name": "Weekly Limit Remaining",
                      "description": "Refreshes in 6 days",
                      "window": "weekly",
                      "remaining_fraction": 0.9783710837364197,
                      "reset_time": "2026-12-12T05:43:43Z"
                    },
                    {
                      "id": "gemini-5h",
                      "name": "Five Hour Limit Remaining",
                      "description": "Refreshes in 3 hours",
                      "window": "5h",
                      "remaining_fraction": 0.62,
                      "reset_time": "2026-12-05T15:43:43Z"
                    }
                  ]
                },
                {
                  "name": "Claude and GPT models",
                  "description": "Models within this group: Claude Opus 5.5",
                  "buckets": [
                    {
                      "id": "3p-weekly",
                      "name": "Weekly Limit Remaining",
                      "window": "weekly",
                      "remaining_fraction": 1,
                      "reset_time": "1970-01-01T00:00:00Z"
                    },
                    {
                      "id": "3p-5h",
                      "name": "Five Hour Limit Remaining",
                      "window": "5h",
                      "remaining_fraction": 1,
                      "reset_time": "1970-01-01T00:00:00Z"
                    }
                  ]
                }
              ]
            }
          }
        }
        """;

        var snapshot = AgyUsageParser.Parse(json);

        Assert.Equal(2, snapshot.Groups.Count);
        Assert.Equal(38, snapshot.HeadlineUsedPercent);
        Assert.Equal(62, snapshot.HeadlineRemainingPercent);
        Assert.Equal(62, snapshot.FiveHourRemainingPercent);
        Assert.Equal(98, snapshot.WeeklyRemainingPercent);

        var gemini = snapshot.Groups[0];
        Assert.Equal("Gemini Models", gemini.Name);
        Assert.Equal(new[] { "5h", "weekly" }, gemini.Buckets.Select(bucket => bucket.Window).ToArray());
        Assert.Equal("5시간 한도", gemini.Buckets[0].WindowLabel);
        Assert.Equal(38, gemini.Buckets[0].UsedPercent);
        Assert.Equal(62, gemini.Buckets[0].RemainingPercent);
        Assert.NotNull(gemini.Buckets[0].ResetsAt);
        Assert.Equal("주간 한도", gemini.Buckets[1].WindowLabel);
        Assert.Equal(2, gemini.Buckets[1].UsedPercent);
        Assert.Equal(98, gemini.Buckets[1].RemainingPercent);

        var thirdParty = snapshot.Groups[1];
        Assert.Equal(100, thirdParty.Buckets[0].RemainingPercent);
        Assert.Equal(0, thirdParty.Buckets[0].UsedPercent);
        Assert.Null(thirdParty.Buckets[0].ResetsAt);
        Assert.Null(thirdParty.Buckets[1].ResetsAt);

        // macOS 통합 앱 상단바처럼 작업 표시줄에는 5h / 7d 두 줄로 보여 줍니다.
        var view = MeterMapper.FromAgy(snapshot);
        Assert.Equal(new[] { ("5h", 62), ("7d", 98) }, view.StackedReadout!.ToArray());
        Assert.Null(view.CompactText);
    }

    [Fact]
    public void FiveHourOnlyUsesCompactText()
    {
        var snapshot = AgyUsageParser.Parse("""
        {"status":"SUCCESS","command":{"data":{"groups":[{"name":"Gemini Models","buckets":[{"id":"g-5h","name":"Five Hour","window":"5h","remaining_fraction":0.4}]}]}}}
        """);

        var view = MeterMapper.FromAgy(snapshot);

        Assert.Null(view.StackedReadout);
        Assert.Equal("5h 40%", view.CompactText);
    }

    [Fact]
    public void ParsesJsonPrecededByLogLines()
    {
        const string output = """
        I1205 21:00:00.000000 1 server.go:100] Starting language server
        {"status":"SUCCESS","command":{"name":"usage","data":{"groups":[{"name":"Gemini Models","buckets":[{"id":"g-5h","name":"Five Hour Limit Remaining","window":"5h","remaining_fraction":0.85,"reset_time":"2026-12-05T15:43:43.123Z"}]}]}}}
        """;

        var snapshot = AgyUsageParser.Parse(output);

        Assert.Equal(15, snapshot.HeadlineUsedPercent);
        Assert.NotNull(snapshot.Groups[0].Buckets[0].ResetsAt);
    }

    [Fact]
    public void ParsesPrettyPrintedJsonAfterLogLines()
    {
        var output = "I1205 log line\r\n{\r\n  \"status\": \"SUCCESS\",\r\n  \"command\": { \"data\": { \"groups\": [ { \"name\": \"Gemini Models\", \"buckets\": [ { \"name\": \"Weekly\", \"window\": \"weekly\", \"remaining_fraction\": 0.5 } ] } ] } }\r\n}\r\n";

        var snapshot = AgyUsageParser.Parse(output);

        Assert.Equal(50, snapshot.HeadlineRemainingPercent);
        Assert.Equal("Gemini Models-weekly-0", snapshot.Groups[0].Buckets[0].Id);
    }

    [Fact]
    public void ThrowsCommandFailedWhenStatusIsNotSuccess()
    {
        var error = Assert.Throws<UsageException>(() => AgyUsageParser.Parse("""{"status":"ERROR","error":"Not logged in"}"""));

        Assert.Equal(UsageErrorKind.CommandFailed, error.Kind);
        Assert.Equal("Not logged in", error.Detail);
    }

    [Fact]
    public void StatusPercentsAlwaysUseGeminiGroupOverThirdParty()
    {
        const string json = """
        {
          "status": "SUCCESS",
          "command": {
            "name": "usage",
            "data": {
              "groups": [
                {
                  "name": "Claude and GPT models",
                  "buckets": [
                    { "id": "3p-5h", "name": "Five Hour Limit Remaining", "window": "5h", "remaining_fraction": 0.12 },
                    { "id": "3p-weekly", "name": "Weekly Limit Remaining", "window": "weekly", "remaining_fraction": 0.25 }
                  ]
                },
                {
                  "name": "Gemini Models",
                  "buckets": [
                    { "id": "gemini-5h", "name": "Five Hour Limit Remaining", "window": "5h", "remaining_fraction": 0.84 },
                    { "id": "gemini-weekly", "name": "Weekly Limit Remaining", "window": "weekly", "remaining_fraction": 0.91 }
                  ]
                }
              ]
            }
          }
        }
        """;

        var snapshot = AgyUsageParser.Parse(json);

        Assert.Equal(84, snapshot.FiveHourRemainingPercent);
        Assert.Equal(91, snapshot.WeeklyRemainingPercent);
        Assert.Equal(84, snapshot.HeadlineRemainingPercent);
        Assert.Equal(16, snapshot.HeadlineUsedPercent);
        Assert.Equal("Gemini 5시간 84% · 주간 91%", MeterMapper.FromAgy(snapshot).Summary);
    }

    [Fact]
    public void ThrowsInvalidResponseWhenGroupsMissing()
    {
        var error = Assert.Throws<UsageException>(() => AgyUsageParser.Parse("""{"status":"SUCCESS","command":{"name":"usage","data":{"groups":[]}}}"""));

        Assert.Equal(UsageErrorKind.InvalidResponse, error.Kind);
    }

    [Fact]
    public void FindsAgyInsideWingetPackageFolder()
    {
        var root = Directory.CreateTempSubdirectory("agent-meter-winget-");
        try
        {
            // 실제 winget 설치(1.5.x)는 패키지 폴더 바로 아래에 agy.exe 를 둡니다(PATH·Links 에는 없음).
            var package = Path.Combine(root.FullName, "Google.AntigravityCLI_Microsoft.Winget.Source_8wekyb3d8bbwe");
            Directory.CreateDirectory(package);
            Directory.CreateDirectory(Path.Combine(root.FullName, "Other.Package_abc"));
            File.WriteAllText(Path.Combine(package, "agy.exe"), "");

            Assert.Equal(Path.Combine(package, "agy.exe"), AgyUsageClient.FindInWingetPackages(root.FullName));
            Assert.Null(AgyUsageClient.FindInWingetPackages(Path.Combine(root.FullName, "missing")));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void ThrowsInvalidResponseForPlainText()
    {
        var error = Assert.Throws<UsageException>(() => AgyUsageParser.Parse("command not found"));

        Assert.Equal(UsageErrorKind.InvalidResponse, error.Kind);
    }
}
