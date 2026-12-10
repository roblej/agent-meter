namespace AgentMeter.Core.Display;

/// <summary>초기화되어 다시 찬 한도 하나(알림 문구용).</summary>
/// <param name="Label">예: "5시간 한도". 같은 이름의 한도가 여러 묶음에 있으면 묶음 이름을 앞에 붙입니다(예: "Gemini Models 5시간 한도").</param>
/// <param name="PreviousRemainingPercent">초기화 전에 마지막으로 본 남은 비율.</param>
/// <param name="RemainingPercent">지금 남은 비율. 응답에서 빠진 한도(창이 끝남)는 100으로 봅니다.</param>
public sealed record RefilledLimit(string Label, int PreviousRemainingPercent, int RemainingPercent);

/// <summary>
/// 조회할 때마다 한도(게이지)별 남은 비율과 초기화 시각을 기억해 두었다가, 초기화 시각이 지나 다시 찬 한도를 찾습니다.
/// 알림이 쓸모 있도록 절반 넘게 쓴(남은 비율이 <see cref="NotifyAtOrBelowPercent"/>% 이하였던) 한도만 봅니다.
/// </summary>
public sealed class RefillDetector
{
    /// <summary>초기화 전에 남은 비율이 이 값 이하였던 한도만 알립니다.</summary>
    public const int NotifyAtOrBelowPercent = 50;

    /// <summary>PC 시계가 서버보다 조금 늦어도 초기화를 알아보도록 둔 여유.</summary>
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(2);

    private readonly Dictionary<string, Dictionary<string, Observation>> _lastBySource = new();

    private sealed record Observation(string Label, int RemainingPercent, DateTimeOffset? ResetsAt);

    /// <summary>
    /// 새 조회 결과를 기억하고, 지난번 결과와 비교해 다시 찬 한도를 돌려줍니다.
    /// 처음 보는 <paramref name="source"/>(예: 앱을 막 켰을 때)는 비교할 것이 없어 빈 목록을 돌려줍니다.
    /// </summary>
    public IReadOnlyList<RefilledLimit> Observe(string source, MeterView view, DateTimeOffset now)
    {
        var current = Index(view);
        if (!_lastBySource.TryGetValue(source, out var previous))
        {
            _lastBySource[source] = current;
            return [];
        }

        var refilled = new List<RefilledLimit>();
        foreach (var (key, before) in previous)
        {
            var resetPassed = before.ResetsAt is { } resetsAt && now >= resetsAt - ClockTolerance;
            var watched = resetPassed && before.RemainingPercent <= NotifyAtOrBelowPercent;
            if (current.TryGetValue(key, out var after))
            {
                if (watched && after.RemainingPercent > before.RemainingPercent)
                {
                    refilled.Add(new RefilledLimit(after.Label, before.RemainingPercent, after.RemainingPercent));
                }
            }
            else if (resetPassed)
            {
                // 초기화 시각이 지나 응답에서 빠진 한도는 창이 끝나 다시 찬 것으로 봅니다(예: 쓰지 않는 동안의 Claude 5시간 한도).
                if (watched)
                {
                    refilled.Add(new RefilledLimit(before.Label, before.RemainingPercent, 100));
                }
            }
            else if (before.ResetsAt is not null)
            {
                // 아직 초기화 전인데 잠시 응답에서 빠진 한도는 계속 지켜봅니다.
                current[key] = before;
            }
        }

        _lastBySource[source] = current;
        return refilled;
    }

    /// <summary>숨긴 에이전트처럼 한동안 조회하지 않을 대상의 기록을 지웁니다(다시 보일 때 오래된 값과 비교하지 않도록).</summary>
    public void Forget(string source) => _lastBySource.Remove(source);

    /// <summary>알릴 만큼 쓴(남은 비율이 기준 이하인) 한도 중 <paramref name="after"/> 뒤에 가장 먼저 초기화되는 시각.</summary>
    public static DateTimeOffset? NextWatchedReset(MeterView view, DateTimeOffset after) =>
        view.Sections
            .SelectMany(section => section.Gauges)
            .Where(gauge => gauge.RemainingPercent <= NotifyAtOrBelowPercent && gauge.ResetsAt > after)
            .Min(gauge => gauge.ResetsAt);

    /// <summary>알림 제목과 본문. 예: ("Claude 한도가 다시 찼습니다", "이제 5시간 100% · 주간 98% 남았습니다.")</summary>
    public static (string Title, string Body) Describe(string providerName, IReadOnlyList<RefilledLimit> limits)
    {
        var parts = limits.Select(limit => $"{MeterText.ShortLabel(limit.Label)} {limit.RemainingPercent}%");
        return ($"{providerName} 한도가 다시 찼습니다", $"이제 {string.Join(" · ", parts)} 남았습니다.");
    }

    private static Dictionary<string, Observation> Index(MeterView view)
    {
        var gauges = view.Sections
            .SelectMany(section => section.Gauges, (section, gauge) => (Section: section.Title, Gauge: gauge))
            .ToList();
        var repeated = gauges
            .GroupBy(item => item.Gauge.Label)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet();

        var index = new Dictionary<string, Observation>();
        foreach (var (section, gauge) in gauges)
        {
            var label = repeated.Contains(gauge.Label) ? $"{section} {gauge.Label}" : gauge.Label;
            index[$"{section} / {gauge.Label}"] = new Observation(label, gauge.RemainingPercent, gauge.ResetsAt);
        }
        return index;
    }
}
