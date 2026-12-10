using System.Globalization;
using System.Windows.Media;
using AgentMeter.App.Infrastructure;
using AgentMeter.Core;
using AgentMeter.Core.Display;

namespace AgentMeter.App.ViewModels;

/// <summary>
/// 통합 팝업 안의 에이전트 구역 하나(macOS 통합 앱의 providerSection)의 화면 상태입니다.
/// </summary>
internal sealed class ProviderViewModel : ObservableObject
{
    private static readonly CultureInfo Korean = CultureInfo.GetCultureInfo("ko-KR");
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    private static readonly FontFamily TextFont = new("Segoe UI");

    private readonly UsageStore _store;
    private readonly ProviderVisuals _visuals;
    private bool _showDivider;

    public ProviderViewModel(UsageStore store, ProviderVisuals visuals)
    {
        _store = store;
        _visuals = visuals;
        Rebuild();
    }

    public ProviderId Id => _store.Provider.Id;

    public string Name => _store.Provider.Name;

    /// <summary>위 구역과의 구분선(첫 구역이 아니면 true).</summary>
    public bool ShowDivider
    {
        get => _showDivider;
        set
        {
            if (_showDivider != value)
            {
                _showDivider = value;
                RaiseChanged();
            }
        }
    }

    public Brush AccentBrush => ThemeManager.IsDark ? _visuals.AccentLightBrush : _visuals.AccentBrush;

    public Brush AccentSoftBrush => _visuals.AccentSoftBrush;

    public string? PlanBadge { get; private set; }

    public bool HasPlanBadge => PlanBadge is not null;

    public string? InfoTitle { get; private set; }

    public string? InfoText { get; private set; }

    public bool HasInfo => InfoText is not null;

    /// <summary>"업데이트 오후 3:42" 또는 "업데이트 중"</summary>
    public string? StatusText { get; private set; }

    public bool CanRefresh => !_store.IsLoading;

    public bool IsLoading => _store.IsLoading;

    /// <summary>Codex 처럼 제목 없이 크게 보여 주는 게이지 카드.</summary>
    public IReadOnlyList<GaugeItem> ProminentGauges { get; private set; } = [];

    public bool HasProminentGauges => ProminentGauges.Count > 0;

    public IReadOnlyList<SectionItem> Sections { get; private set; } = [];

    public IReadOnlyList<MetricItem> Metrics { get; private set; } = [];

    public bool HasMetrics => Metrics.Count > 0;

    public IReadOnlyList<NoteItem> Notes { get; private set; } = [];

    public bool HasNotes => Notes.Count > 0;

    public bool ShowContent { get; private set; }

    public bool ShowInlineLoading { get; private set; }

    public bool ShowInlineEmpty { get; private set; }

    public string? ErrorMessage { get; private set; }

    public bool HasError => ErrorMessage is not null;

    /// <summary>오류 상자의 "로그인"/"설치 후 로그인" 버튼 글자.</summary>
    public string SetupActionText { get; private set; } = "";

    public bool ShowSetupAction => HasError && SetupActionText.Length > 0;

    /// <summary>스토어 상태와 현재 시각으로 화면 값을 다시 계산합니다(초기화까지 남은 시간 갱신 포함).</summary>
    public void Rebuild()
    {
        var now = DateTimeOffset.Now;
        var snapshot = _store.Snapshot;

        StatusText = _store.IsLoading
            ? "업데이트 중"
            : _store.LastUpdated is { } updated
                ? $"업데이트 {updated.ToString("tt h:mm", Korean)}"
                : null;

        PlanBadge = snapshot?.PlanBadge;
        InfoTitle = snapshot?.InfoTitle;
        InfoText = snapshot?.InfoText;

        var sections = snapshot?.Sections ?? [];
        ProminentGauges = sections
            .Where(section => section.Prominent)
            .SelectMany(section => section.Gauges)
            .Select(gauge => ToGaugeItem(gauge, now))
            .ToList();
        Sections = sections
            .Where(section => !section.Prominent)
            .Select(section => new SectionItem(section.Title, section.InfoText, section.Gauges.Select(gauge => ToGaugeItem(gauge, now)).ToList()))
            .ToList();
        Metrics = snapshot?.Metrics.Select(ToMetricItem).ToList() ?? [];
        Notes = snapshot?.Notes.Select(ToNoteItem).ToList() ?? [];

        ShowContent = snapshot is not null;
        ShowInlineLoading = snapshot is null && _store.IsLoading;
        // 오류가 있으면 오류 상자(로그인 버튼 포함)만 보여 줍니다.
        ShowInlineEmpty = snapshot is null && !_store.IsLoading && _store.ErrorMessage is null;
        ErrorMessage = _store.ErrorMessage;
        SetupActionText = ErrorMessage is null ? "" : SetupActions.ButtonText(_store.Provider);

        RaiseAllChanged();
    }

    private static GaugeItem ToGaugeItem(MeterGauge gauge, DateTimeOffset now)
    {
        var relative = gauge.ResetsAt is { } resetsAt ? ResetTimeFormatter.FormatRelative(resetsAt, now) : null;
        // 큰 카드는 macOS 처럼 "초기화까지 3시간 12분" 으로 씁니다.
        var prominent = relative is null ? null
            : relative.EndsWith(" 후", StringComparison.Ordinal) ? $"초기화까지 {relative[..^2]}"
            : relative;
        return new GaugeItem(
            gauge.Label,
            gauge.RemainingPercent,
            relative ?? "사용 내역 없음",
            prominent,
            gauge.ResetsAt is { } at ? $"초기화: {ResetTimeFormatter.FormatAbsolute(at, now)}" : null,
            ThemeManager.GaugeBrush(gauge.RemainingPercent));
    }

    private static MetricItem ToMetricItem(MeterMetric metric)
    {
        var (glyph, font, brushKey) = metric.Icon switch
        {
            MetricIcon.Bolt => (Glyph(0xE945), IconFont, "Brush.Metric.Orange"),
            MetricIcon.Sum => ("Σ", TextFont, "Brush.Metric.Purple"),
            MetricIcon.Streak => (Glyph(0xE787), IconFont, "Brush.Metric.Red"),
            _ => (Glyph(0xE710), IconFont, "Brush.Metric.Orange"),
        };
        return new MetricItem(glyph, font, ThemeManager.Resource(brushKey), metric.Value, metric.Title, metric.InfoText);
    }

    private NoteItem ToNoteItem(MeterNote note) =>
        new(Glyph(0xE710), AccentBrush, note.Title, note.Detail);

    private static string Glyph(int codePoint) => char.ConvertFromUtf32(codePoint);
}

internal sealed record SectionItem(string Title, string? InfoText, IReadOnlyList<GaugeItem> Gauges)
{
    public bool HasInfo => InfoText is not null;

    /// <summary>카드는 한 줄에 최대 두 개.</summary>
    public int Columns => Math.Clamp(Gauges.Count, 1, 2);
}

/// <param name="ResetText">작은 카드용: "3시간 12분 후" 또는 "사용 내역 없음"</param>
/// <param name="ProminentResetText">큰 카드용: "초기화까지 3시간 12분"</param>
internal sealed record GaugeItem(string Label, int Remaining, string ResetText, string? ProminentResetText, string? ResetTooltip, Brush Brush)
{
    public double Value => Remaining;

    public string PercentText => $"{Remaining}%";

    public string RemainingText => $"{Remaining}% 남음";

    public bool HasProminentResetText => ProminentResetText is not null;
}

internal sealed record MetricItem(string Glyph, FontFamily GlyphFont, Brush GlyphBrush, string Value, string Title, string? InfoText)
{
    public bool HasInfo => InfoText is not null;

    public string InfoTitle => $"{Title} 집계 기준";
}

internal sealed record NoteItem(string Glyph, Brush GlyphBrush, string Title, string? Detail)
{
    public bool HasDetail => Detail is not null;
}
