using AgentMeter.Core;
using AgentMeter.Core.Claude;
using AgentMeter.Core.Common;
using AgentMeter.Core.Display;

namespace AgentMeter.Core.Tests;

public class DisplayTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 15, 0, 0, TimeSpan.FromHours(9));

    [Theory]
    [InlineData(0, "곧 초기화")]
    [InlineData(-5, "곧 초기화")]
    [InlineData(0.5, "1분 후")]
    [InlineData(45, "45분 후")]
    [InlineData(60, "1시간 후")]
    [InlineData(192, "3시간 12분 후")]
    [InlineData(24 * 60, "1일 후")]
    [InlineData(2 * 24 * 60 + 4 * 60 + 30, "2일 4시간 후")]
    public void FormatsRelativeResetTime(double minutesAhead, string expected)
    {
        Assert.Equal(expected, ResetTimeFormatter.FormatRelative(Now.AddMinutes(minutesAhead), Now));
    }

    [Fact]
    public void FormatsAbsoluteResetTime()
    {
        var seoul = TimeZoneInfo.FindSystemTimeZoneById("Asia/Seoul");

        Assert.Equal("오늘 오후 6:30", ResetTimeFormatter.FormatAbsolute(Now.AddHours(3.5), Now, seoul));
        Assert.Equal("내일 오전 9:00", ResetTimeFormatter.FormatAbsolute(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.FromHours(9)), Now, seoul));
        Assert.Equal("12월 12일 (토) 오후 2:43", ResetTimeFormatter.FormatAbsolute(new DateTimeOffset(2026, 12, 12, 5, 43, 0, TimeSpan.Zero), Now, seoul));
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(999, "999")]
    [InlineData(1000, "1천")]
    [InlineData(1234, "1.2천")]
    [InlineData(9999, "1만")]
    [InlineData(12_345, "1.2만")]
    [InlineData(4_395_658, "439.6만")]
    [InlineData(12_345_678, "1,234.6만")]
    [InlineData(99_999_999, "1억")]
    [InlineData(123_456_789, "1.2억")]
    [InlineData(-2000, "-2천")]
    public void FormatsCompactKoreanNumbers(long value, string expected)
    {
        Assert.Equal(expected, CompactNumberFormatter.Format(value));
    }

    [Fact]
    public void ShortLabelDropsSuffix()
    {
        Assert.Equal("5시간", MeterText.ShortLabel("5시간 한도"));
        Assert.Equal("Sonnet 주간", MeterText.ShortLabel("Sonnet 주간"));
    }

    [Fact]
    public void ClaudeViewMatchesMacSections()
    {
        var snapshot = ClaudeUsageParser.ParseUsage("""
        {
          "five_hour": { "utilization": 33 },
          "seven_day": { "utilization": 13 },
          "seven_day_opus": { "utilization": 50 },
          "extra_usage": { "is_enabled": true, "monthly_limit": 50, "used_credits": 12.5 }
        }
        """, "max");

        var view = MeterMapper.FromClaude(snapshot);

        Assert.Equal("MAX", view.PlanBadge);
        Assert.Equal(new[] { "전체 사용 한도", "모델별 주간 한도" }, view.Sections.Select(section => section.Title).ToArray());
        Assert.Equal("5시간 67% · 주간 87%", view.Summary);
        Assert.Equal(50, view.HeadlineRemainingPercent);
        var note = Assert.Single(view.Notes);
        Assert.Equal("사용 12.50 / 한도 50.00", note.Detail);
    }

    [Fact]
    public void ParsesIsoDatesAndIgnoresEpochPlaceholder()
    {
        Assert.NotNull(IsoDate.Parse("2026-04-11T07:00:00.528743+00:00"));
        Assert.NotNull(IsoDate.Parse("2026-12-05T15:43:43Z"));
        Assert.Null(IsoDate.Parse("1970-01-01T00:00:00Z"));
        Assert.Null(IsoDate.Parse("   "));
        Assert.Null(IsoDate.Parse("not a date"));
    }
}
