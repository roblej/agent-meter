namespace AgentMeter.Core.Display;

public enum MetricIcon
{
    Bolt,
    Sum,
    Streak,
    Plus,
}

/// <summary>원형 게이지 카드 하나(예: "5시간 한도 67% 남음").</summary>
public sealed record MeterGauge(string Label, int RemainingPercent, DateTimeOffset? ResetsAt);

/// <summary>게이지 카드 묶음(예: "전체 사용 한도").</summary>
/// <param name="Prominent">true 면 제목 없이 큰 게이지 카드로 보여 줍니다(macOS 통합 앱의 Codex 카드).</param>
public sealed record MeterSection(string Title, IReadOnlyList<MeterGauge> Gauges, string? InfoText = null, bool Prominent = false);

/// <summary>숫자 카드(예: Codex의 일일 토큰).</summary>
public sealed record MeterMetric(MetricIcon Icon, string Value, string Title, string? InfoText = null);

/// <summary>알림 카드(예: Claude 추가 사용량 활성화).</summary>
public sealed record MeterNote(MetricIcon Icon, string Title, string? Detail);

/// <summary>
/// 세 에이전트의 서로 다른 응답을 팝업·트레이에서 같은 방식으로 그리기 위한 공통 화면 모델입니다.
/// </summary>
public sealed record MeterView
{
    public string? PlanBadge { get; init; }

    public string? InfoTitle { get; init; }

    public string? InfoText { get; init; }

    public IReadOnlyList<MeterSection> Sections { get; init; } = [];

    public IReadOnlyList<MeterMetric> Metrics { get; init; } = [];

    public IReadOnlyList<MeterNote> Notes { get; init; } = [];

    /// <summary>트레이 아이콘에 표시할 남은 비율(가장 빠듯한 한도 기준).</summary>
    public int HeadlineRemainingPercent { get; init; } = 100;

    /// <summary>툴팁용 한 줄 요약. 예: "5시간 67% · 주간 87%"</summary>
    public string Summary { get; init; } = "";

    /// <summary>작업 표시줄에 두 줄로 보여 줄 값(macOS 상단바의 Agy "5h / 7d" 표시). 없으면 한 줄로 보여 줍니다.</summary>
    public IReadOnlyList<(string Label, int Percent)>? StackedReadout { get; init; }

    /// <summary>작업 표시줄 한 줄 글자를 바꿀 때(예: Agy 에 5시간 한도만 있으면 "5h 62%").</summary>
    public string? CompactText { get; init; }
}

public static class MeterText
{
    /// <summary>"5시간 한도" → "5시간" 처럼 끝의 " 한도"를 뗍니다.</summary>
    public static string ShortLabel(string label)
    {
        const string suffix = " 한도";
        return label.EndsWith(suffix, StringComparison.Ordinal) ? label[..^suffix.Length] : label;
    }
}
