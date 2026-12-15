using AgentMeter.Core;

namespace AgentMeter.Core.Tests;

/// <summary>"에이전트 연결" 메뉴가 실행하는 공식 설치·로그인 명령.</summary>
public class ProviderSetupTests
{
    [Fact]
    public void ProvidersDescribeOfficialLoginCommands()
    {
        Assert.Equal("claude", ProviderSetups.Claude.LoginCommand);
        Assert.Equal("@anthropic-ai/claude-code", ProviderSetups.Claude.NpmPackage);
        Assert.Equal("codex login", ProviderSetups.Codex.LoginCommand);
        Assert.Equal("@openai/codex", ProviderSetups.Codex.NpmPackage);

        // Antigravity CLI(개인 Gemini 포함)의 Windows 공식 설치: winget install Google.AntigravityCLI
        Assert.Null(ProviderSetups.Agy.NpmPackage);
        Assert.Equal("Google.AntigravityCLI", ProviderSetups.Agy.WingetId);
        Assert.Equal("agy", ProviderSetups.Agy.LoginCommand);
        Assert.NotNull(ProviderSetups.Agy.InstallUrl);

        Assert.Equal("opencode auth login", ProviderSetups.OpenCode.LoginCommand);
        Assert.Equal("opencode-ai", ProviderSetups.OpenCode.NpmPackage);
        Assert.Null(ProviderSetups.OpenCode.WingetId);
        Assert.Equal("https://opencode.ai", ProviderSetups.OpenCode.InstallUrl);
    }

    [Fact]
    public void LoginHintsAreSafeForCmdEcho()
    {
        // 터미널(cmd)에 echo 로 보여 주므로 명령 구분 문자가 들어가면 안 됩니다.
        foreach (var setup in new[] { ProviderSetups.Claude, ProviderSetups.Codex, ProviderSetups.Agy, ProviderSetups.OpenCode })
        {
            Assert.DoesNotContain(setup.LoginHint, c => c is '&' or '|' or '<' or '>' or '^' or '%' or '"');
        }
    }

    [Fact]
    public void ProvidersAreOrderedLikeTheMacApp()
    {
        Assert.Equal(
            new[] { ProviderId.Codex, ProviderId.Claude, ProviderId.Agy, ProviderId.OpenCode },
            Enum.GetValues<ProviderId>());
    }
}
