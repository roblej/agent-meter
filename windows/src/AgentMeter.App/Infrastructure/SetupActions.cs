using System.Diagnostics;
using AgentMeter.Core;
using AgentMeter.Core.Common;

namespace AgentMeter.App.Infrastructure;

internal enum SetupKind
{
    /// <summary>CLI 가 설치되어 있어 로그인 명령만 실행합니다.</summary>
    Login,

    /// <summary>npm 으로 설치한 뒤 같은 창에서 로그인합니다.</summary>
    NpmInstallAndLogin,

    /// <summary>winget 으로 설치합니다. 창을 닫으면 로그인 창을 이어서 엽니다.</summary>
    WingetInstall,

    /// <summary>명령으로 설치할 수 없어 설치 안내 페이지를 엽니다.</summary>
    OpenInstallPage,
}

/// <param name="Process">연 터미널 창(웹 페이지만 열었으면 null)</param>
internal sealed record SetupLaunch(Process? Process, SetupKind Kind);

/// <summary>
/// "에이전트 연결": 이 앱은 직접 로그인하지 않고, 각 공식 CLI 의 설치·로그인 명령을 보이는 터미널 창에서 실행합니다.
/// 사용자가 터미널과 브라우저에서 직접 로그인하고, 창을 닫으면 앱이 다시 조회합니다.
/// </summary>
internal static class SetupActions
{
    private const string NodeDownloadUrl = "https://nodejs.org/";

    /// <summary>팝업 오류 상자의 버튼 글자.</summary>
    public static string ButtonText(IUsageProvider provider) => Kind(provider) switch
    {
        SetupKind.Login => "로그인",
        SetupKind.NpmInstallAndLogin or SetupKind.WingetInstall => "설치 후 로그인",
        _ => "설치 페이지 열기",
    };

    /// <summary>오른쪽 클릭·⋯ 메뉴의 "에이전트 연결" 항목 글자.</summary>
    public static string MenuText(IUsageProvider provider, bool connected)
    {
        if (connected)
        {
            return $"{provider.Name}: 연결됨 (다시 로그인)";
        }
        return Kind(provider) switch
        {
            SetupKind.Login => $"{provider.Name}: 로그인…",
            SetupKind.NpmInstallAndLogin or SetupKind.WingetInstall => $"{provider.Name}: 설치 후 로그인…",
            _ => $"{provider.Name}: 설치 페이지 열기…",
        };
    }

    /// <summary>설치·로그인을 시작합니다.</summary>
    public static SetupLaunch Run(IUsageProvider provider)
    {
        var setup = provider.Setup;
        var kind = Kind(provider);
        if (kind == SetupKind.OpenInstallPage)
        {
            OpenUrl(setup.InstallUrl ?? NodeDownloadUrl);
            return new SetupLaunch(null, kind);
        }
        if (kind == SetupKind.NpmInstallAndLogin && ExecutableLocator.FindOnPath("npm") is null)
        {
            // npm 이 없으면 Node.js 부터 설치해야 합니다.
            OpenUrl(NodeDownloadUrl);
            return new SetupLaunch(null, SetupKind.OpenInstallPage);
        }

        string command;
        string title;
        string hint;
        switch (kind)
        {
            case SetupKind.Login:
                // 방금 설치해 PATH 가 아직 갱신되지 않았을 수 있으므로 찾은 실행 파일 경로로 실행합니다.
                var cli = provider.FindCli();
                command = cli is null
                    ? setup.LoginCommand
                    : string.IsNullOrWhiteSpace(setup.LoginArguments) ? $"\"{cli}\"" : $"\"{cli}\" {setup.LoginArguments}";
                title = $"Agent Meter - {provider.Name} 로그인";
                hint = setup.LoginHint;
                break;
            case SetupKind.NpmInstallAndLogin:
                command = $"npm install -g {setup.NpmPackage} && {setup.LoginCommand}";
                title = $"Agent Meter - {provider.Name} 설치 및 로그인";
                hint = setup.LoginHint;
                break;
            default:
                command = $"winget install --id {setup.WingetId} -e --source winget";
                title = $"Agent Meter - {provider.Name} 설치";
                hint = "winget으로 설치합니다. 설치가 끝나면 이 창을 닫으세요. Agent Meter가 로그인 창을 이어서 엽니다.";
                break;
        }

        var shell = Environment.GetEnvironmentVariable("ComSpec");
        if (string.IsNullOrWhiteSpace(shell))
        {
            shell = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        }
        var info = new ProcessStartInfo(shell, $"/k title {title} & echo {hint} & echo. & {command}")
        {
            UseShellExecute = true,
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };
        Log.Info($"{provider.Name} 연결 터미널을 엽니다({kind}).");
        return new SetupLaunch(Process.Start(info), kind);
    }

    private static SetupKind Kind(IUsageProvider provider)
    {
        if (provider.IsCliInstalled())
        {
            return SetupKind.Login;
        }
        if (provider.Setup.NpmPackage is not null)
        {
            return SetupKind.NpmInstallAndLogin;
        }
        if (provider.Setup.WingetId is not null && ExecutableLocator.FindOnPath("winget") is not null)
        {
            return SetupKind.WingetInstall;
        }
        return SetupKind.OpenInstallPage;
    }

    private static void OpenUrl(string url) =>
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
}
