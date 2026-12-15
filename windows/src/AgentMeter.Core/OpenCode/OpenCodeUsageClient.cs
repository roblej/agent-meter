using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using AgentMeter.Core.Common;

namespace AgentMeter.Core.OpenCode;

/// <summary>
/// OpenCode Go 사용량 API(https://opencode.ai/zen/go/v1/usage)를 호출합니다.
/// 자격 증명은 환경 변수 → `opencode auth export` → auth.json 순서로 찾습니다.
/// </summary>
public sealed class OpenCodeUsageClient
{
    private static readonly Uri UsageUri = new("https://opencode.ai/zen/go/v1/usage");
    private const string UserAgent = "AgentMeter/1.0";
    private static readonly TimeSpan ExportTimeout = TimeSpan.FromSeconds(5);

    private static readonly HttpClient SharedHttpClient = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(10),
    })
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };

    private readonly HttpClient _httpClient;
    private readonly TimeSpan _timeout;
    private readonly Func<string, string?> _getEnvironmentVariable;
    private readonly Func<string, string?> _readFile;
    private readonly string _homeDirectory;
    private readonly string _localAppData;
    private readonly Func<string?> _locateCli;

    public OpenCodeUsageClient(
        HttpClient? httpClient = null,
        TimeSpan? timeout = null,
        Func<string, string?>? getEnvironmentVariable = null,
        Func<string, string?>? readFile = null,
        string? homeDirectory = null,
        string? localAppData = null,
        Func<string?>? locateCli = null)
    {
        _httpClient = httpClient ?? SharedHttpClient;
        _timeout = timeout ?? TimeSpan.FromSeconds(15);
        _getEnvironmentVariable = getEnvironmentVariable ?? Environment.GetEnvironmentVariable;
        _readFile = readFile ?? ReadFileShared;
        _homeDirectory = homeDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        _localAppData = localAppData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        _locateCli = locateCli ?? Locate;
    }

    public bool HasCredentials() =>
        TokenFromEnvironment() is not null || TokenFromCredentialFiles() is not null;

    public async Task<OpenCodeUsageSnapshot> FetchAsync(CancellationToken cancellationToken = default)
    {
        var token = await LoadCredentialsAsync(cancellationToken).ConfigureAwait(false)
            ?? throw OpenCodeErrors.CredentialsNotFound();

        using var request = new HttpRequestMessage(HttpMethod.Get, UsageUri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_timeout);

        int statusCode;
        string body;
        try
        {
            using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeout.Token).ConfigureAwait(false);
            statusCode = (int)response.StatusCode;
            body = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw OpenCodeErrors.Network("응답 시간이 초과되었습니다.");
        }
        catch (HttpRequestException exception)
        {
            throw OpenCodeErrors.Network(exception.Message, exception);
        }

        return statusCode switch
        {
            >= 200 and < 300 => OpenCodeUsageParser.ParseUsage(body, "Go"),
            401 or 403 => throw OpenCodeErrors.Unauthorized(),
            429 => throw OpenCodeErrors.RateLimited(),
            _ => throw OpenCodeErrors.Server(statusCode, OpenCodeUsageParser.ExtractServerMessage(body)),
        };
    }

    private async Task<string?> LoadCredentialsAsync(CancellationToken cancellationToken)
    {
        if (TokenFromEnvironment() is { } envToken)
        {
            return envToken;
        }

        if (_locateCli() is { } executable)
        {
            var exported = await ExportCredentialsAsync(executable, cancellationToken).ConfigureAwait(false);
            if (exported is not null)
            {
                return exported;
            }
        }

        return TokenFromCredentialFiles();
    }

    private string? TokenFromCredentialFiles()
    {
        foreach (var path in CredentialFileCandidates())
        {
            var text = _readFile(path);
            if (text is not null && OpenCodeUsageParser.ParseAuthFile(text) is { } token)
            {
                return token;
            }
        }
        return null;
    }

    private string? TokenFromEnvironment()
    {
        foreach (var name in new[] { "OPENCODE_GO_API_KEY", "OPENCODE_API_KEY", "OPENCODE_ZEN_API_KEY" })
        {
            var token = TextUtil.NonEmpty(_getEnvironmentVariable(name));
            if (token is not null)
            {
                return token;
            }
        }
        return null;
    }

    /// <summary>토큰을 찾는 auth.json 후보 경로입니다.</summary>
    public IEnumerable<string> CredentialFileCandidates()
    {
        yield return Path.Combine(_homeDirectory, ".local", "share", "opencode", "auth.json");
        yield return Path.Combine(_localAppData, "opencode", "auth.json");
    }

    private async Task<string?> ExportCredentialsAsync(string executable, CancellationToken cancellationToken)
    {
        var startInfo = ChildProcess.CreateStartInfo(executable, "auth export");
        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException)
        {
            return null;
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
        timeout.CancelAfter(ExportTimeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            ChildProcess.KillTree(process);
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }

        var output = await standardOutput.CompleteAsync(TimeSpan.FromMilliseconds(500)).ConfigureAwait(false);
        await standardError.CompleteAsync(TimeSpan.FromMilliseconds(200)).ConfigureAwait(false);
        return OpenCodeUsageParser.ParseExportedCredentials(output);
    }

    /// <summary>
    /// OPENCODE_PATH → PATH → 공식 설치 위치(%USERPROFILE%\.opencode\bin, %LOCALAPPDATA%\opencode\bin, npm 전역) 순서로 찾습니다.
    /// </summary>
    public static string? Locate()
    {
        if (ExecutableLocator.FirstExisting([Environment.GetEnvironmentVariable("OPENCODE_PATH")]) is { } configured)
        {
            return configured;
        }

        if (ExecutableLocator.FindOnPath("opencode") is { } onPath)
        {
            return onPath;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return ExecutableLocator.FirstExisting(
        [
            Path.Combine(home, ".opencode", "bin", "opencode.exe"),
            Path.Combine(localAppData, "opencode", "bin", "opencode.exe"),
            Path.Combine(appData, "npm", "opencode.cmd"),
        ]);
    }

    private static string? ReadFileShared(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
