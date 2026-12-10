using System.Windows;
using System.Windows.Threading;
using AgentMeter.App.Infrastructure;
using AgentMeter.App.Taskbar;
using AgentMeter.App.Tray;
using AgentMeter.App.ViewModels;
using AgentMeter.App.Windows;
using AgentMeter.Core;
using AgentMeter.Core.Display;
using Microsoft.Win32;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace AgentMeter.App;

/// <summary>에이전트 하나의 조회 상태와 팝업 구역 화면을 묶습니다.</summary>
internal sealed class ProviderSlot
{
    public ProviderSlot(IUsageProvider provider)
    {
        Provider = provider;
        Store = new UsageStore(provider);
        ViewModel = new ProviderViewModel(Store, ProviderVisuals.For(provider.Id));
    }

    public IUsageProvider Provider { get; }

    public ProviderId Id => Provider.Id;

    public UsageStore Store { get; }

    public ProviderViewModel ViewModel { get; }

    /// <summary>작업 표시줄과 팝업에 보이는지(설치되어 있고 숨기지 않음).</summary>
    public bool IsVisible { get; set; }

    /// <summary>한도 알림 판단에 마지막으로 넘긴 조회 결과의 시각(같은 결과를 두 번 넘기지 않도록).</summary>
    public DateTimeOffset? LastObserved { get; set; }
}

/// <summary>
/// 앱 전체를 조율합니다(macOS 통합 앱의 AppDelegate + AgentMeterStore 역할).
/// 표시할 에이전트 결정, 5분마다 표시 중인 에이전트만 자동 조회, 작업 표시줄 표시(또는 트레이 아이콘)와
/// 통합 팝업 갱신, 한도가 다시 찼을 때의 알림, 설정 저장을 맡습니다.
/// </summary>
internal sealed class AppController : IPopupHost, IDisposable
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(5);

    /// <summary>한도가 초기화되고 서버에 반영될 때까지 기다렸다가 다시 조회하는 시간.</summary>
    private static readonly TimeSpan ResetRefreshDelay = TimeSpan.FromSeconds(30);

    private readonly RefillDetector _refills = new();
    private readonly AppSettings _settings;
    private readonly List<ProviderSlot> _slots;
    private readonly PopupViewModel _popupViewModel = new();
    private readonly TaskbarBand _band = new();
    private readonly TrayIconController _tray;
    private readonly Forms.ContextMenuStrip _menu;
    private readonly MenuHostWindow _menuHost = new();
    private readonly DispatcherTimer _refreshTimer;
    private readonly DispatcherTimer _clockTimer;
    private readonly DispatcherTimer _resetTimer;
    private PopupWindow? _popup;
    private bool _disposed;

    public AppController(AppSettings settings, IEnumerable<IUsageProvider> providers)
    {
        _settings = settings;
        _slots = providers.OrderBy(provider => provider.Id).Select(provider => new ProviderSlot(provider)).ToList();
        foreach (var slot in _slots)
        {
            slot.Store.Changed += (_, _) => OnStoreChanged(slot);
        }

        _menu = BuildMenu();
        _tray = new TrayIconController(ProviderVisuals.AppAccent, "Agent Meter") { ContextMenu = _menu };
        _tray.Clicked += (_, _) => TogglePopupFromTray();

        _band.Clicked += TogglePopup;
        _band.MenuRequested += ShowMenu;
        _band.ShowingChanged += (_, _) => UpdateTrayVisibility();

        _refreshTimer = new DispatcherTimer { Interval = RefreshInterval };
        _refreshTimer.Tick += (_, _) =>
        {
            UpdateVisibility();
            RefreshVisible();
        };

        // 열린 팝업의 "초기화까지 남은 시간" 글자를 갱신합니다.
        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _clockTimer.Tick += (_, _) =>
        {
            if (_popup?.IsVisible == true)
            {
                foreach (var slot in _slots.Where(slot => slot.IsVisible))
                {
                    slot.ViewModel.Rebuild();
                }
            }
        };

        // 알릴 만큼 쓴 한도가 초기화되는 때에 맞춰 다시 조회합니다(정기 조회만 기다리면 알림이 최대 5분 늦음).
        _resetTimer = new DispatcherTimer();
        _resetTimer.Tick += (_, _) => RefreshAfterReset();
    }

    public void Start(bool showPopup)
    {
        ThemeManager.ThemeChanged += OnThemeChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        if (_settings.RefillNotificationsEnabled)
        {
            ToastNotifier.Prepare();
        }

        UpdateVisibility();
        if (_settings.TaskbarDisplayEnabled)
        {
            _band.Enable();
        }
        UpdateTrayVisibility();
        RefreshVisible();
        _refreshTimer.Start();
        _clockTimer.Start();

        // 트레이 아이콘으로 표시할 때만, 첫 실행에 아이콘 위치를 안내합니다.
        if (!_settings.TrayHintShown && !_band.IsShowing)
        {
            _tray.ShowBalloon(
                "Agent Meter 실행 중",
                "작업 표시줄 오른쪽 알림 영역에서 사용량을 보여 줍니다. 아이콘이 안 보이면 ^ 를 눌러 확인하고, "
                + "설정 > 개인 설정 > 작업 표시줄 > 기타 시스템 트레이 아이콘에서 켜 두세요.");
            _settings.TrayHintShown = true;
            _settings.Save();
        }

        if (showPopup)
        {
            ShowPopupAtDefaultPosition();
        }
    }

    /// <summary>두 번째 실행 시도나 --show-popup 으로 통합 팝업을 엽니다.</summary>
    public void ShowPopupAtDefaultPosition()
    {
        var work = Forms.Screen.PrimaryScreen?.WorkingArea ?? new Drawing.Rectangle(0, 0, 1280, 720);
        ShowPopup(new Drawing.Rectangle(work.Right - 60, work.Bottom - 2, 1, 1));
    }

    // ---- IPopupHost ----

    public void Refresh(ProviderId id)
    {
        if (_slots.FirstOrDefault(slot => slot.Id == id) is { } slot)
        {
            _ = slot.Store.RefreshAsync();
        }
    }

    public void RefreshVisible()
    {
        foreach (var slot in _slots.Where(slot => slot.IsVisible))
        {
            _ = slot.Store.RefreshAsync();
        }
    }

    public bool IsStartupEnabled => StartupRegistration.IsEnabled();

    public void SetStartupEnabled(bool enabled)
    {
        if (StartupRegistration.SetEnabled(enabled) is { } error)
        {
            Log.Info(error);
            _tray.ShowBalloon("Agent Meter", error);
        }
    }

    public bool IsTaskbarDisplayEnabled => _settings.TaskbarDisplayEnabled;

    public void SetTaskbarDisplayEnabled(bool enabled)
    {
        _settings.TaskbarDisplayEnabled = enabled;
        _settings.Save();
        if (enabled)
        {
            _band.Enable();
        }
        else
        {
            _band.Disable();
        }
        UpdateTrayVisibility();
    }

    public bool IsRefillNotificationEnabled => _settings.RefillNotificationsEnabled;

    public void SetRefillNotificationEnabled(bool enabled)
    {
        _settings.RefillNotificationsEnabled = enabled;
        _settings.Save();
        ScheduleResetRefresh();
        if (enabled)
        {
            // 켤 때 한 번 보여 줘서, Windows 설정에서 알림이 막혀 있지 않은지 바로 확인할 수 있게 합니다.
            ToastNotifier.Prepare();
            ShowNotification("한도 알림을 켰습니다", "절반 넘게 쓴 한도가 초기화되어 다시 차면 이렇게 알려 드립니다.");
        }
    }

    public IReadOnlyList<ProviderToggle> ProviderToggles
    {
        get
        {
            var available = _slots.ToDictionary(slot => slot.Id, IsAvailable);
            var shownCount = _slots.Count(slot => _settings.IsProviderEnabled(slot.Id) && available[slot.Id]);
            return _slots
                .Select(slot =>
                {
                    var enabled = _settings.IsProviderEnabled(slot.Id);
                    // 설치된 에이전트 중 마지막으로 표시 중인 것은 숨길 수 없습니다(macOS: 최소 1개 표시).
                    var canToggle = !enabled || !available[slot.Id] || shownCount > 1;
                    return new ProviderToggle(slot.Id, slot.Provider.Name, enabled, canToggle, available[slot.Id]);
                })
                .ToList();
        }
    }

    public void SetProviderEnabled(ProviderId id, bool enabled)
    {
        if (!enabled && ProviderToggles.FirstOrDefault(toggle => toggle.Id == id) is { CanToggle: false })
        {
            return;
        }
        _settings.SetProviderEnabled(id, enabled);
        _settings.Save();
        UpdateVisibility();
    }

    public string SetupMenuText(ProviderId id)
    {
        var slot = _slots.First(candidate => candidate.Id == id);
        var connected = slot.IsVisible && slot.Store.Snapshot is not null && slot.Store.ErrorMessage is null;
        return SetupActions.MenuText(slot.Provider, connected);
    }

    public void RunSetup(ProviderId id)
    {
        if (_slots.FirstOrDefault(slot => slot.Id == id) is not { } slot)
        {
            return;
        }
        _popup?.HidePopup();
        try
        {
            var launch = SetupActions.Run(slot.Provider);
            if (launch.Process is not { } process)
            {
                return;
            }
            // 사용자가 로그인을 마치고 터미널 창을 닫으면 바로 다시 조회합니다.
            process.EnableRaisingEvents = true;
            process.Exited += (_, _) => Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                process.Dispose();
                if (_disposed)
                {
                    return;
                }
                UpdateVisibility();
                // winget 으로 설치만 했으면, 설치된 CLI 로 로그인 창을 이어서 엽니다.
                if (launch.Kind == SetupKind.WingetInstall && slot.Provider.IsCliInstalled())
                {
                    RunSetup(slot.Id);
                    return;
                }
                if (slot.IsVisible)
                {
                    _ = slot.Store.RefreshAsync();
                }
            });
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Error($"{slot.Provider.Name} 연결 터미널을 열지 못했습니다", exception);
        }
    }

    public void Exit() => Application.Current.Shutdown();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _refreshTimer.Stop();
        _clockTimer.Stop();
        _resetTimer.Stop();
        ThemeManager.ThemeChanged -= OnThemeChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _band.Dispose();
        _tray.Dispose();
        _menu.Dispose();
        _menuHost.DestroyHandle();
        _popup?.ForceClose();
    }

    // ---- 내부 동작 ----

    /// <summary>
    /// 설치되어 있고 숨기지 않은 에이전트만 보입니다.
    /// 설치된 것을 모두 숨겼으면 설치된 것을 보여 주고, 이 PC 에 아무것도 설치되어 있지 않을 때만
    /// 켜 둔 에이전트를 안내용으로 모두 보여 줍니다(로그인 버튼 포함).
    /// </summary>
    private void UpdateVisibility()
    {
        var available = _slots.Where(IsAvailable).ToList();
        var visible = available.Where(slot => _settings.IsProviderEnabled(slot.Id)).ToList();
        if (visible.Count == 0)
        {
            var enabled = _slots.Where(slot => _settings.IsProviderEnabled(slot.Id)).ToList();
            visible = available.Count > 0 ? available : enabled.Count > 0 ? enabled : [.. _slots];
        }

        foreach (var slot in _slots)
        {
            var show = visible.Contains(slot);
            if (slot.IsVisible == show)
            {
                continue;
            }
            slot.IsVisible = show;
            if (!show)
            {
                // 숨긴 동안은 조회하지 않으므로, 다시 보일 때 오래된 값과 비교해 알림이 가지 않게 합니다.
                _refills.Forget(slot.Id.ToString());
            }
            if (show && slot.Store.Snapshot is null && !slot.Store.IsLoading)
            {
                _ = slot.Store.RefreshAsync();
            }
        }

        _popupViewModel.SetProviders(
            _slots.Where(slot => slot.IsVisible).Select(slot => slot.ViewModel).ToList(),
            _slots.Count(slot => !_settings.IsProviderEnabled(slot.Id)));
        UpdateTray();
        UpdateBand();
        UpdateTrayVisibility();
    }

    /// <summary>작업 표시줄 표시가 보이는 동안에는 트레이 아이콘을 숨깁니다.</summary>
    private void UpdateTrayVisibility() => _tray.Visible = !_band.IsShowing;

    private static bool IsAvailable(ProviderSlot slot)
    {
        try
        {
            return slot.Provider.IsAvailable();
        }
        catch (Exception exception)
        {
            Log.Error($"{slot.Provider.Name} 설치 여부 확인 실패", exception);
            return false;
        }
    }

    private void OnStoreChanged(ProviderSlot slot)
    {
        slot.ViewModel.Rebuild();
        _popupViewModel.Refresh();
        UpdateTray();
        UpdateBand();

        var store = slot.Store;
        if (!store.IsLoading && store.Snapshot is { } snapshot && store.LastUpdated != slot.LastObserved)
        {
            slot.LastObserved = store.LastUpdated;
            NotifyRefills(slot, snapshot);
            ScheduleResetRefresh();
        }
    }

    /// <summary>새 조회 결과에서 초기화되어 다시 찬 한도가 있으면 Windows 알림을 보냅니다.</summary>
    private void NotifyRefills(ProviderSlot slot, MeterView snapshot)
    {
        var refilled = _refills.Observe(slot.Id.ToString(), snapshot, DateTimeOffset.Now);
        if (refilled.Count == 0)
        {
            return;
        }
        var (title, body) = RefillDetector.Describe(slot.Provider.Name, refilled);
        Log.Info($"{title}: {body}");
        if (_settings.RefillNotificationsEnabled)
        {
            ShowNotification(title, body);
        }
    }

    /// <summary>Windows 알림을 보내고, 안 되면(트레이 아이콘으로 표시 중일 때) 풍선 도움말로 대신합니다.</summary>
    private void ShowNotification(string title, string body)
    {
        if (!ToastNotifier.TryShow(title, body) && _tray.Visible)
        {
            _tray.ShowBalloon(title, body);
        }
    }

    /// <summary>알릴 만큼 쓴 한도 중 가장 먼저 초기화되는 시각 조금 뒤에 다시 조회하도록 예약합니다.</summary>
    private void ScheduleResetRefresh()
    {
        _resetTimer.Stop();
        if (_disposed || !_settings.RefillNotificationsEnabled)
        {
            return;
        }
        var now = DateTimeOffset.Now;
        var next = _slots
            .Where(slot => slot.IsVisible && slot.Store.Snapshot is not null)
            .Select(slot => RefillDetector.NextWatchedReset(slot.Store.Snapshot!, now - ResetRefreshDelay))
            .Min();
        if (next is not { } resetsAt)
        {
            return;
        }
        var due = resetsAt + ResetRefreshDelay - now;
        if (due > RefreshInterval)
        {
            // 그 전에 정기 조회가 있고, 그 결과로 다시 예약합니다.
            return;
        }
        _resetTimer.Interval = due > TimeSpan.FromSeconds(1) ? due : TimeSpan.FromSeconds(1);
        _resetTimer.Start();
    }

    /// <summary>알릴 만큼 쓴 한도의 초기화 시각이 지난 에이전트만 다시 조회합니다.</summary>
    private void RefreshAfterReset()
    {
        _resetTimer.Stop();
        var now = DateTimeOffset.Now;
        foreach (var slot in _slots.Where(slot => slot.IsVisible
            && slot.Store.Snapshot is { } snapshot
            && RefillDetector.NextWatchedReset(snapshot, DateTimeOffset.MinValue) <= now))
        {
            _ = slot.Store.RefreshAsync();
        }
    }

    /// <summary>macOS 상단바처럼 칸마다 [로고 + 남은 %] 를 보여 줍니다(Agy 는 5h/7d 두 줄).</summary>
    private void UpdateBand()
    {
        var items = _slots
            .Where(slot => slot.IsVisible)
            .Select(slot =>
            {
                var store = slot.Store;
                if (store.Snapshot is not { } snapshot)
                {
                    return new BandItem(slot.Id, store.ErrorMessage is not null && !store.IsLoading ? BandStatus.Error : BandStatus.Loading, null);
                }
                var remaining = snapshot.HeadlineRemainingPercent;
                var status = remaining <= TrayIconRenderer.CriticalPercent ? BandStatus.Critical
                    : remaining <= 40 ? BandStatus.Warning
                    : BandStatus.Normal;
                var stacked = snapshot.StackedReadout?.Select(line => (line.Label, $"{line.Percent}%")).ToList();
                return new BandItem(slot.Id, status, stacked is null ? snapshot.CompactText ?? $"{remaining}%" : null, stacked);
            })
            .ToList();
        _band.SetItems(items);
    }

    /// <summary>트레이 아이콘(대체 표시)에는 가장 빠듯한 남은 %를 그리고, 툴팁에 에이전트별 값을 씁니다.</summary>
    private void UpdateTray()
    {
        var visible = _slots.Where(slot => slot.IsVisible).ToList();
        var withData = visible.Where(slot => slot.Store.Snapshot is not null).ToList();
        var parts = visible.Select(slot => slot.Store.Snapshot is { } snapshot
            ? $"{slot.Provider.Name} {snapshot.HeadlineRemainingPercent}%"
            : slot.Store.IsLoading ? $"{slot.Provider.Name} …" : $"{slot.Provider.Name} !");
        var text = $"Agent Meter · {string.Join(" · ", parts)}";

        if (withData.Count > 0)
        {
            _tray.Update(TrayVisual.Value(withData.Min(slot => slot.Store.Snapshot!.HeadlineRemainingPercent)), text);
        }
        else if (visible.Any(slot => slot.Store.IsLoading))
        {
            _tray.Update(TrayVisual.Loading, text);
        }
        else
        {
            _tray.Update(visible.Any(slot => slot.Store.ErrorMessage is not null) ? TrayVisual.Error : TrayVisual.Loading, text);
        }
    }

    private void TogglePopup(Drawing.Rectangle anchor)
    {
        if (_popup is { IsVisible: true })
        {
            _popup.HidePopup();
            return;
        }
        ShowPopup(anchor);
    }

    private void TogglePopupFromTray()
    {
        if (_popup is { IsVisible: true })
        {
            _popup.HidePopup();
            return;
        }
        if (_popup is { RecentlyHidden: true })
        {
            return;
        }
        var cursor = Forms.Cursor.Position;
        ShowPopup(new Drawing.Rectangle(cursor.X, cursor.Y, 1, 1));
    }

    private void ShowPopup(Drawing.Rectangle anchor)
    {
        _popup ??= new PopupWindow(_popupViewModel, this);
        foreach (var slot in _slots.Where(slot => slot.IsVisible))
        {
            slot.ViewModel.Rebuild();
            if (slot.Store.Snapshot is null && !slot.Store.IsLoading)
            {
                _ = slot.Store.RefreshAsync();
            }
        }
        _popupViewModel.Refresh();
        _popup.ShowNear(anchor);
    }

    private void ShowMenu(Drawing.Point point)
    {
        _popup?.HidePopup();
        // 메뉴 바깥을 누르면 닫히도록, 먼저 우리 창을 전경으로 만듭니다(트레이 메뉴와 같은 방식).
        TaskbarInterop.SetForegroundWindow(_menuHost.EnsureHandle());
        _menu.Show(point);
    }

    /// <summary>작업 표시줄 표시와 트레이 아이콘의 오른쪽 클릭 메뉴.</summary>
    private Forms.ContextMenuStrip BuildMenu()
    {
        var menu = new Forms.ContextMenuStrip { ShowCheckMargin = true, ShowImageMargin = false };

        var open = new Forms.ToolStripMenuItem("사용량 보기");
        open.Font = new Drawing.Font(open.Font, Drawing.FontStyle.Bold);
        open.Click += (_, _) =>
        {
            var cursor = Forms.Cursor.Position;
            ShowPopup(new Drawing.Rectangle(cursor.X, cursor.Y, 1, 1));
        };

        // 새로 설치·로그인한 CLI 도 바로 나타나도록 설치 여부부터 다시 확인합니다.
        var refresh = new Forms.ToolStripMenuItem("모두 새로고침");
        refresh.Click += (_, _) =>
        {
            UpdateVisibility();
            RefreshVisible();
        };

        var taskbar = new Forms.ToolStripMenuItem("작업 표시줄에 표시");
        taskbar.Click += (_, _) => SetTaskbarDisplayEnabled(!IsTaskbarDisplayEnabled);

        var startup = new Forms.ToolStripMenuItem("Windows 시작 시 실행");
        startup.Click += (_, _) => SetStartupEnabled(!IsStartupEnabled);

        var refillAlert = new Forms.ToolStripMenuItem("한도가 다시 차면 알림");
        refillAlert.Click += (_, _) => SetRefillNotificationEnabled(!IsRefillNotificationEnabled);

        var hide = new Forms.ToolStripMenuItem("에이전트 숨기기");
        foreach (var target in _slots)
        {
            var item = new Forms.ToolStripMenuItem(target.Provider.Name) { Tag = target.Id };
            item.Click += (_, _) => SetProviderEnabled(target.Id, !_settings.IsProviderEnabled(target.Id));
            hide.DropDownItems.Add(item);
        }

        // 각 공식 CLI 의 설치·로그인을 터미널에서 시작합니다(앱이 직접 로그인하지는 않음).
        var connect = new Forms.ToolStripMenuItem("에이전트 연결");
        foreach (var target in _slots)
        {
            var item = new Forms.ToolStripMenuItem(target.Provider.Name) { Tag = target.Id };
            item.Click += (_, _) => RunSetup(target.Id);
            connect.DropDownItems.Add(item);
        }

        var exit = new Forms.ToolStripMenuItem("종료");
        exit.Click += (_, _) => Exit();

        menu.Items.AddRange([open, refresh, new Forms.ToolStripSeparator(), taskbar, startup, refillAlert, hide, connect, new Forms.ToolStripSeparator(), exit]);

        menu.Opening += (_, _) =>
        {
            var renderer = new TrayMenuRenderer(ThemeManager.IsDark);
            menu.Renderer = renderer;
            hide.DropDown.Renderer = renderer;
            connect.DropDown.Renderer = renderer;
            taskbar.Checked = IsTaskbarDisplayEnabled;
            startup.Checked = IsStartupEnabled;
            refillAlert.Checked = IsRefillNotificationEnabled;
            var toggles = ProviderToggles;
            foreach (Forms.ToolStripMenuItem item in hide.DropDownItems)
            {
                if (item.Tag is ProviderId id && toggles.FirstOrDefault(toggle => toggle.Id == id) is { } toggle)
                {
                    // 체크 = 숨김(macOS "에이전트 숨기기 (최소 1개 표시)")
                    item.Text = toggle.Available ? toggle.Name : $"{toggle.Name} (설치 안 됨)";
                    item.Checked = !toggle.Enabled;
                    item.Enabled = toggle.CanToggle;
                }
            }
            foreach (Forms.ToolStripMenuItem item in connect.DropDownItems)
            {
                if (item.Tag is ProviderId id)
                {
                    item.Text = SetupMenuText(id);
                }
            }
        };
        return menu;
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        foreach (var slot in _slots)
        {
            slot.ViewModel.Rebuild();
        }
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume)
        {
            return;
        }
        // 절전에서 깨어난 직후에는 네트워크가 아직 없을 수 있어 잠시 기다렸다가 조회합니다.
        Application.Current?.Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(8));
            if (!_disposed)
            {
                RefreshVisible();
            }
        });
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        Application.Current?.Dispatcher.BeginInvoke(() => _tray.Redraw());
}

/// <summary>
/// 작업 표시줄 표시의 오른쪽 클릭 메뉴를 띄우기 전에 전경으로 만들 숨은 창입니다.
/// (메뉴 바깥을 눌렀을 때 메뉴가 닫히려면 우리 앱이 전경이어야 합니다.)
/// </summary>
internal sealed class MenuHostWindow : Forms.NativeWindow
{
    public IntPtr EnsureHandle()
    {
        if (Handle == IntPtr.Zero)
        {
            CreateHandle(new Forms.CreateParams
            {
                Caption = "Agent Meter Menu Host",
                Style = TaskbarInterop.WsPopup,
                ExStyle = TaskbarInterop.WsExToolWindow,
            });
        }
        return Handle;
    }
}
