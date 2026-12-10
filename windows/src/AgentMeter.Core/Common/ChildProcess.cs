using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace AgentMeter.Core.Common;

internal static class ChildProcess
{
    public static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// 콘솔 창 없이 CLI 를 띄우는 설정을 만듭니다. .cmd/.bat(npm 래퍼 등)는 cmd.exe 를 거쳐 실행합니다.
    /// </summary>
    public static ProcessStartInfo CreateStartInfo(
        string executable,
        string arguments,
        IReadOnlyDictionary<string, string>? environment = null)
    {
        ProcessStartInfo info;
        var extension = Path.GetExtension(executable);
        if (OperatingSystem.IsWindows()
            && (extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase) || extension.Equals(".bat", StringComparison.OrdinalIgnoreCase)))
        {
            var shell = Environment.GetEnvironmentVariable("ComSpec");
            if (string.IsNullOrWhiteSpace(shell))
            {
                shell = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            }
            // /s 와 바깥 따옴표: cmd 가 바깥 따옴표만 벗기고 나머지를 그대로 실행합니다(경로에 공백이 있어도 안전).
            info = new ProcessStartInfo(shell) { Arguments = $"/d /s /c \"\"{executable}\" {arguments}\"" };
        }
        else
        {
            info = new ProcessStartInfo(executable) { Arguments = arguments };
        }

        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        info.WindowStyle = ProcessWindowStyle.Hidden;
        info.RedirectStandardInput = true;
        info.RedirectStandardOutput = true;
        info.RedirectStandardError = true;
        info.StandardInputEncoding = Utf8NoBom;
        info.StandardOutputEncoding = Utf8NoBom;
        info.StandardErrorEncoding = Utf8NoBom;
        info.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        info.Environment["PATH"] = ExecutableLocator.BuildSearchPath();
        if (environment is not null)
        {
            foreach (var (key, value) in environment)
            {
                info.Environment[key] = value;
            }
        }
        return info;
    }

    /// <summary>npm 래퍼처럼 cmd → node → 실제 CLI 로 이어진 자식 프로세스까지 모두 종료합니다.</summary>
    public static void KillTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
        {
        }
    }

    public static async Task WaitForExitQuietlyAsync(Process process, TimeSpan timeout)
    {
        using var cancellation = new CancellationTokenSource(timeout);
        try
        {
            await process.WaitForExitAsync(cancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }
}

/// <summary>
/// 스트림을 끝까지 비동기로 모읍니다. 손자 프로세스가 파이프를 계속 잡고 있어도
/// <see cref="CompleteAsync"/> 가 정해진 시간 안에 지금까지 읽은 내용을 돌려줍니다.
/// </summary>
internal sealed class StreamCollector
{
    private const int MaxCharacters = 4 * 1024 * 1024;
    private readonly StringBuilder _buffer = new();
    private readonly Lock _gate = new();
    private readonly Task _pump;

    public StreamCollector(StreamReader reader)
    {
        _pump = Task.Run(async () =>
        {
            var chunk = new char[4096];
            try
            {
                int read;
                while ((read = await reader.ReadAsync(chunk.AsMemory()).ConfigureAwait(false)) > 0)
                {
                    lock (_gate)
                    {
                        if (_buffer.Length < MaxCharacters)
                        {
                            _buffer.Append(chunk, 0, read);
                        }
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or ObjectDisposedException or InvalidOperationException)
            {
            }
        });
    }

    public async Task<string> CompleteAsync(TimeSpan grace)
    {
        await Task.WhenAny(_pump, Task.Delay(grace)).ConfigureAwait(false);
        return Snapshot();
    }

    public string Snapshot()
    {
        lock (_gate)
        {
            return _buffer.ToString();
        }
    }
}
