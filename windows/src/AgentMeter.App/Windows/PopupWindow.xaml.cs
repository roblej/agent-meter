using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using AgentMeter.App.Infrastructure;
using AgentMeter.App.ViewModels;
using AgentMeter.Core;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace AgentMeter.App.Windows;

/// <summary>
/// 작업 표시줄 표시(또는 트레이 아이콘)를 누르면 뜨는 통합 사용량 창입니다(macOS 통합 앱의 팝오버에 해당).
/// 다른 곳을 누르면(창이 비활성화되면) 숨습니다.
/// </summary>
public partial class PopupWindow : Window
{
    private readonly IPopupHost _host;
    private Drawing.Rectangle _anchor;
    private DateTime _hiddenAtUtc = DateTime.MinValue;
    private bool _positioning;
    private bool _allowClose;

    internal PopupWindow(PopupViewModel viewModel, IPopupHost host)
    {
        InitializeComponent();
        _host = host;
        DataContext = viewModel;

        SourceInitialized += (_, _) => NativeMethods.MakeToolWindow(this);
        Deactivated += (_, _) => HidePopup();
        SizeChanged += (_, _) => Reposition();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Reposition));
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                HidePopup();
            }
        };
    }

    /// <summary>
    /// 트레이 아이콘을 눌러 창이 비활성화되며 방금 숨었는지. 이때 같은 클릭으로 다시 열리지 않게 합니다.
    /// </summary>
    internal bool RecentlyHidden => DateTime.UtcNow - _hiddenAtUtc < TimeSpan.FromMilliseconds(350);

    /// <param name="anchor">작업 표시줄 표시나 트레이 아이콘의 화면 사각형(물리 픽셀). 그 위(작업 표시줄 쪽)에 붙여 띄웁니다.</param>
    internal void ShowNear(Drawing.Rectangle anchor)
    {
        _anchor = anchor;
        if (!IsVisible)
        {
            Left = -32000;
            Top = -32000;
            Show();
        }
        UpdateLayout();
        Reposition();
        Activate();
        NativeMethods.SetForegroundWindow(new WindowInteropHelper(this).Handle);
    }

    internal void HidePopup()
    {
        if (!IsVisible)
        {
            return;
        }
        Hide();
        _hiddenAtUtc = DateTime.UtcNow;
    }

    internal void ForceClose()
    {
        _allowClose = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Alt+F4 등으로 닫으려 해도 창을 없애지 않고 숨깁니다.
        if (!_allowClose)
        {
            e.Cancel = true;
            HidePopup();
        }
        base.OnClosing(e);
    }

    private void Reposition()
    {
        if (!IsVisible || _positioning)
        {
            return;
        }

        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        // SizeChanged 시점에는 창 핸들 크기(GetWindowRect)가 아직 이전 값일 수 있으므로
        // WPF 가 계산한 실제 크기에 현재 DPI 배율을 곱해 물리 픽셀 크기를 구합니다.
        var dpi = VisualTreeHelper.GetDpi(this);
        var width = (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX);
        var height = (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY);
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var center = new Drawing.Point(_anchor.Left + _anchor.Width / 2, _anchor.Top + _anchor.Height / 2);
        var screen = Forms.Screen.FromPoint(center);
        var work = screen.WorkingArea;
        var bounds = screen.Bounds;

        int x;
        int y;
        if (work.Bottom < bounds.Bottom)
        {
            // 작업 표시줄이 아래쪽(기본)
            x = center.X - width / 2;
            y = work.Bottom - height;
        }
        else if (work.Top > bounds.Top)
        {
            x = center.X - width / 2;
            y = work.Top;
        }
        else if (work.Left > bounds.Left)
        {
            x = work.Left;
            y = center.Y - height / 2;
        }
        else if (work.Right < bounds.Right)
        {
            x = work.Right - width;
            y = center.Y - height / 2;
        }
        else
        {
            // 작업 표시줄 자동 숨기기: 커서 위쪽에 띄웁니다.
            x = center.X - width / 2;
            y = center.Y - height;
        }

        x = Math.Clamp(x, work.Left, Math.Max(work.Left, work.Right - width));
        y = Math.Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - height));

        _positioning = true;
        try
        {
            NativeMethods.SetWindowPos(handle, NativeMethods.HwndTopmost, x, y, 0, 0, NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate);
        }
        finally
        {
            _positioning = false;
        }
    }

    private void RefreshProvider_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ProviderId id)
        {
            _host.Refresh(id);
        }
    }

    private void RefreshAll_Click(object sender, RoutedEventArgs e) => _host.RefreshVisible();

    private void Setup_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ProviderId id)
        {
            HidePopup();
            _host.RunSetup(id);
        }
    }

    /// <summary>"숨기기" 메뉴: 체크한 에이전트는 작업 표시줄과 팝업에서 빠집니다(최소 1개는 표시).</summary>
    private void Hide_Click(object sender, RoutedEventArgs e)
    {
        var menu = CreateMenu(HideButton);
        menu.Items.Add(new MenuItem { Header = "에이전트 숨기기 (최소 1개 표시)", IsEnabled = false });
        foreach (var toggle in _host.ProviderToggles)
        {
            var id = toggle.Id;
            var hidden = !toggle.Enabled;
            var label = toggle.Available ? toggle.Name : $"{toggle.Name} (설치 안 됨)";
            menu.Items.Add(CheckItem(label, hidden, toggle.CanToggle, () => _host.SetProviderEnabled(id, hidden)));
        }
        menu.IsOpen = true;
    }

    private void More_Click(object sender, RoutedEventArgs e)
    {
        var menu = CreateMenu(MoreButton);
        menu.Items.Add(CheckItem("작업 표시줄에 표시", _host.IsTaskbarDisplayEnabled, true, () => _host.SetTaskbarDisplayEnabled(!_host.IsTaskbarDisplayEnabled)));
        menu.Items.Add(CheckItem("Windows 시작 시 실행", _host.IsStartupEnabled, true, () => _host.SetStartupEnabled(!_host.IsStartupEnabled)));
        menu.Items.Add(CheckItem("한도가 다시 차면 알림", _host.IsRefillNotificationEnabled, true, () => _host.SetRefillNotificationEnabled(!_host.IsRefillNotificationEnabled)));
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = "에이전트 연결", IsEnabled = false });
        foreach (var toggle in _host.ProviderToggles)
        {
            var id = toggle.Id;
            var item = new MenuItem { Header = _host.SetupMenuText(id) };
            item.Click += (_, _) =>
            {
                HidePopup();
                _host.RunSetup(id);
            };
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var exit = new MenuItem { Header = "Agent Meter 종료" };
        exit.Click += (_, _) => _host.Exit();
        menu.Items.Add(exit);
        menu.IsOpen = true;
    }

    /// <summary>버튼 오른쪽 끝에 맞춰 위쪽에 띄우고, 자리가 없으면 아래쪽에 띄우는 메뉴.</summary>
    private static ContextMenu CreateMenu(UIElement target) => new()
    {
        PlacementTarget = target,
        Placement = PlacementMode.Custom,
        CustomPopupPlacementCallback = (popupSize, targetSize, _) =>
        [
            new CustomPopupPlacement(new Point(targetSize.Width - popupSize.Width, -popupSize.Height), PopupPrimaryAxis.Horizontal),
            new CustomPopupPlacement(new Point(targetSize.Width - popupSize.Width, targetSize.Height), PopupPrimaryAxis.Horizontal),
        ],
    };

    private static MenuItem CheckItem(string header, bool isChecked, bool isEnabled, Action onClick)
    {
        var item = new MenuItem { Header = header, IsChecked = isChecked, IsEnabled = isEnabled };
        item.Click += (_, _) => onClick();
        return item;
    }
}
