using System.Net.Http.Headers;
using System.Text;
using AgentMeter.Core.Common;

namespace AgentMeter.Core.Claude;

/// <summary>
/// Claude Code 가 저장해 둔 OAuth 토큰으로 Anthropic 사용량 API 를 호출합니다.
/// Windows 에서는 macOS 키체인 대신 %USERPROFILE%\.claude\.credentials.json 을 읽습니다.
/// </summary>
public sealed class ClaudeUsageClient
{
    private static readonly Uri UsageUri = new("https://api.anthropic.com/api/oauth/usage");
    private const string OAuthBetaHeader = "oauth-2025-04-20";
    private const string UserAgent = "claude-code/2.1.337";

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

    public ClaudeUsageClient(
        HttpClient? httpClient = null,
        TimeSpan? timeout = null,
        Func<string, string?>? getEnvironmentVariable = null,
        Func<string, string?>? readFile = null,
        string? homeDirectory = null)
    {
        _httpClient = httpClient ?? SharedHttpClient;
        _timeout = timeout ?? TimeSpan.FromSeconds(15);
        _getEnvironmentVariable = getEnvironmentVariable ?? Environment.GetEnvironmentVariable;
        _readFile = readFile ?? ReadFileShared;
        _homeDirectory = homeDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    public bool HasCredentials() => LoadCredentials() is not null;

    public async Task<ClaudeUsageSnapshot> FetchAsync(CancellationToken cancellationToken = default)
    {
        var credentials = LoadCredentials() ?? throw ClaudeErrors.CredentialsNotFound();

        using var request = new HttpRequestMessage(HttpMethod.Get, UsageUri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credentials.AccessToken);
        request.Headers.TryAddWithoutValidation("anthropic-beta", OAuthBetaHeader);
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
            throw ClaudeErrors.Network("응답 시간이 초과되었습니다.");
        }
        catch (HttpRequestException exception)
        {
            throw ClaudeErrors.Network(exception.Message, exception);
        }

        return statusCode switch
        {
            >= 200 and < 300 => ClaudeUsageParser.ParseUsage(body, credentials.SubscriptionType),
            401 or 403 => throw ClaudeErrors.Unauthorized(),
            429 => throw ClaudeErrors.RateLimited(),
            _ => throw ClaudeErrors.Server(statusCode, ClaudeUsageParser.ExtractServerMessage(body)),
        };
    }

    /// <summary>토큰을 찾는 순서: 환경 변수 → CLAUDE_CONFIG_DIR → ~/.claude → ~ 바로 아래.</summary>
    public IEnumerable<string> CredentialFileCandidates()
    {
        var configDirectory = TextUtil.NonEmpty(_getEnvironmentVariable("CLAUDE_CONFIG_DIR"));
        if (configDirectory is not null)
        {
            yield return Path.Combine(configDirectory, ".credentials.json");
        }
        yield return Path.Combine(_homeDirectory, ".claude", ".credentials.json");
        yield return Path.Combine(_homeDirectory, ".credentials.json");
    }

    internal ClaudeCredentials? LoadCredentials()
    {
        foreach (var name in new[] { "CLAUDE_OAUTH_TOKEN", "CLAUDE_CODE_OAUTH_TOKEN" })
        {
            var token = TextUtil.NonEmpty(_getEnvironmentVariable(name));
            if (token is not null)
            {
                return new ClaudeCredentials(token, null);
            }
        }

        foreach (var path in CredentialFileCandidates())
        {
            var text = _readFile(path);
            if (text is not null && ClaudeUsageParser.ParseCredentials(text) is { } credentials)
            {
                return credentials;
            }
        }
        return null;
    }

    private static string? ReadFileShared(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }
            // Claude Code 가 토큰을 갱신하며 파일을 쓰는 중이어도 읽을 수 있게 공유 모드로 엽니다.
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
