using AgentMeter.Core;

namespace AgentMeter.App.Infrastructure;

/// <summary>
/// 명령줄 옵션.
///   --show-popup[=claude|codex|agy]  시작하자마자 사용량 창을 엽니다.
///   --quit                           실행 중인 Agent Meter 를 정상 종료시킵니다(트레이 아이콘 정리 포함).
///   --demo                           가짜 데이터로 실행합니다(개발·스크린샷용).
///   --export-icons=폴더              트레이 아이콘 PNG 를 저장하고 끝냅니다.
///   --test-notification              한도 알림 예시를 한 번 보내고 끝냅니다(알림이 뜨는지 확인용).
/// </summary>
internal sealed record StartupArguments(bool ShowPopup, ProviderId? PopupProvider, bool Quit, bool Demo, string? ExportIconsDirectory, bool TestNotification)
{
    public static StartupArguments Parse(IEnumerable<string> args)
    {
        var showPopup = false;
        ProviderId? popupProvider = null;
        var quit = false;
        var demo = false;
        string? exportDirectory = null;
        var testNotification = false;

        foreach (var arg in args)
        {
            var (name, value) = Split(arg);
            switch (name.ToLowerInvariant())
            {
                case "--show-popup":
                    showPopup = true;
                    if (value is not null && Enum.TryParse<ProviderId>(value, ignoreCase: true, out var id))
                    {
                        popupProvider = id;
                    }
                    break;
                case "--quit":
                    quit = true;
                    break;
                case "--demo":
                    demo = true;
                    break;
                case "--export-icons":
                    exportDirectory = string.IsNullOrWhiteSpace(value) ? Path.Combine(Environment.CurrentDirectory, "tray-icons") : value;
                    break;
                case "--test-notification":
                    testNotification = true;
                    break;
            }
        }
        return new StartupArguments(showPopup, popupProvider, quit, demo, exportDirectory, testNotification);
    }

    private static (string Name, string? Value) Split(string arg)
    {
        var index = arg.IndexOf('=');
        return index < 0 ? (arg, null) : (arg[..index], arg[(index + 1)..].Trim('"'));
    }
}
