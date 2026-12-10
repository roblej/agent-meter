using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace AgentMeter.App.Infrastructure;

/// <summary>
/// Windows "앱 모드"(라이트/다크)를 읽어 Application 리소스의 Brush.* 색을 채우고, 설정이 바뀌면 다시 적용합니다.
/// </summary>
internal static class ThemeManager
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static bool IsDark { get; private set; }

    public static event EventHandler? ThemeChanged;

    public static void Initialize()
    {
        Apply();
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    public static void Shutdown()
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
    }

    public static Brush GaugeBrush(int remainingPercent) => Resource(remainingPercent switch
    {
        <= 15 => "Brush.Gauge.Bad",
        <= 40 => "Brush.Gauge.Warn",
        _ => "Brush.Gauge.Good",
    });

    public static Brush Resource(string key) =>
        Application.Current?.Resources[key] as Brush ?? Brushes.Gray;

    private static void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            var wasDark = IsDark;
            Apply();
            if (wasDark != IsDark)
            {
                ThemeChanged?.Invoke(null, EventArgs.Empty);
            }
        });
    }

    private static void Apply()
    {
        IsDark = ReadAppsUseDarkTheme();
        var resources = Application.Current.Resources;
        var palette = IsDark ? DarkPalette : LightPalette;
        foreach (var (key, color) in palette)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            resources[key] = brush;
        }
    }

    private static bool ReadAppsUseDarkTheme()
    {
        // 개발·스크린샷용: AGENT_METER_THEME=dark|light 로 Windows 설정과 상관없이 테마를 고정합니다.
        switch (Environment.GetEnvironmentVariable("AGENT_METER_THEME")?.Trim().ToLowerInvariant())
        {
            case "dark":
                return true;
            case "light":
                return false;
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
        }
        catch (Exception exception) when (exception is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    private static readonly (string Key, string Color)[] LightPalette =
    [
        ("Brush.Window", "#FFF9F9F9"),
        ("Brush.WindowBorder", "#1F000000"),
        ("Brush.Section", "#0B000000"),
        ("Brush.Card", "#D9FFFFFF"),
        ("Brush.Text", "#FF1B1B1B"),
        ("Brush.TextSecondary", "#FF5F5F5F"),
        ("Brush.Divider", "#17000000"),
        ("Brush.Hover", "#0F000000"),
        ("Brush.Pressed", "#1A000000"),
        ("Brush.Menu", "#FFFBFBFB"),
        ("Brush.MenuBorder", "#24000000"),
        ("Brush.ErrorBackground", "#1FFF9500"),
        ("Brush.ErrorIcon", "#FFE8590C"),
        ("Brush.Gauge.Track", "#1C000000"),
        ("Brush.Gauge.Good", "#FF0A6CFF"),
        ("Brush.Gauge.Warn", "#FFF08C00"),
        ("Brush.Gauge.Bad", "#FFE5322D"),
        ("Brush.Metric.Orange", "#FFF08C00"),
        ("Brush.Metric.Purple", "#FFAF52DE"),
        ("Brush.Metric.Red", "#FFE5322D"),
        ("Brush.ScrollThumb", "#40000000"),
    ];

    private static readonly (string Key, string Color)[] DarkPalette =
    [
        ("Brush.Window", "#FF2B2B2B"),
        ("Brush.WindowBorder", "#33FFFFFF"),
        ("Brush.Section", "#0FFFFFFF"),
        ("Brush.Card", "#12FFFFFF"),
        ("Brush.Text", "#FFFFFFFF"),
        ("Brush.TextSecondary", "#FFA9A9A9"),
        ("Brush.Divider", "#1FFFFFFF"),
        ("Brush.Hover", "#17FFFFFF"),
        ("Brush.Pressed", "#24FFFFFF"),
        ("Brush.Menu", "#FF2F2F2F"),
        ("Brush.MenuBorder", "#3DFFFFFF"),
        ("Brush.ErrorBackground", "#29FF9F0A"),
        ("Brush.ErrorIcon", "#FFFFA526"),
        ("Brush.Gauge.Track", "#2EFFFFFF"),
        ("Brush.Gauge.Good", "#FF3D94FF"),
        ("Brush.Gauge.Warn", "#FFFFA526"),
        ("Brush.Gauge.Bad", "#FFFF5A52"),
        ("Brush.Metric.Orange", "#FFFFA526"),
        ("Brush.Metric.Purple", "#FFC77DFF"),
        ("Brush.Metric.Red", "#FFFF5A52"),
        ("Brush.ScrollThumb", "#55FFFFFF"),
    ];
}
