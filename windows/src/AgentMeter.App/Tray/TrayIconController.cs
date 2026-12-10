using AgentMeter.App.Infrastructure;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace AgentMeter.App.Tray;

/// <summary>에이전트 하나의 트레이 아이콘(NotifyIcon)을 관리합니다.</summary>
internal sealed class TrayIconController : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Drawing.Color _accent;
    private Drawing.Icon? _icon;
    private IntPtr _iconHandle;
    private TrayVisual _visual = TrayVisual.Loading;
    private int _renderedSize;
    private bool _disposed;

    public TrayIconController(Drawing.Color accent, string initialText)
    {
        _accent = accent;
        _notifyIcon = new Forms.NotifyIcon { Visible = false };
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                Clicked?.Invoke(this, EventArgs.Empty);
            }
        };
        SetIcon(TrayVisual.Loading, force: true);
        SetText(initialText);
    }

    public event EventHandler? Clicked;

    public bool Visible
    {
        get => _notifyIcon.Visible;
        set => _notifyIcon.Visible = value;
    }

    public Forms.ContextMenuStrip? ContextMenu
    {
        get => _notifyIcon.ContextMenuStrip;
        set => _notifyIcon.ContextMenuStrip = value;
    }

    public void Update(TrayVisual visual, string text)
    {
        SetIcon(visual, force: false);
        SetText(text);
    }

    /// <summary>화면 배율이 바뀌었을 때 현재 크기로 다시 그립니다.</summary>
    public void Redraw() => SetIcon(_visual, force: true);

    public void ShowBalloon(string title, string text) =>
        _notifyIcon.ShowBalloonTip(10_000, title, text, Forms.ToolTipIcon.Info);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        ReleaseIcon(_icon, _iconHandle);
        _icon = null;
        _iconHandle = IntPtr.Zero;
    }

    private void SetIcon(TrayVisual visual, bool force)
    {
        var size = NativeMethods.SmallIconSize();
        if (!force && visual == _visual && size == _renderedSize && _icon is not null)
        {
            return;
        }

        using var bitmap = TrayIconRenderer.Render(visual, _accent, size);
        var handle = bitmap.GetHicon();
        var icon = Drawing.Icon.FromHandle(handle);
        var previousIcon = _icon;
        var previousHandle = _iconHandle;

        _notifyIcon.Icon = icon;
        _icon = icon;
        _iconHandle = handle;
        _visual = visual;
        _renderedSize = size;

        // Icon.FromHandle 은 핸들을 소유하지 않으므로 직접 해제해야 GDI 핸들이 새지 않습니다.
        ReleaseIcon(previousIcon, previousHandle);
    }

    private void SetText(string text)
    {
        // NotifyIcon 툴팁은 길이 제한이 있어(127자, 구버전 63자) 넘치면 줄입니다.
        foreach (var limit in new[] { 127, 63 })
        {
            try
            {
                _notifyIcon.Text = text.Length <= limit ? text : text[..(limit - 1)] + "…";
                return;
            }
            catch (ArgumentOutOfRangeException)
            {
            }
        }
    }

    private static void ReleaseIcon(Drawing.Icon? icon, IntPtr handle)
    {
        icon?.Dispose();
        if (handle != IntPtr.Zero)
        {
            NativeMethods.DestroyIcon(handle);
        }
    }
}
