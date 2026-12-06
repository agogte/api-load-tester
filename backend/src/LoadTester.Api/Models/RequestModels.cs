using System.ComponentModel.DataAnnotations;

namespace LoadTester.Api.Models;

/// <summary>A single key/value row (query param, header, path param, form field).</summary>
public sealed class KeyValueItem
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";

    /// <summary>Disabled rows are kept in the config but not sent.</summary>
    public bool Enabled { get; set; } = true;
}

public enum BodyType
{
    None,
    Json,
    FormUrlEncoded,
    Raw
}

public sealed class BodySpec
{
    public BodyType Type { get; set; } = BodyType.None;

    /// <summary>Body text for Json and Raw bodies.</summary>
    public string? Content { get; set; }

    /// <summary>Content-Type for Raw bodies. Defaults to text/plain.</summary>
    public string? ContentType { get; set; }

    /// <summary>Fields for FormUrlEncoded bodies.</summary>
    public List<KeyValueItem> FormFields { get; set; } = [];
}

public enum AuthType
{
    None,
    ApiKey,
    Bearer,
    Basic,
    OAuth2ClientCredentials
}

public enum ApiKeyLocation
{
    Header,
    Query
}

/// <summary>
/// Auth settings. Only the fields relevant to <see cref="Type"/> are used.
/// For anything not covered here, add headers directly to the request.
/// </summary>
public sealed class AuthSpec
{
    public AuthType Type { get; set; } = AuthType.None;

    // ApiKey
    public string? ApiKeyName { get; set; }
    public string? ApiKeyValue { get; set; }
    public ApiKeyLocation ApiKeyLocation { get; set; } = ApiKeyLocation.Header;

    // Bearer
    public string? Token { get; set; }

    // Basic
    public string? Username { get; set; }
    public string? Password { get; set; }

    // OAuth2 client credentials
    public string? TokenUrl { get; set; }
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    public string? Scope { get; set; }
}

/// <summary>The HTTP request to send.</summary>
public sealed class RequestSpec
{
    /// <example>GET</example>
    public string Method { get; set; } = "GET";

    /// <summary>Absolute URL. Use {{name}} placeholders for path params.</summary>
    /// <example>http://localhost:5080/api/health</example>
    [Required]
    public string Url { get; set; } = "";

    public List<KeyValueItem> PathParams { get; set; } = [];
    public List<KeyValueItem> QueryParams { get; set; } = [];
    public List<KeyValueItem> Headers { get; set; } = [];
    public BodySpec Body { get; set; } = new();
    public AuthSpec Auth { get; set; } = new();
}

public enum HttpVersionPreference
{
    Http11,
    Http2
}

/// <summary>How hard and how long to hit the target.</summary>
public sealed class LoadProfile
{
    /// <summary>Target requests per second once ramp-up is done.</summary>
    /// <example>50</example>
    public int RatePerSecond { get; set; } = 10;

    /// <summary>Total test length in seconds, including ramp-up.</summary>
    /// <example>10</example>
    public int DurationSeconds { get; set; } = 10;

    /// <summary>Seconds to ramp linearly from 0 to <see cref="RatePerSecond"/>.</summary>
    public int RampUpSeconds { get; set; }

    /// <summary>Most requests in flight at once. Extra scheduled requests are counted as dropped.</summary>
    public int MaxConcurrency { get; set; } = 1000;

    public int TimeoutSeconds { get; set; } = 30;
    public HttpVersionPreference HttpVersion { get; set; } = HttpVersionPreference.Http11;

    /// <summary>0 means no limit.</summary>
    public int MaxConnectionsPerServer { get; set; }

    public bool FollowRedirects { get; set; } = true;

    /// <summary>Accept any TLS certificate. For local/dev targets only.</summary>
    public bool IgnoreTlsErrors { get; set; }
}

public sealed class StartRunRequest
{
    /// <example>Health check smoke test</example>
    public string? Name { get; set; }

    [Required]
    public RequestSpec Request { get; set; } = new();

    [Required]
    public LoadProfile Load { get; set; } = new();

    /// <summary>
    /// Required when the target is not localhost or a private network address:
    /// confirms you own the target or are authorized to load test it.
    /// </summary>
    public bool AcknowledgeExternalTarget { get; set; }
}

public sealed class PreviewRequest
{
    [Required]
    public RequestSpec Request { get; set; } = new();

    public int TimeoutSeconds { get; set; } = 30;
    public HttpVersionPreference HttpVersion { get; set; } = HttpVersionPreference.Http11;
    public bool FollowRedirects { get; set; } = true;
    public bool IgnoreTlsErrors { get; set; }
    public bool AcknowledgeExternalTarget { get; set; }
}

public enum ReportFormat
{
    Html,
    Json,
    Csv
}
