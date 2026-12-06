using LoadTester.Api.Models;

namespace LoadTester.Api.Clients;

/// <summary>Connection-level settings for a client instance.</summary>
public sealed record HttpClientSettings
{
    public HttpVersionPreference HttpVersion { get; init; } = HttpVersionPreference.Http11;

    /// <summary>0 means no limit.</summary>
    public int MaxConnectionsPerServer { get; init; }
    public bool FollowRedirects { get; init; } = true;
    public bool IgnoreTlsErrors { get; init; }
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);

    public static HttpClientSettings From(LoadProfile load) => new()
    {
        HttpVersion = load.HttpVersion,
        MaxConnectionsPerServer = load.MaxConnectionsPerServer,
        FollowRedirects = load.FollowRedirects,
        IgnoreTlsErrors = load.IgnoreTlsErrors,
        Timeout = TimeSpan.FromSeconds(load.TimeoutSeconds)
    };
}

/// <summary>Options for a single raw call.</summary>
public sealed record HttpCallOptions
{
    /// <summary>Keep the response body (up to <see cref="MaxBodyBytes"/>). Otherwise it is read and discarded.</summary>
    public bool CaptureBody { get; init; }
    public bool CaptureHeaders { get; init; }
    public int MaxBodyBytes { get; init; } = 64 * 1024;

    public static readonly HttpCallOptions Discard = new();
    public static readonly HttpCallOptions Capture = new() { CaptureBody = true, CaptureHeaders = true };
}

public enum HttpErrorKind
{
    None,
    Timeout,
    ConnectionRefused,
    HostNotFound,
    ConnectionError,
    TlsError,
    Cancelled,
    AuthError,
    Unknown
}

/// <summary>Result of a raw call. Never throws for HTTP or transport errors.</summary>
public sealed class HttpCallResult
{
    public int? StatusCode { get; init; }
    public string? ReasonPhrase { get; init; }
    public HttpErrorKind Error { get; init; }
    public string? ErrorMessage { get; init; }

    /// <summary>Time from just before sending until the body was fully read.</summary>
    public TimeSpan Elapsed { get; init; }
    public long BytesReceived { get; init; }
    public Dictionary<string, string>? Headers { get; init; }
    public string? Body { get; init; }
    public bool BodyTruncated { get; init; }

    public bool IsSuccessStatus => StatusCode is >= 200 and < 400;
}

/// <summary>Thrown by the typed helpers (GetAsync, PostFormAsync, ...) on a non-success response.</summary>
public sealed class ApiClientException(string message, int? statusCode = null, string? body = null, Exception? inner = null)
    : Exception(message, inner)
{
    public int? StatusCode { get; } = statusCode;
    public string? ResponseBody { get; } = body;
}
