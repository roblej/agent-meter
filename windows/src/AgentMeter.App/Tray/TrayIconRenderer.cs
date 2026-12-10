using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;

namespace AgentMeter.App.Tray;

internal enum TrayVisualKind
{
    Loading,
    Error,
    Value,
}

/// <summary>트레이 아이콘에 그릴 상태. Value 일 때 Percent 는 남은 비율(0~100).</summary>
internal readonly record struct TrayVisual(TrayVisualKind Kind, int Percent = 0)
{
    public static TrayVisual Loading => new(TrayVisualKind.Loading);

    public static TrayVisual Error => new(TrayVisualKind.Error);

    public static TrayVisual Value(int remainingPercent) => new(TrayVisualKind.Value, Math.Clamp(remainingPercent, 0, 100));
}

/// <summary>
/// Windows 트레이에는 아이콘 옆에 글자를 쓸 수 없으므로, 에이전트 색의 둥근 사각형 안에
/// 남은 % 숫자를 직접 그립니다. 15% 이하이면 빨간 배경으로 바꿔 경고합니다.
/// </summary>
internal static class TrayIconRenderer
{
    public const int CriticalPercent = 15;

    private static readonly Color CriticalColor = Color.FromArgb(0xD9, 0x2D, 0x20);
    private static readonly Color ErrorColor = Color.FromArgb(0x6B, 0x72, 0x80);
    private static readonly Lazy<FontFamily> NumberFont = new(ResolveNumberFont);

    public static Bitmap Render(TrayVisual visual, Color accent, int size)
    {
        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.Transparent);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        var scale = size / 16f;
        var background = visual.Kind switch
        {
            TrayVisualKind.Error => ErrorColor,
            TrayVisualKind.Value when visual.Percent <= CriticalPercent => CriticalColor,
            _ => accent,
        };

        using (var path = RoundedRectangle(new RectangleF(0, 0, size, size), 3.5f * scale))
        using (var brush = new SolidBrush(background))
        {
            graphics.FillPath(brush, path);
        }

        switch (visual.Kind)
        {
            case TrayVisualKind.Value:
                DrawCenteredText(graphics, visual.Percent.ToString(CultureInfo.InvariantCulture), size, scale);
                break;
            case TrayVisualKind.Error:
                DrawCenteredText(graphics, "!", size, scale);
                break;
            default:
                DrawLoadingDots(graphics, size, scale);
                break;
        }
        return bitmap;
    }

    private static void DrawCenteredText(Graphics graphics, string text, int size, float scale)
    {
        // 가변 폰트(Bahnschrift)는 윤곽선이 겹치므로 Winding 으로 채워야 겹친 곳이 구멍으로 뚫리지 않습니다.
        using var path = new GraphicsPath(FillMode.Winding);
        path.AddString(text, NumberFont.Value, (int)FontStyle.Bold, 100f, PointF.Empty, StringFormat.GenericTypographic);
        var bounds = path.GetBounds();
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        // 두 자리는 크게, 세 자리(100)는 폭에 맞춰 줄입니다.
        var maxWidth = size - 2.6f * scale;
        var maxHeight = size * (text.Length >= 3 ? 0.56f : 0.68f);
        var factor = Math.Min(maxWidth / bounds.Width, maxHeight / bounds.Height);

        using var matrix = new Matrix();
        matrix.Translate(size / 2f, size / 2f);
        matrix.Scale(factor, factor);
        matrix.Translate(-(bounds.X + bounds.Width / 2f), -(bounds.Y + bounds.Height / 2f));
        path.Transform(matrix);
        graphics.FillPath(Brushes.White, path);
    }

    private static void DrawLoadingDots(Graphics graphics, int size, float scale)
    {
        var radius = 1.35f * scale;
        var spacing = 4.2f * scale;
        var center = size / 2f;
        using var brush = new SolidBrush(Color.FromArgb(235, 255, 255, 255));
        for (var index = -1; index <= 1; index++)
        {
            var x = center + index * spacing;
            graphics.FillEllipse(brush, x - radius, center - radius, radius * 2, radius * 2);
        }
    }

    private static GraphicsPath RoundedRectangle(RectangleF rect, float radius)
    {
        var diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
        path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>좁은 칸에 숫자를 크게 넣기 위해 폭이 좁은 Bahnschrift 를 우선 쓰고, 없으면 Segoe UI 를 씁니다.</summary>
    private static FontFamily ResolveNumberFont()
    {
        foreach (var name in new[] { "Bahnschrift SemiBold Condensed", "Bahnschrift Condensed", "Bahnschrift", "Segoe UI" })
        {
            try
            {
                return new FontFamily(name);
            }
            catch (ArgumentException)
            {
            }
        }
        return FontFamily.GenericSansSerif;
    }
}
