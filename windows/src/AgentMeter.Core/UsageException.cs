namespace AgentMeter.Core;

/// <summary>사용량 조회가 실패한 이유의 분류입니다.</summary>
public enum UsageErrorKind
{
    /// <summary>CLI 또는 로그인 정보를 찾지 못했습니다.</summary>
    NotInstalled,
    LaunchFailed,
    TimedOut,
    CommandFailed,
    Unauthorized,
    RateLimited,
    Network,
    Server,
    InvalidResponse,
}

/// <summary>
/// 사용자에게 그대로 보여 줄 수 있는 한국어 메시지를 담은 조회 오류입니다.
/// </summary>
public sealed class UsageException : Exception
{
    public UsageException(
        UsageErrorKind kind,
        string message,
        string? detail = null,
        int? statusCode = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
        Detail = detail;
        StatusCode = statusCode;
    }

    public UsageErrorKind Kind { get; }

    /// <summary>서버나 CLI가 돌려준 원본 메시지(있을 때만).</summary>
    public string? Detail { get; }

    public int? StatusCode { get; }
}
