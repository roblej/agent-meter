using Microsoft.Win32;

namespace AgentMeter.App.Infrastructure;

/// <summary>
/// HKCU\...\Run 에 등록해 Windows 로그인 시 자동 실행합니다.
/// (작업 관리자 "시작 앱" 탭에도 이 항목으로 나타납니다.)
/// </summary>
internal static class StartupRegistration
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "AgentMeter";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            return key?.GetValue(ValueName) is string value && value.Length > 0;
        }
        catch (Exception exception) when (exception is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <returns>실패하면 사용자에게 보여 줄 오류 메시지, 성공하면 null.</returns>
    public static string? SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (enabled)
            {
                var executable = Environment.ProcessPath ?? throw new InvalidOperationException("실행 파일 경로를 알 수 없습니다.");
                key.SetValue(ValueName, $"\"{executable}\"");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            return null;
        }
        catch (Exception exception) when (exception is System.Security.SecurityException or UnauthorizedAccessException or IOException or InvalidOperationException)
        {
            Log.Error("시작 프로그램 등록 변경 실패", exception);
            return $"시작 프로그램 설정을 바꾸지 못했습니다: {exception.Message}";
        }
    }
}
