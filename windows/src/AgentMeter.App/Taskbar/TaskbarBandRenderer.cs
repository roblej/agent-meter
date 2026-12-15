using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using AgentMeter.Core;

namespace AgentMeter.App.Taskbar;

internal enum BandStatus
{
    Normal,
    Warning,
    Critical,
    Loading,
    Error,
}

/// <summary>
/// 작업 표시줄 표시의 한 칸. Value 는 "42%" 같은 한 줄 글자, Stacked 가 있으면 두 줄("5h 62%" / "7d 98%")로 그립니다.
/// </summary>
internal sealed record BandItem(ProviderId Id, BandStatus Status, string? Value, IReadOnlyList<(string Label, string Value)>? Stacked = null);

/// <summary>
/// macOS 통합 앱의 상단바(StatusBarRenderer)와 같은 모양으로 작업 표시줄 표시를 그립니다.
/// 칸마다 [에이전트 로고 + 남은 %] 를 한 줄로 쓰고, 칸 사이에 얇은 세로 구분선을 넣습니다.
/// 배경은 투명하고 글자·로고는 작업 표시줄 테마(밝음/어두움)에 맞춘 한 가지 색입니다.
/// </summary>
internal static class TaskbarBandRenderer
{
    private const float PaddingX = 8f;
    private const float IconSize = 18f;
    private const float IconTextGap = 4f;
    private const float SegmentGap = 12f;
    private const float DividerHeight = 14f;
    private const float SingleLineFontSize = 13.5f;
    private const float StackedFontSize = 11.5f;

    private static readonly Lazy<FontFamily?> IconFont = new(() =>
    {
        foreach (var name in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
        {
            try
            {
                return new FontFamily(name);
            }
            catch (ArgumentException)
            {
            }
        }
        return null;
    });

    public sealed record Result(Bitmap Bitmap);

    public static Size Measure(IReadOnlyList<BandItem> items, float scale, int height)
    {
        using var probe = new Bitmap(1, 1);
        using var graphics = Graphics.FromImage(probe);
        using var fonts = new BandFonts(scale);
        var width = PaddingX * scale * 2 + SegmentWidths(graphics, fonts, items, scale).Sum() + SegmentGap * scale * Math.Max(0, items.Count - 1);
        return new Size((int)Math.Ceiling(width), height);
    }

    public static Result Render(IReadOnlyList<BandItem> items, float scale, int height, bool lightTaskbar, bool hover, bool pressed)
    {
        var size = Measure(items, scale, height);
        var bitmap = new Bitmap(Math.Max(1, size.Width), Math.Max(1, height), PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        // 알파 0 픽셀은 마우스가 통과하므로, 거의 보이지 않는 값(1)으로 채워 표시 전체를 누를 수 있게 합니다.
        graphics.Clear(Color.FromArgb(1, 0, 0, 0));
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        var palette = new BandPalette(lightTaskbar);
        if (hover)
        {
            var inset = 4f * scale;
            using var path = RoundedRectangle(new RectangleF(0, inset, size.Width, height - inset * 2), 4f * scale);
            using var brush = new SolidBrush(pressed ? palette.Pressed : palette.Hover);
            graphics.FillPath(brush, path);
        }

        using var fonts = new BandFonts(scale);
        var widths = SegmentWidths(graphics, fonts, items, scale);
        var x = PaddingX * scale;
        var centerY = height / 2f;
        for (var index = 0; index < items.Count; index++)
        {
            if (index > 0)
            {
                var dividerX = (float)Math.Floor(x + SegmentGap * scale / 2f) + 0.5f;
                using var dividerPen = new Pen(palette.Divider, Math.Max(1f, scale * 0.75f));
                graphics.DrawLine(dividerPen, dividerX, centerY - DividerHeight * scale / 2f, dividerX, centerY + DividerHeight * scale / 2f);
                x += SegmentGap * scale;
            }
            DrawSegment(graphics, fonts, palette, items[index], x, centerY, scale);
            x += widths[index];
        }
        return new Result(bitmap);
    }

    private static void DrawSegment(Graphics graphics, BandFonts fonts, BandPalette palette, BandItem item, float x, float centerY, float scale)
    {
        var iconCenterX = x + IconSize * scale / 2f;
        DrawIcon(graphics, palette, item, iconCenterX, centerY, scale);

        var format = StringFormat.GenericTypographic;
        var textX = x + (IconSize + IconTextGap) * scale;
        using var valueBrush = new SolidBrush(palette.ValueColor(item.Status));

        if (item.Stacked is { Count: > 0 } lines)
        {
            // Agy: 왼쪽 열에 "5h"/"7d", 오른쪽 열에 값(오른쪽 정렬)
            using var labelBrush = new SolidBrush(palette.Secondary);
            var labelWidth = lines.Max(line => graphics.MeasureString(line.Label, fonts.StackedLabel, PointF.Empty, format).Width);
            var valueWidth = lines.Max(line => graphics.MeasureString(line.Value, fonts.StackedValue, PointF.Empty, format).Width);
            var lineHeight = fonts.StackedValue.GetHeight(graphics) * 0.92f;
            var top = centerY - lineHeight * lines.Count / 2f;
            for (var index = 0; index < lines.Count; index++)
            {
                var (label, value) = lines[index];
                var y = top + index * lineHeight;
                graphics.DrawString(label, fonts.StackedLabel, labelBrush, textX, y, format);
                var valueSize = graphics.MeasureString(value, fonts.StackedValue, PointF.Empty, format);
                graphics.DrawString(value, fonts.StackedValue, valueBrush, textX + labelWidth + 3f * scale + valueWidth - valueSize.Width, y, format);
            }
            return;
        }

        if (!string.IsNullOrEmpty(item.Value))
        {
            var textSize = graphics.MeasureString(item.Value, fonts.Single, PointF.Empty, format);
            var textHeight = fonts.Single.GetHeight(graphics);
            graphics.DrawString(item.Value, fonts.Single, valueBrush, textX, centerY - textHeight / 2f + (textHeight - textSize.Height) / 2f, format);
        }
    }

    private static List<float> SegmentWidths(Graphics graphics, BandFonts fonts, IReadOnlyList<BandItem> items, float scale)
    {
        var format = StringFormat.GenericTypographic;
        var widths = new List<float>();
        foreach (var item in items)
        {
            var width = IconSize * scale;
            if (item.Stacked is { Count: > 0 } lines)
            {
                var labelWidth = lines.Max(line => graphics.MeasureString(line.Label, fonts.StackedLabel, PointF.Empty, format).Width);
                var valueWidth = lines.Max(line => graphics.MeasureString(line.Value, fonts.StackedValue, PointF.Empty, format).Width);
                width += IconTextGap * scale + labelWidth + 3f * scale + valueWidth;
            }
            else if (!string.IsNullOrEmpty(item.Value))
            {
                width += IconTextGap * scale + graphics.MeasureString(item.Value, fonts.Single, PointF.Empty, format).Width;
            }
            widths.Add(width);
        }
        return widths;
    }

    /// <summary>로고(정상) 또는 상태 기호(불러오는 중·오류, 값이 아직 없을 때)를 그립니다.</summary>
    private static void DrawIcon(Graphics graphics, BandPalette palette, BandItem item, float cx, float cy, float scale)
    {
        if (item.Status is BandStatus.Loading or BandStatus.Error && item.Value is null && item.Stacked is null)
        {
            var glyph = item.Status == BandStatus.Loading ? char.ConvertFromUtf32(0xE72C) : char.ConvertFromUtf32(0xE783);
            if (IconFont.Value is { } family)
            {
                using var font = new Font(family, 13f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
                using var brush = new SolidBrush(item.Status == BandStatus.Error ? palette.ValueColor(BandStatus.Error) : palette.Primary);
                var glyphSize = graphics.MeasureString(glyph, font, PointF.Empty, StringFormat.GenericTypographic);
                graphics.DrawString(glyph, font, brush, cx - glyphSize.Width / 2f, cy - glyphSize.Height / 2f, StringFormat.GenericTypographic);
                return;
            }
        }

        switch (item.Id)
        {
            case ProviderId.Codex:
                DrawCodexBlossom(graphics, palette.Primary, cx, cy, scale);
                break;
            case ProviderId.Claude:
                DrawClaudeStarburst(graphics, palette.Primary, cx, cy, scale);
                break;
            case ProviderId.OpenCode:
                DrawOpenCodeMark(graphics, palette.Primary, cx, cy, scale);
                break;
            default:
                var stacked = item.Stacked is { Count: > 0 };
                DrawFourPointStar(graphics, palette.Primary, cx, cy, (stacked ? 8.6f : 7.4f) * scale, (stacked ? 2.05f : 1.75f) * scale);
                break;
        }
    }

    /// <summary>macOS StatusBarRenderer.drawCodexBlossom 과 같은 6장 꽃잎 모양.</summary>
    private static void DrawCodexBlossom(Graphics graphics, Color color, float cx, float cy, float scale)
    {
        var radius = 2.85f * scale;
        var sqrt3 = (float)Math.Sqrt(3);
        var apothem = 0.5f * radius;
        var hexHalfSide = apothem / sqrt3;
        var petalCenterX = sqrt3 / 2f * radius;
        var petalCenterY = 1.5f * radius;

        using var pen = new Pen(color, 1.35f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        for (var index = 0; index < 6; index++)
        {
            using var path = new GraphicsPath();
            // 수학 좌표(y 위쪽)에서의 모양을 화면 좌표(y 아래쪽)로 옮겨 그립니다.
            path.AddLine(-hexHalfSide, -apothem, petalCenterX, -apothem);
            path.AddArc(petalCenterX - radius, -petalCenterY - radius, radius * 2, radius * 2, 90, -240);
            using var matrix = new Matrix();
            matrix.Translate(cx, cy);
            matrix.Rotate(index * 60f);
            path.Transform(matrix);
            graphics.DrawPath(pen, path);
        }
    }

    /// <summary>macOS StatusBarRenderer.drawClaudeStarburst 와 같은 12갈래 빛살.</summary>
    private static void DrawClaudeStarburst(Graphics graphics, Color color, float cx, float cy, float scale)
    {
        const int rayCount = 12;
        var angleOffset = Math.PI / 24;
        for (var index = 0; index < rayCount; index++)
        {
            var angle = angleOffset + index * (2 * Math.PI / rayCount);
            var length = (index % 2 == 0 ? 7.3f : 5.9f) * scale;
            using var pen = new Pen(color, (index % 2 == 0 ? 1.55f : 1.35f) * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            graphics.DrawLine(pen, cx, cy, cx + (float)Math.Cos(angle) * length, cy - (float)Math.Sin(angle) * length);
        }
        var core = 2.35f * scale;
        using var brush = new SolidBrush(color);
        graphics.FillEllipse(brush, cx - core, cy - core, core * 2, core * 2);
    }

    /// <summary>macOS StatusBarRenderer.drawOpenCodeMark 와 같은 중첩 사각형 마크.</summary>
    private static void DrawOpenCodeMark(Graphics graphics, Color color, float cx, float cy, float scale)
    {
        var outerSize = 12f * scale;
        var outerRect = new RectangleF(cx - outerSize / 2f, cy - outerSize / 2f, outerSize, outerSize);
        using (var outer = RoundedRectangle(outerRect, 2f * scale))
        using (var pen = new Pen(color, 1.4f * scale) { LineJoin = LineJoin.Round })
        {
            graphics.DrawPath(pen, outer);
        }

        var innerSize = 5.5f * scale;
        var innerRect = new RectangleF(cx - innerSize / 2f, cy - innerSize / 2f, innerSize, innerSize);
        using var inner = RoundedRectangle(innerRect, 0.6f * scale);
        using var brush = new SolidBrush(color);
        graphics.FillPath(brush, inner);
    }

    /// <summary>macOS StatusBarRenderer.drawGeminiStar 와 같은 네 갈래 별(Agy).</summary>
    private static void DrawFourPointStar(Graphics graphics, Color color, float cx, float cy, float outer, float inner)
    {
        using var path = new GraphicsPath();
        var top = new PointF(cx, cy - outer);
        var right = new PointF(cx + outer, cy);
        var bottom = new PointF(cx, cy + outer);
        var left = new PointF(cx - outer, cy);
        path.AddBezier(top, new PointF(cx + inner * 0.4f, cy - inner * 1.4f), new PointF(cx + inner * 1.4f, cy - inner * 0.4f), right);
        path.AddBezier(right, new PointF(cx + inner * 1.4f, cy + inner * 0.4f), new PointF(cx + inner * 0.4f, cy + inner * 1.4f), bottom);
        path.AddBezier(bottom, new PointF(cx - inner * 0.4f, cy + inner * 1.4f), new PointF(cx - inner * 1.4f, cy + inner * 0.4f), left);
        path.AddBezier(left, new PointF(cx - inner * 1.4f, cy - inner * 0.4f), new PointF(cx - inner * 0.4f, cy - inner * 1.4f), top);
        path.CloseFigure();
        using var brush = new SolidBrush(color);
        graphics.FillPath(brush, path);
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

    private sealed class BandFonts : IDisposable
    {
        public BandFonts(float scale)
        {
            Single = CreateFont(["Segoe UI Semibold", "Segoe UI"], SingleLineFontSize * scale);
            StackedLabel = CreateFont(["Segoe UI Semibold", "Segoe UI"], StackedFontSize * scale);
            StackedValue = CreateFont(["Segoe UI", "Segoe UI Semibold"], StackedFontSize * scale, FontStyle.Bold);
        }

        public Font Single { get; }

        public Font StackedLabel { get; }

        public Font StackedValue { get; }

        public void Dispose()
        {
            Single.Dispose();
            StackedLabel.Dispose();
            StackedValue.Dispose();
        }

        private static Font CreateFont(string[] families, float pixels, FontStyle style = FontStyle.Regular)
        {
            foreach (var family in families)
            {
                try
                {
                    var font = new Font(family, pixels, style, GraphicsUnit.Pixel);
                    if (string.Equals(font.Name, family, StringComparison.OrdinalIgnoreCase))
                    {
                        return font;
                    }
                    font.Dispose();
                }
                catch (ArgumentException)
                {
                }
            }
            return new Font(FontFamily.GenericSansSerif, pixels, style, GraphicsUnit.Pixel);
        }
    }

    private readonly struct BandPalette(bool light)
    {
        public Color Primary => light ? Color.FromArgb(0x1A, 0x1A, 0x1A) : Color.FromArgb(0xFF, 0xFF, 0xFF);

        public Color Secondary => light ? Color.FromArgb(0x4A, 0x4A, 0x4A) : Color.FromArgb(0xD0, 0xD0, 0xD0);

        public Color Divider => light ? Color.FromArgb(0x40, 0x1A, 0x1A, 0x1A) : Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF);

        public Color Hover => light ? Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF);

        public Color Pressed => light ? Color.FromArgb(0x45, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF);

        public Color ValueColor(BandStatus status) => status switch
        {
            BandStatus.Warning => light ? Color.FromArgb(0xB3, 0x55, 0x00) : Color.FromArgb(0xFF, 0xB4, 0x54),
            BandStatus.Critical or BandStatus.Error => light ? Color.FromArgb(0xC4, 0x2B, 0x1C) : Color.FromArgb(0xFF, 0x7A, 0x6B),
            _ => Primary,
        };
    }
}
