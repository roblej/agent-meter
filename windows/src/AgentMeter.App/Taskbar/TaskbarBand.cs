using System.Windows.Threading;
using AgentMeter.App.Infrastructure;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace AgentMeter.App.Taskbar;

/// <summary>
/// 작업 표시줄(Shell_TrayWnd) 안, 알림 영역(TrayNotifyWnd) 바로 왼쪽 빈칸에 붙는 투명한 표시줄입니다.
/// macOS 통합 앱의 상단바 위젯에 해당하며, 누르면 통합 팝업이 열립니다.
///
/// 작업 표시줄의 자식 창이므로 작업 표시줄 자동 숨기기·전체 화면 앱에서 함께 숨고,
/// 탐색기가 다시 시작되면 1초 주기 점검에서 다시 붙습니다.
/// 아이콘이 많아 자리가 없거나 세로 작업 표시줄이면 붙지 않고(IsShowing=false) 트레이 아이콘이 대신 쓰입니다.
/// </summary>
internal sealed class TaskbarBand : Forms.NativeWindow, IDisposable
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private IReadOnlyList<BandItem> _items = [];
    private IntPtr _taskbar;
    private Drawing.Rectangle _bounds;
    private uint _dpi;
    private bool _light;
    private bool _hover;
    private bool _pressed;
    private bool _trackingMouse;
    private bool _enabled;
    private bool _showing;
    private bool _disposed;

    public TaskbarBand()
    {
        _timer.Tick += (_, _) => Refresh(force: false);
    }

    /// <summary>왼쪽 클릭했을 때. 값은 표시의 화면 사각형(물리 픽셀)입니다.</summary>
    public event Action<Drawing.Rectangle>? Clicked;

    /// <summary>오른쪽 클릭했을 때. 값은 커서의 화면 위치입니다.</summary>
    public event Action<Drawing.Point>? MenuRequested;

    /// <summary>작업 표시줄에 실제로 보이는지가 바뀌었을 때.</summary>
    public event EventHandler? ShowingChanged;

    public bool IsShowing => _showing;

    public void Enable()
    {
        if (_disposed)
        {
            return;
        }
        _enabled = true;
        _timer.Start();
        Refresh(force: true);
    }

    public void Disable()
    {
        _enabled = false;
        _timer.Stop();
        DestroyBand();
        SetShowing(false);
    }

    public void SetItems(IReadOnlyList<BandItem> items)
    {
        _items = items;
        Refresh(force: true);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _timer.Stop();
        DestroyBand();
    }

    protected override void WndProc(ref Forms.Message m)
    {
        switch (m.Msg)
        {
            case TaskbarInterop.WmMouseActivate:
                // 눌러도 작업 표시줄이 활성화되지 않게 합니다(열려 있는 팝업이 그대로 유지됨).
                m.Result = new IntPtr(TaskbarInterop.MaNoActivate);
                return;
            case TaskbarInterop.WmSetCursor:
                TaskbarInterop.SetArrowCursor();
                m.Result = new IntPtr(1);
                return;
            case TaskbarInterop.WmMouseMove:
                if (!_trackingMouse)
                {
                    TaskbarInterop.TrackMouseLeave(Handle);
                    _trackingMouse = true;
                }
                SetHover(hover: true, _pressed);
                break;
            case TaskbarInterop.WmMouseLeave:
                _trackingMouse = false;
                SetHover(hover: false, pressed: false);
                break;
            case TaskbarInterop.WmLButtonDown:
                SetHover(hover: true, pressed: true);
                break;
            case TaskbarInterop.WmLButtonUp:
            {
                SetHover(hover: true, pressed: false);
                var rect = ScreenRectangle();
                // 창 프로시저 밖에서 처리해 팝업 활성화가 안정적으로 되게 합니다.
                Dispatcher.CurrentDispatcher.BeginInvoke(() => Clicked?.Invoke(rect));
                break;
            }
            case TaskbarInterop.WmRButtonUp:
            {
                var point = Forms.Cursor.Position;
                Dispatcher.CurrentDispatcher.BeginInvoke(() => MenuRequested?.Invoke(point));
                break;
            }
        }
        base.WndProc(ref m);
    }

    protected override void OnHandleChange()
    {
        base.OnHandleChange();
        if (Handle == IntPtr.Zero)
        {
            // 탐색기가 종료되며 창이 함께 사라진 경우 등
            _taskbar = IntPtr.Zero;
            _bounds = Drawing.Rectangle.Empty;
            _trackingMouse = false;
            _hover = false;
        }
    }

    private void Refresh(bool force)
    {
        if (!_enabled || _disposed)
        {
            return;
        }

        try
        {
            var taskbar = TaskbarInterop.FindWindow("Shell_TrayWnd", null);
            if (taskbar == IntPtr.Zero)
            {
                DestroyBand();
                SetShowing(false);
                return;
            }

            if (taskbar != _taskbar || Handle == IntPtr.Zero || !TaskbarInterop.IsWindow(Handle))
            {
                DestroyBand();
                CreateBand(taskbar);
                force = true;
            }

            SetShowing(Layout(force));
        }
        catch (Exception exception)
        {
            Log.Error("작업 표시줄 표시 갱신 실패", exception);
            DestroyBand();
            SetShowing(false);
        }
    }

    private void CreateBand(IntPtr taskbar)
    {
        _taskbar = taskbar;
        var parameters = new Forms.CreateParams
        {
            Caption = "Agent Meter",
            Parent = taskbar,
            Style = TaskbarInterop.WsChild | TaskbarInterop.WsClipSiblings,
            ExStyle = TaskbarInterop.WsExLayered | TaskbarInterop.WsExToolWindow | TaskbarInterop.WsExNoActivate,
            X = 0,
            Y = 0,
            Width = 1,
            Height = 1,
        };
        CreateHandle(parameters);
    }

    private void DestroyBand()
    {
        if (Handle != IntPtr.Zero)
        {
            DestroyHandle();
        }
        _taskbar = IntPtr.Zero;
        _bounds = Drawing.Rectangle.Empty;
    }

    /// <returns>작업 표시줄에 보이게 배치했으면 true.</returns>
    private bool Layout(bool force)
    {
        if (Handle == IntPtr.Zero || _items.Count == 0 || !TaskbarInterop.GetWindowRect(_taskbar, out var taskbarRect))
        {
            Hide();
            return false;
        }

        // 세로 작업 표시줄(Windows 10)은 지원하지 않습니다.
        if (taskbarRect.Height <= 0 || taskbarRect.Height > taskbarRect.Width)
        {
            Hide();
            return false;
        }

        var dpi = TaskbarInterop.GetDpiForWindow(_taskbar);
        if (dpi == 0)
        {
            dpi = 96;
        }
        var scale = dpi / 96f;
        var light = TaskbarInterop.IsTaskbarLight();
        var margin = (int)Math.Round(4 * scale);

        // 오른쪽 끝: 알림 영역 왼쪽. 왼쪽 한계: 작업 표시줄 앱 아이콘 영역의 오른쪽(있을 때).
        var notify = TaskbarInterop.FindWindowEx(_taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
        var right = notify != IntPtr.Zero && TaskbarInterop.GetWindowRect(notify, out var notifyRect) && notifyRect.Width > 0
            ? notifyRect.Left - margin
            : taskbarRect.Right - margin;
        var minimumLeft = TaskListRight(taskbarRect) + margin;

        var height = taskbarRect.Height;
        var size = TaskbarBandRenderer.Measure(_items, scale, height);
        if (right - size.Width < minimumLeft)
        {
            // 작업 표시줄 앱 아이콘과 겹칠 만큼 자리가 없으면 트레이 아이콘으로 대신합니다.
            Hide();
            return false;
        }

        var screenBounds = new Drawing.Rectangle(right - size.Width, taskbarRect.Top, size.Width, height);
        var clientOrigin = TaskbarInterop.ScreenToClient(_taskbar, screenBounds.Location);
        var clientBounds = new Drawing.Rectangle(clientOrigin, screenBounds.Size);

        var changed = force || clientBounds != _bounds || dpi != _dpi || light != _light || !_showing;
        if (changed)
        {
            _bounds = clientBounds;
            _dpi = dpi;
            _light = light;
            TaskbarInterop.SetWindowPos(Handle, TaskbarInterop.HwndTop, clientBounds.X, clientBounds.Y, clientBounds.Width, clientBounds.Height,
                TaskbarInterop.SwpNoActivate | TaskbarInterop.SwpShowWindow);
            Render();
        }
        else
        {
            // 작업 표시줄의 XAML 영역이 위로 올라와 가리지 않도록 z-순서를 다시 맞춥니다.
            TaskbarInterop.SetWindowPos(Handle, TaskbarInterop.HwndTop, 0, 0, 0, 0,
                TaskbarInterop.SwpNoMove | TaskbarInterop.SwpNoSize | TaskbarInterop.SwpNoActivate);
        }
        return true;
    }

    /// <summary>
    /// 작업 표시줄 앱 버튼 영역의 오른쪽 끝(화면 좌표). Windows 10 처럼 영역이 작업 표시줄 대부분을 차지하면
    /// 그 오른쪽 끝을 한계로 삼아 겹치지 않게 합니다. 알 수 없으면 작업 표시줄 가운데를 씁니다.
    /// </summary>
    private int TaskListRight(TaskbarInterop.Rect taskbarRect)
    {
        var rebar = TaskbarInterop.FindWindowEx(_taskbar, IntPtr.Zero, "ReBarWindow32", null);
        if (rebar != IntPtr.Zero && TaskbarInterop.GetWindowRect(rebar, out var rebarRect) && rebarRect.Width > 0 && rebarRect.Right <= taskbarRect.Right)
        {
            return rebarRect.Right;
        }
        return taskbarRect.Left + taskbarRect.Width / 2;
    }

    private void Hide()
    {
        if (Handle != IntPtr.Zero && _showing)
        {
            TaskbarInterop.SetWindowPos(Handle, TaskbarInterop.HwndTop, 0, 0, 0, 0,
                TaskbarInterop.SwpNoMove | TaskbarInterop.SwpNoSize | TaskbarInterop.SwpNoActivate | TaskbarInterop.SwpHideWindow);
        }
    }

    private void Render()
    {
        if (Handle == IntPtr.Zero || _bounds.IsEmpty)
        {
            return;
        }
        var result = TaskbarBandRenderer.Render(_items, _dpi / 96f, _bounds.Height, _light, _hover, _pressed);
        using (result.Bitmap)
        {
            if (!TaskbarInterop.UpdateLayered(Handle, result.Bitmap))
            {
                Log.Info("작업 표시줄 표시를 그리지 못했습니다(UpdateLayeredWindow 실패).");
            }
        }
    }

    private void SetHover(bool hover, bool pressed)
    {
        if (hover == _hover && pressed == _pressed)
        {
            return;
        }
        _hover = hover;
        _pressed = pressed;
        Render();
    }

    private Drawing.Rectangle ScreenRectangle()
    {
        if (TaskbarInterop.GetWindowRect(Handle, out var window))
        {
            return window.ToRectangle();
        }
        var cursor = Forms.Cursor.Position;
        return new Drawing.Rectangle(cursor.X, cursor.Y, 1, 1);
    }

    private void SetShowing(bool showing)
    {
        if (_showing == showing)
        {
            return;
        }
        _showing = showing;
        Log.Info(showing ? "작업 표시줄 표시를 붙였습니다." : "작업 표시줄 표시를 숨겼습니다(트레이 아이콘 사용).");
        ShowingChanged?.Invoke(this, EventArgs.Empty);
    }
}
