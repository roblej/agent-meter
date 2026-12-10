using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using AgentMeter.Core.Common;

namespace AgentMeter.Core.Codex;

/// <summary>실행할 Codex 파일과 함께 넘길 환경 변수.</summary>
public sealed record CodexLaunchTarget(string Path, IReadOnlyDictionary<string, string>? Environment = null);

/// <summary>
/// `codex app-server --stdio` 를 띄워 JSON-RPC 로 한도와 사용량을 읽습니다.
/// </summary>
public sealed class CodexUsageClient
{
    private readonly TimeSpan _timeout;

    public CodexUsageClient(TimeSpan? timeout = null)
    {
        _timeout = timeout ?? TimeSpan.FromSeconds(15);
    }

    public bool IsInstalled() => Locate() is not null;

    public async Task<CodexUsageSnapshot> FetchAsync(CancellationToken cancellationToken = default)
    {
        var target = Locate() ?? throw CodexErrors.NotFound();
        var startInfo = ChildProcess.CreateStartInfo(target.Path, "app-server --stdio", target.Environment);

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException)
        {
            throw CodexErrors.LaunchFailed(exception.Message);
        }

        var standardError = new StreamCollector(process.StandardError);
        var state = new CodexRpcState();
        var timedOut = false;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_timeout);
        // 파이프 읽기는 취소 토큰을 무시할 수 있으므로, 이 작업과 경주시켜 시간 초과를 판단합니다.
        var timeoutTask = Task.Delay(Timeout.Infinite, timeout.Token);

        try
        {
            await WriteLineAsync(process.StandardInput, CodexRpcState.InitializeMessage(AppVersion)).ConfigureAwait(false);
            while (true)
            {
                var readTask = process.StandardOutput.ReadLineAsync();
                var winner = await Task.WhenAny(readTask, timeoutTask).ConfigureAwait(false);
                if (winner != readTask)
                {
                    _ = readTask.ContinueWith(static task => _ = task.Exception, TaskScheduler.Default);
                    timedOut = true;
                    break;
                }

                var line = await readTask.ConfigureAwait(false);
                if (line is null)
                {
                    break;
                }

                var action = state.Consume(line);
                if (action.HasFlag(CodexRpcAction.SendUsageRequests))
                {
                    foreach (var message in CodexRpcState.UsageRequestMessages())
                    {
                        await WriteLineAsync(process.StandardInput, message).ConfigureAwait(false);
                    }
                }
                if (action.HasFlag(CodexRpcAction.Completed) || action.HasFlag(CodexRpcAction.Failed))
                {
                    break;
                }
            }
        }
        catch (IOException)
        {
            // 프로세스가 먼저 끝나 파이프가 닫혔습니다. 아래에서 stderr 로 원인을 알려 줍니다.
        }
        finally
        {
            try
            {
                process.StandardInput.Close();
            }
            catch (Exception exception) when (exception is IOException or ObjectDisposedException or InvalidOperationException)
            {
            }
            await ChildProcess.WaitForExitQuietlyAsync(process, TimeSpan.FromMilliseconds(800)).ConfigureAwait(false);
            ChildProcess.KillTree(process);
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (state.FatalError is { } fatal)
        {
            throw CodexErrors.Server(fatal);
        }
        if (state.RateLimits is { } rateLimits)
        {
            return CodexProtocolParser.MakeSnapshot(rateLimits, state.Usage);
        }
        if (timedOut)
        {
            throw state.LastError is { } last ? CodexErrors.Server(last) : CodexErrors.TimedOut();
        }

        var errorText = await standardError.CompleteAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
        if (TextUtil.LastNonEmptyLine(errorText) is { } detail)
        {
            throw CodexErrors.Server(detail);
        }
        throw CodexErrors.InvalidResponse();
    }

    /// <summary>
    /// Codex 실행 파일을 찾습니다.
    /// 1) CODEX_PATH 2) npm 패키지 안의 네이티브 codex.exe 3) 알려진 설치 위치 4) PATH 5) npm 래퍼(codex.cmd)
    /// </summary>
    public static CodexLaunchTarget? Locate()
    {
        var configured = ExecutableLocator.FirstExisting([Environment.GetEnvironmentVariable("CODEX_PATH")]);
        if (configured is not null)
        {
            return new CodexLaunchTarget(configured);
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var npmPrefix = Path.Combine(appData, "npm");

        if (FindNpmNativeBinary(Path.Combine(npmPrefix, "node_modules", "@openai")) is { } native)
        {
            return new CodexLaunchTarget(native, NpmEnvironment(native));
        }

        var known = ExecutableLocator.FirstExisting(
        [
            Path.Combine(home, ".local", "bin", "codex.exe"),
            Path.Combine(home, ".codex", "bin", "codex.exe"),
            Path.Combine(localAppData, "Programs", "codex", "codex.exe"),
            Path.Combine(localAppData, "Programs", "Codex", "resources", "codex.exe"),
        ]);
        if (known is not null)
        {
            return new CodexLaunchTarget(known);
        }

        if (ExecutableLocator.FindOnPath("codex") is { } onPath)
        {
            return new CodexLaunchTarget(onPath);
        }

        var shim = ExecutableLocator.FirstExisting([Path.Combine(npmPrefix, "codex.cmd")]);
        return shim is null ? null : new CodexLaunchTarget(shim);
    }

    /// <summary>
    /// npm 으로 설치한 @openai/codex 는 node 래퍼가 vendor 폴더의 codex.exe 를 실행합니다.
    /// 래퍼(cmd → node)를 거치지 않도록 그 실행 파일을 직접 찾습니다. 현재 CPU 아키텍처와 맞는 것을 우선합니다.
    /// </summary>
    internal static string? FindNpmNativeBinary(string scopeDirectory)
    {
        if (!Directory.Exists(scopeDirectory))
        {
            return null;
        }

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            MaxRecursionDepth = 8,
            IgnoreInaccessible = true,
            MatchCasing = MatchCasing.CaseInsensitive,
        };

        var candidates = new List<string>();
        try
        {
            foreach (var packageDirectory in Directory.EnumerateDirectories(scopeDirectory, "codex*"))
            {
                candidates.AddRange(Directory.EnumerateFiles(packageDirectory, "codex.exe", options));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }

        if (candidates.Count == 0)
        {
            return null;
        }

        var preferred = RuntimeInformation.OSArchitecture == Architecture.Arm64
            ? new[] { "aarch64", "arm64" }
            : new[] { "x86_64", "x64" };
        return candidates
            .OrderByDescending(path => preferred.Any(tag => path.Contains(tag, StringComparison.OrdinalIgnoreCase)))
            .ThenBy(path => path.Length)
            .First();
    }

    /// <summary>node 래퍼가 하던 것처럼 vendor/&lt;triple&gt;/path 를 PATH 앞에 넣고 npm 관리 표시를 남깁니다.</summary>
    private static Dictionary<string, string> NpmEnvironment(string nativeBinary)
    {
        var environment = new Dictionary<string, string> { ["CODEX_MANAGED_BY_NPM"] = "1" };
        var tripleDirectory = Path.GetDirectoryName(Path.GetDirectoryName(nativeBinary));
        if (tripleDirectory is not null)
        {
            var extraPath = Path.Combine(tripleDirectory, "path");
            if (Directory.Exists(extraPath))
            {
                environment["PATH"] = extraPath + Path.PathSeparator + ExecutableLocator.BuildSearchPath();
            }
        }
        return environment;
    }

    private static async Task WriteLineAsync(StreamWriter writer, string line)
    {
        await writer.WriteAsync(line + "\n").ConfigureAwait(false);
        await writer.FlushAsync().ConfigureAwait(false);
    }

    private static string AppVersion =>
        typeof(CodexUsageClient).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? "0.1.0";
}
