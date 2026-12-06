namespace LoadTester.Api.Clients;

/// <summary>
/// The only way services talk to external APIs. Wraps <see cref="HttpClient"/> with
/// a raw, never-throwing <see cref="SendAsync"/> for load traffic and typed helpers
/// for ordinary calls (token endpoints, etc.).
/// </summary>
public interface IHttpApiClient : IDisposable
{
    /// <summary>Sends a request, measures it, and classifies failures instead of throwing.</summary>
    Task<HttpCallResult> SendAsync(HttpRequestMessage request, HttpCallOptions options, CancellationToken ct);

    /// <summary>GET and deserialize the JSON body. Throws <see cref="ApiClientException"/> on failure.</summary>
    Task<T?> GetAsync<T>(string url, IDictionary<string, string>? headers, CancellationToken ct);

    /// <summary>POST a JSON body and deserialize the JSON response.</summary>
    Task<TResponse?> PostJsonAsync<TRequest, TResponse>(string url, TRequest body, IDictionary<string, string>? headers, CancellationToken ct);

    /// <summary>POST an application/x-www-form-urlencoded body and deserialize the JSON response.</summary>
    Task<TResponse?> PostFormAsync<TResponse>(string url, IEnumerable<KeyValuePair<string, string>> fields, IDictionary<string, string>? headers, CancellationToken ct);

    /// <summary>Reads and deserializes a JSON response body.</summary>
    Task<T?> GetFromBodyAsync<T>(HttpResponseMessage response, CancellationToken ct);
}

public interface IHttpApiClientFactory
{
    /// <summary>Creates a client with its own connection pool. Dispose it when done.</summary>
    IHttpApiClient Create(HttpClientSettings settings);
}
