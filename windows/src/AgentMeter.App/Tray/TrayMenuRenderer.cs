using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AgentMeter.App.Tray;

/// <summary>트레이 우클릭 메뉴(ContextMenuStrip)를 Windows 라이트/다크 모드에 맞춰 그립니다.</summary>
internal sealed class TrayMenuRenderer(bool dark) : ToolStripProfessionalRenderer(new TrayMenuColors(dark))
{
    private Color TextColor => dark ? Color.FromArgb(0xF2, 0xF2, 0xF2) : Color.FromArgb(0x1B, 0x1B, 0x1B);

    private Color DisabledTextColor => dark ? Color.FromArgb(0x80, 0x80, 0x80) : Color.FromArgb(0xA0, 0xA0, 0xA0);

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? TextColor : DisabledTextColor;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = TextColor;
        base.OnRenderArrow(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var rect = e.ImageRectangle;
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(TextColor, Math.Max(1.4f, rect.Height / 9f))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        graphics.DrawLines(pen,
        [
            new PointF(rect.Left + rect.Width * 0.22f, rect.Top + rect.Height * 0.52f),
            new PointF(rect.Left + rect.Width * 0.42f, rect.Top + rect.Height * 0.72f),
            new PointF(rect.Left + rect.Width * 0.80f, rect.Top + rect.Height * 0.30f),
        ]);
    }
}

internal sealed class TrayMenuColors(bool dark) : ProfessionalColorTable
{
    private Color Background => dark ? Color.FromArgb(0x2B, 0x2B, 0x2B) : Color.FromArgb(0xF9, 0xF9, 0xF9);

    private Color Selected => dark ? Color.FromArgb(0x3D, 0x3D, 0x3D) : Color.FromArgb(0xE6, 0xE6, 0xE6);

    private Color Border => dark ? Color.FromArgb(0x4A, 0x4A, 0x4A) : Color.FromArgb(0xD0, 0xD0, 0xD0);

    private Color Separator => dark ? Color.FromArgb(0x45, 0x45, 0x45) : Color.FromArgb(0xDD, 0xDD, 0xDD);

    public override Color ToolStripDropDownBackground => Background;

    public override Color ImageMarginGradientBegin => Background;

    public override Color ImageMarginGradientMiddle => Background;

    public override Color ImageMarginGradientEnd => Background;

    public override Color MenuBorder => Border;

    public override Color MenuItemBorder => Selected;

    public override Color MenuItemSelected => Selected;

    public override Color MenuItemSelectedGradientBegin => Selected;

    public override Color MenuItemSelectedGradientEnd => Selected;

    public override Color MenuItemPressedGradientBegin => Selected;

    public override Color MenuItemPressedGradientMiddle => Selected;

    public override Color MenuItemPressedGradientEnd => Selected;

    public override Color CheckBackground => Background;

    public override Color CheckSelectedBackground => Selected;

    public override Color CheckPressedBackground => Selected;

    public override Color ButtonSelectedBorder => Selected;

    public override Color SeparatorDark => Separator;

    public override Color SeparatorLight => Separator;
}
