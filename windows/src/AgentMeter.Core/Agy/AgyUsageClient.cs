using System.ComponentModel;
using System.Diagnostics;
using AgentMeter.Core.Common;

namespace AgentMeter.Core.Agy;

/// <summary>`agy usage --json` 을 실행해 Antigravity 모델 그룹별 한도를 읽습니다.</summary>
public sealed class AgyUsageClient
{
    private readonly TimeSpan _timeout;

    public AgyUsageClient(TimeSpan? timeout = null)
    {
        _timeout = timeout ?? TimeSpan.FromSeconds(20);
    }

    public bool IsInstalled() => Locate() is not null;

    public async Task<AgyUsageSnapshot> FetchAsync(CancellationToken cancellationToken = default)
    {
        var executable = Locate() ?? throw AgyErrors.NotFound();
        var startInfo = ChildProcess.CreateStartInfo(executable, "usage --json");

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException)
        {
            throw AgyErrors.LaunchFailed(exception.Message);
        }

        try
        {
            process.StandardInput.Close();
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
        }

        var standardOutput = new StreamCollector(process.StandardOutput);
        var standardError = new StreamCollector(process.StandardError);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_timeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            ChildProcess.KillTree(process);
            cancellationToken.ThrowIfCancellationRequested();
            throw AgyErrors.TimedOut();
        }

        var output = await standardOutput.CompleteAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
        var errors = await standardError.CompleteAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);

        if (process.ExitCode != 0)
        {
            try
            {
                return AgyUsageParser.Parse(output);
            }
            catch (UsageException)
            {
            }
            var message = TextUtil.LastNonEmptyLine(errors)
                ?? TextUtil.LastNonEmptyLine(output)
                ?? $"종료 코드 {process.ExitCode}";
            throw AgyErrors.CommandFailed(message);
        }

        return AgyUsageParser.Parse(output);
    }

    /// <summary>
    /// AGY_PATH → 공식 설치 위치(%LOCALAPPDATA%\agy\bin) → PATH → winget → Antigravity 앱 폴더 순서로 agy 를 찾습니다.
    /// 공식 설치(install.ps1 / winget install Google.AntigravityCLI)는 agy.exe 를 %LOCALAPPDATA%\agy\bin 에 둡니다.
    /// </summary>
    public static string? Locate()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var configured = ExecutableLocator.FirstExisting(
        [
            Environment.GetEnvironmentVariable("AGY_PATH"),
            Path.Combine(localAppData, "agy", "bin", "agy.exe"),
        ]);
        if (configured is not null)
        {
            return configured;
        }

        if (ExecutableLocator.FindOnPath("agy") is { } onPath)
        {
            return onPath;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var localPrograms = Path.Combine(localAppData, "Programs", "Antigravity");
        var programFiles = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Antigravity");
        return ExecutableLocator.FirstExisting(
        [
            Path.Combine(localAppData, "Microsoft", "WinGet", "Links", "agy.exe"),
            Path.Combine(home, ".local", "bin", "agy.exe"),
            Path.Combine(localPrograms, "resources", "agy.exe"),
            Path.Combine(localPrograms, "resources", "bin", "agy.exe"),
            Path.Combine(localPrograms, "bin", "agy.exe"),
            Path.Combine(localPrograms, "bin", "agy.cmd"),
            Path.Combine(programFiles, "resources", "agy.exe"),
            Path.Combine(programFiles, "bin", "agy.cmd"),
        ]) ?? FindInWingetPackages(Path.Combine(localAppData, "Microsoft", "WinGet", "Packages"));
    }

    /// <summary>winget 이 포터블 패키지를 풀어 두는 폴더(Google.AntigravityCLI_*)에서 agy.exe 를 찾습니다.</summary>
    internal static string? FindInWingetPackages(string packagesDirectory)
    {
        if (!Directory.Exists(packagesDirectory))
        {
            return null;
        }
        try
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                MaxRecursionDepth = 4,
                IgnoreInaccessible = true,
                MatchCasing = MatchCasing.CaseInsensitive,
            };
            return Directory.EnumerateDirectories(packagesDirectory, "Google.AntigravityCLI*")
                .SelectMany(directory => Directory.EnumerateFiles(directory, "agy.exe", options))
                .FirstOrDefault();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
