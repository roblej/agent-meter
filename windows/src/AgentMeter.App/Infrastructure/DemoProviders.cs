using System.Drawing.Imaging;
using AgentMeter.App.Tray;
using AgentMeter.App.ViewModels;
using AgentMeter.Core;
using AgentMeter.Core.Agy;
using AgentMeter.Core.Claude;
using AgentMeter.Core.Codex;
using AgentMeter.Core.Display;
using AgentMeter.Core.OpenCode;

namespace AgentMeter.App.Infrastructure;

/// <summary>
/// 개발·스크린샷용 가짜 데이터 공급자입니다(`AgentMeter.exe --demo`).
/// CLI 가 설치되지 않은 PC 에서도 모든 에이전트의 화면을 확인할 수 있습니다.
/// </summary>
internal sealed class DemoProvider(ProviderId id, string name, string appTitle, ProviderSetup setup, Func<MeterView> build) : IUsageProvider
{
    public ProviderId Id => id;

    public string Name => name;

    public string AppTitle => appTitle;

    public ProviderSetup Setup => setup;

    public bool IsAvailable() => true;

    public string? FindCli() => null;

    public bool IsCliInstalled() => true;

    public async Task<MeterView> FetchAsync(CancellationToken cancellationToken = default)
    {
        await Task.Delay(600, cancellationToken);
        return build();
    }

    public static IReadOnlyList<IUsageProvider> CreateAll() =>
    [
        new DemoProvider(ProviderId.Codex, "Codex", "Codex Meter", ProviderSetups.Codex, BuildCodex),
        new DemoProvider(ProviderId.Claude, "Claude", "Claude Meter", ProviderSetups.Claude, BuildClaude),
        new DemoProvider(ProviderId.Agy, "Agy", "Agy Meter", ProviderSetups.Agy, BuildAgy),
        new DemoProvider(ProviderId.OpenCode, "OpenCode", "OpenCode Meter", ProviderSetups.OpenCode, BuildOpenCode),
    ];

    private static MeterView BuildClaude()
    {
        var now = DateTimeOffset.Now;
        return MeterMapper.FromClaude(new ClaudeUsageSnapshot(
            "max",
            [
                new ClaudeQuotaWindow("five_hour", "5시간 한도", 33, now.AddHours(2).AddMinutes(15)),
                new ClaudeQuotaWindow("seven_day", "주간 한도", 13, now.AddDays(4).AddHours(3)),
            ],
            [
                new ClaudeQuotaWindow("seven_day_sonnet", "Sonnet 주간", 1, now.AddDays(3).AddHours(20)),
                new ClaudeQuotaWindow("seven_day_opus", "Opus 주간", 58, now.AddDays(3).AddHours(20)),
            ],
            new ClaudeExtraUsage(true, 50, 12.5, 25)));
    }

    /// <summary>AGENT_METER_DEMO_REFILL=1 이면 Codex 5시간 한도(8% 남음)가 실행 45초 뒤 초기화됩니다(한도 알림 확인용).</summary>
    private static readonly DateTimeOffset? DemoRefillAt =
        Environment.GetEnvironmentVariable("AGENT_METER_DEMO_REFILL") == "1" ? DateTimeOffset.Now.AddSeconds(45) : null;

    private static MeterView BuildCodex()
    {
        var now = DateTimeOffset.Now;
        var primary = DemoRefillAt is not { } refillAt
            ? new CodexRateWindow(30, 300, now.AddHours(3).AddMinutes(12))
            : now < refillAt ? new CodexRateWindow(92, 300, refillAt) : new CodexRateWindow(0, 300, refillAt.AddHours(5));
        return MeterMapper.FromCodex(new CodexUsageSnapshot(
            primary,
            new CodexRateWindow(92, 10_080, now.AddDays(5).AddHours(2)),
            "plus"));
    }

    private static MeterView BuildOpenCode()
    {
        var now = DateTimeOffset.Now;
        return MeterMapper.FromOpenCode(new OpenCodeUsageSnapshot(
            "Go",
            [
                new OpenCodeQuotaWindow("rolling", "5시간 한도", 15, "ok", now.AddHours(3)),
                new OpenCodeQuotaWindow("weekly", "주간 한도", 42, "ok", now.AddDays(4)),
                new OpenCodeQuotaWindow("monthly", "월간 한도", 20, "ok", now.AddDays(20)),
            ]));
    }

    private static MeterView BuildAgy()
    {
        var now = DateTimeOffset.Now;
        return MeterMapper.FromAgy(new AgyUsageSnapshot(
            "Within each group, models share a weekly limit and a 5-hour limit.",
            [
                new AgyModelGroup("Gemini Models", "Gemini Models", "Models within this group: Gemini 4 Neon, Gemini 4 Carbon",
                [
                    new AgyQuotaBucket("gemini-5h", "Five Hour Limit Remaining", null, "5h", 0.62, now.AddHours(3)),
                    new AgyQuotaBucket("gemini-weekly", "Weekly Limit Remaining", null, "weekly", 0.978, now.AddDays(6)),
                ]),
                new AgyModelGroup("Claude and GPT models", "Claude and GPT models", "Models within this group: Claude Opus 5.5",
                [
                    new AgyQuotaBucket("3p-5h", "Five Hour Limit Remaining", null, "5h", 1, null),
                    new AgyQuotaBucket("3p-weekly", "Weekly Limit Remaining", null, "weekly", 1, null),
                ]),
            ]));
    }
}

internal static class TrayIconExporter
{
    /// <summary>`AgentMeter.exe --export-icons=폴더` : 트레이 아이콘을 여러 크기·상태로 PNG 로 저장합니다.</summary>
    public static void Export(string directory)
    {
        Directory.CreateDirectory(directory);
        var visuals = new (string Name, TrayVisual Visual)[]
        {
            ("loading", TrayVisual.Loading),
            ("error", TrayVisual.Error),
            ("v7", TrayVisual.Value(7)),
            ("v42", TrayVisual.Value(42)),
            ("v87", TrayVisual.Value(87)),
            ("v100", TrayVisual.Value(100)),
        };
        foreach (var id in Enum.GetValues<ProviderId>())
        {
            var accent = ProviderVisuals.For(id).DrawingAccent;
            foreach (var size in new[] { 16, 20, 24, 32 })
            {
                foreach (var (name, visual) in visuals)
                {
                    using var bitmap = TrayIconRenderer.Render(visual, accent, size);
                    bitmap.Save(Path.Combine(directory, $"{id.ToString().ToLowerInvariant()}-{name}-{size}.png"), ImageFormat.Png);
                }
            }
        }

        // 작업 표시줄 표시 샘플(배율 100%/150%, 밝은/어두운 작업 표시줄, 마우스를 올린 상태 포함)
        var items = new List<Taskbar.BandItem>
        {
            new(ProviderId.Codex, Taskbar.BandStatus.Critical, "8%"),
            new(ProviderId.Claude, Taskbar.BandStatus.Normal, "42%"),
            new(ProviderId.Agy, Taskbar.BandStatus.Normal, null, [("5h", "62%"), ("7d", "98%")]),
        };
        var states = new List<Taskbar.BandItem>
        {
            new(ProviderId.Codex, Taskbar.BandStatus.Loading, null),
            new(ProviderId.Claude, Taskbar.BandStatus.Error, null),
            new(ProviderId.Agy, Taskbar.BandStatus.Warning, "5h 35%"),
        };
        foreach (var scale in new[] { 1f, 1.5f })
        {
            foreach (var light in new[] { true, false })
            {
                var height = (int)Math.Round(48 * scale);
                foreach (var (suffix, list, hover) in new[] { ("", items, false), ("-hover", items, true), ("-states", states, false) })
                {
                    var result = Taskbar.TaskbarBandRenderer.Render(list, scale, height, light, hover, pressed: false);
                    using (result.Bitmap)
                    {
                        var name = $"band-{(light ? "light" : "dark")}-{scale * 100:0}{suffix}.png";
                        result.Bitmap.Save(Path.Combine(directory, name), ImageFormat.Png);
                    }
                }
            }
        }
    }
}
