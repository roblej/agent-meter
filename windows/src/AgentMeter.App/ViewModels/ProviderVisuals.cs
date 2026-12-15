using System.Windows.Media;
using AgentMeter.Core;
using Drawing = System.Drawing;

namespace AgentMeter.App.ViewModels;

/// <summary>
/// 에이전트별 강조색(요금제 배지 등). macOS 통합 앱처럼 Codex 는 파랑, Claude 는 주황 배지를 씁니다.
/// </summary>
internal sealed class ProviderVisuals
{
    private ProviderVisuals(Color accent)
    {
        Accent = accent;
        AccentBrush = Freeze(new SolidColorBrush(accent));
        AccentSoftBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x24, accent.R, accent.G, accent.B)));
        AccentLightBrush = Freeze(new SolidColorBrush(Lighten(accent, 0.35)));
    }

    public Color Accent { get; }

    public SolidColorBrush AccentBrush { get; }

    public SolidColorBrush AccentSoftBrush { get; }

    /// <summary>어두운 배경 위 글자용으로 밝게 만든 색.</summary>
    public SolidColorBrush AccentLightBrush { get; }

    public Drawing.Color DrawingAccent => Drawing.Color.FromArgb(Accent.R, Accent.G, Accent.B);

    /// <summary>트레이 아이콘(대체 표시)에 쓰는 Agent Meter 대표색.</summary>
    public static Drawing.Color AppAccent { get; } = Drawing.Color.FromArgb(0x0A, 0x6C, 0xFF);

    public static ProviderVisuals For(ProviderId id) => id switch
    {
        ProviderId.Codex => Codex,
        ProviderId.Claude => Claude,
        ProviderId.OpenCode => OpenCode,
        _ => Agy,
    };

    private static readonly ProviderVisuals Codex = new(Color.FromRgb(0x0A, 0x6C, 0xFF));
    private static readonly ProviderVisuals Claude = new(Color.FromRgb(0xE0, 0x7A, 0x00));
    private static readonly ProviderVisuals Agy = new(Color.FromRgb(0x6D, 0x4A, 0xE8));
    private static readonly ProviderVisuals OpenCode = new(Color.FromRgb(0x0D, 0x94, 0x88));

    private static Color Lighten(Color color, double amount) => Color.FromRgb(
        (byte)(color.R + (255 - color.R) * amount),
        (byte)(color.G + (255 - color.G) * amount),
        (byte)(color.B + (255 - color.B) * amount));

    private static SolidColorBrush Freeze(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }
}
