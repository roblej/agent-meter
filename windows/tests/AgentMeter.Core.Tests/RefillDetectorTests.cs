using AgentMeter.Core.Display;

namespace AgentMeter.Core.Tests;

/// <summary>한도가 초기화되어 다시 찼을 때 알림을 보낼지 판단하는 규칙.</summary>
public class RefillDetectorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 15, 0, 0, TimeSpan.FromHours(9));
    private static readonly DateTimeOffset ResetAt = Now.AddHours(1);

    private static MeterView View(params MeterSection[] sections) => new() { Sections = sections };

    private static MeterView Single(int remaining, DateTimeOffset? resetsAt, string label = "5시간 한도") =>
        View(new MeterSection("사용 한도", [new MeterGauge(label, remaining, resetsAt)]));

    [Fact]
    public void FirstObservationIsOnlyRemembered()
    {
        var detector = new RefillDetector();

        Assert.Empty(detector.Observe("Codex", Single(100, ResetAt.AddHours(5)), ResetAt.AddMinutes(1)));
    }

    [Fact]
    public void ReportsLimitThatRefilledAfterReset()
    {
        var detector = new RefillDetector();
        detector.Observe("Codex", Single(8, ResetAt), Now);

        var refilled = detector.Observe("Codex", Single(100, ResetAt.AddHours(5)), ResetAt.AddSeconds(30));

        var limit = Assert.Single(refilled);
        Assert.Equal(new RefilledLimit("5시간 한도", 8, 100), limit);
    }

    [Theory]
    [InlineData(50, true)]
    [InlineData(51, false)]
    [InlineData(90, false)]
    public void OnlyLimitsUsedMoreThanHalfAreReported(int remainingBeforeReset, bool reported)
    {
        var detector = new RefillDetector();
        detector.Observe("Claude", Single(remainingBeforeReset, ResetAt), Now);

        var refilled = detector.Observe("Claude", Single(100, ResetAt.AddHours(5)), ResetAt.AddMinutes(1));

        Assert.Equal(reported, refilled.Count == 1);
    }

    [Fact]
    public void IgnoresIncreaseBeforeResetTime()
    {
        var detector = new RefillDetector();
        detector.Observe("Codex", Single(30, ResetAt), Now);

        Assert.Empty(detector.Observe("Codex", Single(40, ResetAt), Now.AddMinutes(10)));
    }

    [Fact]
    public void ToleratesPcClockSlightlyBehindServer()
    {
        var detector = new RefillDetector();
        detector.Observe("Codex", Single(10, ResetAt), Now);

        Assert.Single(detector.Observe("Codex", Single(100, ResetAt.AddHours(5)), ResetAt.AddMinutes(-1)));
    }

    [Fact]
    public void WaitsUntilServerReflectsTheReset()
    {
        var detector = new RefillDetector();
        detector.Observe("Agy", Single(20, ResetAt), Now);

        // 초기화 시각은 지났지만 아직 예전 값이 오면 알리지 않고, 다음 조회에서 다시 찬 것을 알립니다.
        Assert.Empty(detector.Observe("Agy", Single(20, ResetAt), ResetAt.AddSeconds(30)));
        Assert.Single(detector.Observe("Agy", Single(100, ResetAt.AddHours(5)), ResetAt.AddMinutes(5)));
    }

    [Fact]
    public void ReportsOnlyOncePerReset()
    {
        var detector = new RefillDetector();
        detector.Observe("Codex", Single(0, ResetAt), Now);
        detector.Observe("Codex", Single(100, ResetAt.AddHours(5)), ResetAt.AddMinutes(1));

        Assert.Empty(detector.Observe("Codex", Single(98, ResetAt.AddHours(5)), ResetAt.AddMinutes(6)));
    }

    [Fact]
    public void LimitThatDisappearsAfterResetCountsAsRefilled()
    {
        var detector = new RefillDetector();
        detector.Observe("Claude", View(new MeterSection("전체 사용 한도",
        [
            new MeterGauge("5시간 한도", 12, ResetAt),
            new MeterGauge("주간 한도", 70, Now.AddDays(3)),
        ])), Now);

        var refilled = detector.Observe("Claude", View(new MeterSection("전체 사용 한도",
        [
            new MeterGauge("주간 한도", 70, Now.AddDays(3)),
        ])), ResetAt.AddMinutes(1));

        Assert.Equal(new RefilledLimit("5시간 한도", 12, 100), Assert.Single(refilled));
    }

    [Fact]
    public void KeepsWatchingLimitMissingBeforeItsReset()
    {
        var detector = new RefillDetector();
        detector.Observe("Codex", Single(5, ResetAt), Now);
        detector.Observe("Codex", View(), Now.AddMinutes(5));

        var refilled = detector.Observe("Codex", Single(100, ResetAt.AddHours(5)), ResetAt.AddMinutes(1));

        Assert.Equal(new RefilledLimit("5시간 한도", 5, 100), Assert.Single(refilled));
    }

    [Fact]
    public void PrefixesGroupNameWhenLabelsRepeat()
    {
        var detector = new RefillDetector();
        detector.Observe("Agy", View(
            new MeterSection("Gemini Models", [new MeterGauge("5시간 한도", 10, ResetAt)]),
            new MeterSection("Claude and GPT models", [new MeterGauge("5시간 한도", 90, ResetAt)])), Now);

        var refilled = detector.Observe("Agy", View(
            new MeterSection("Gemini Models", [new MeterGauge("5시간 한도", 100, ResetAt.AddHours(5))]),
            new MeterSection("Claude and GPT models", [new MeterGauge("5시간 한도", 100, ResetAt.AddHours(5))])), ResetAt.AddMinutes(1));

        Assert.Equal(new RefilledLimit("Gemini Models 5시간 한도", 10, 100), Assert.Single(refilled));
    }

    [Fact]
    public void SourcesAreTrackedSeparately()
    {
        var detector = new RefillDetector();
        detector.Observe("Codex", Single(10, ResetAt), Now);

        Assert.Empty(detector.Observe("Claude", Single(100, ResetAt.AddHours(5)), ResetAt.AddMinutes(1)));
    }

    [Fact]
    public void ForgottenSourceStartsOver()
    {
        var detector = new RefillDetector();
        detector.Observe("Codex", Single(10, ResetAt), Now);
        detector.Forget("Codex");

        Assert.Empty(detector.Observe("Codex", Single(100, ResetAt.AddHours(5)), ResetAt.AddMinutes(1)));
    }

    [Fact]
    public void NextWatchedResetIsEarliestResetOfLimitsUsedMoreThanHalf()
    {
        var view = View(new MeterSection("사용 한도",
        [
            new MeterGauge("5시간 한도", 80, Now.AddMinutes(30)),
            new MeterGauge("주간 한도", 40, Now.AddDays(2)),
            new MeterGauge("Sonnet 주간", 10, Now.AddHours(20)),
            new MeterGauge("Opus 주간", 5, null),
        ]));

        Assert.Equal(Now.AddHours(20), RefillDetector.NextWatchedReset(view, Now));
        Assert.Null(RefillDetector.NextWatchedReset(view, Now.AddDays(3)));
        Assert.Null(RefillDetector.NextWatchedReset(Single(100, Now.AddHours(1)), Now));
    }

    [Fact]
    public void DescribesRefilledLimits()
    {
        Assert.Equal(
            ("Claude 한도가 다시 찼습니다", "이제 5시간 100% 남았습니다."),
            RefillDetector.Describe("Claude", [new RefilledLimit("5시간 한도", 8, 100)]));
        Assert.Equal(
            ("Agy 한도가 다시 찼습니다", "이제 Gemini Models 5시간 100% · Gemini Models 주간 97% 남았습니다."),
            RefillDetector.Describe("Agy", [new RefilledLimit("Gemini Models 5시간 한도", 3, 100), new RefilledLimit("Gemini Models 주간 한도", 20, 97)]));
    }
}
