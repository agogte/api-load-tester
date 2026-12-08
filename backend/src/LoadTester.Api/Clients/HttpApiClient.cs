using System.Buffers;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Text.Json;
using LoadTester.Api.Models;

namespace LoadTester.Api.Clients;

public sealed class HttpApiClient : IHttpApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly HttpClientSettings _settings;

    public HttpApiClient(HttpClientSettings settings)
    {
        _settings = settings;

        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = settings.FollowRedirects,
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            EnableMultipleHttp2Connections = true,
            UseCookies = false,
            ConnectTimeout = settings.Timeout,
            ConnectCallback = ConnectAsync
        };

        if (settings.MaxConnectionsPerServer > 0)
            handler.MaxConnectionsPerServer = settings.MaxConnectionsPerServer;

        if (settings.IgnoreTlsErrors)
        {
            handler.SslOptions = new SslClientAuthenticationOptions
            {
                RemoteCertificateValidationCallback = static (_, _, _, _) => true
            };
        }

        _http = new HttpClient(handler, disposeHandler: true)
        {
            // Per-call timeouts are applied with a CancellationToken so they can be told apart from user cancellation.
            Timeout = Timeout.InfiniteTimeSpan
        };
    }

    /// <summary>
    /// Connects to each resolved address in turn. "localhost" always tries both ::1 and
    /// 127.0.0.1, as browsers and curl do: some systems resolve it to only one of them,
    /// while local dev servers often listen on only the other.
    /// </summary>
    internal static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var (host, port) = (context.DnsEndPoint.Host, context.DnsEndPoint.Port);

        IPAddress[] addresses;
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
            addresses = [IPAddress.IPv6Loopback, IPAddress.Loopback];
        else if (IPAddress.TryParse(host.Trim('[', ']'), out var literal))
            addresses = [literal];
        else
            addresses = await Dns.GetHostAddressesAsync(host, ct);

        Exception? last = null;
        foreach (var address in addresses)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, port), ct);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException ex)
            {
                socket.Dispose();
                last = ex;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        throw last ?? new SocketException((int)SocketError.HostNotFound);
    }

    public async Task<HttpCallResult> SendAsync(HttpRequestMessage request, HttpCallOptions options, CancellationToken ct)
    {
        ApplyVersion(request);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(_settings.Timeout);

        long start = Stopwatch.GetTimestamp();
        HttpResponseMessage? response = null;
        try
        {
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);

            var (bytes, body, truncated) = await ReadBodyAsync(response, options, timeoutCts.Token);

            return new HttpCallResult
            {
                StatusCode = (int)response.StatusCode,
                ReasonPhrase = response.ReasonPhrase,
                Elapsed = Stopwatch.GetElapsedTime(start),
                BytesReceived = bytes,
                Body = body,
                BodyTruncated = truncated,
                Headers = options.CaptureHeaders ? CollectHeaders(response) : null
            };
        }
        catch (Exception ex)
        {
            var kind = Classify(ex, ct);
            return new HttpCallResult
            {
                StatusCode = response is null ? null : (int)response.StatusCode,
                Error = kind,
                ErrorMessage = kind == HttpErrorKind.Timeout
                    ? $"No response within {_settings.Timeout.TotalSeconds:0.#}s"
                    : Innermost(ex).Message,
                Elapsed = Stopwatch.GetElapsedTime(start)
            };
        }
        finally
        {
            response?.Dispose();
        }
    }

    public async Task<T?> GetAsync<T>(string url, IDictionary<string, string>? headers, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        AddHeaders(request, headers);
        return await SendTypedAsync<T>(request, ct);
    }

    public async Task<TResponse?> PostJsonAsync<TRequest, TResponse>(string url, TRequest body, IDictionary<string, string>? headers, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(body, options: JsonOptions)
        };
        AddHeaders(request, headers);
        return await SendTypedAsync<TResponse>(request, ct);
    }

    public async Task<TResponse?> PostFormAsync<TResponse>(string url, IEnumerable<KeyValuePair<string, string>> fields, IDictionary<string, string>? headers, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new FormUrlEncodedContent(fields)
        };
        AddHeaders(request, headers);
        return await SendTypedAsync<TResponse>(request, ct);
    }

    public async Task<T?> GetFromBodyAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.Content.Headers.ContentLength == 0)
            return default;

        try
        {
            return await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct);
        }
        catch (JsonException ex)
        {
            throw new ApiClientException($"Response body is not valid JSON for {typeof(T).Name}.", (int)response.StatusCode, inner: ex);
        }
    }

    public void Dispose() => _http.Dispose();

    private async Task<T?> SendTypedAsync<T>(HttpRequestMessage request, CancellationToken ct)
    {
        ApplyVersion(request);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(_settings.Timeout);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            var kind = Classify(ex, ct);
            throw new ApiClientException($"{request.Method} {request.RequestUri} failed: {kind} ({Innermost(ex).Message})", inner: ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var text = await response.Content.ReadAsStringAsync(timeoutCts.Token);
                throw new ApiClientException(
                    $"{request.Method} {request.RequestUri} returned {(int)response.StatusCode} {response.ReasonPhrase}",
                    (int)response.StatusCode,
                    text.Length > 2000 ? text[..2000] : text);
            }

            return await GetFromBodyAsync<T>(response, timeoutCts.Token);
        }
    }

    private void ApplyVersion(HttpRequestMessage request)
    {
        if (_settings.HttpVersion == HttpVersionPreference.Http2)
        {
            request.Version = HttpVersion.Version20;
            request.VersionPolicy = HttpVersionPolicy.RequestVersionOrLower;
        }
        else
        {
            request.Version = HttpVersion.Version11;
            request.VersionPolicy = HttpVersionPolicy.RequestVersionExact;
        }
    }

    private static async Task<(long bytes, string? body, bool truncated)> ReadBodyAsync(
        HttpResponseMessage response, HttpCallOptions options, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var buffer = ArrayPool<byte>.Shared.Rent(16 * 1024);
        try
        {
            long total = 0;
            MemoryStream? captured = options.CaptureBody ? new MemoryStream() : null;
            int read;
            while ((read = await stream.ReadAsync(buffer, ct)) > 0)
            {
                total += read;
                if (captured is not null && captured.Length < options.MaxBodyBytes)
                {
                    var take = (int)Math.Min(read, options.MaxBodyBytes - captured.Length);
                    captured.Write(buffer, 0, take);
                }
            }

            if (captured is null)
                return (total, null, false);

            var charset = response.Content.Headers.ContentType?.CharSet;
            Encoding encoding;
            try { encoding = charset is null ? Encoding.UTF8 : Encoding.GetEncoding(charset.Trim('"')); }
            catch (ArgumentException) { encoding = Encoding.UTF8; }

            return (total, encoding.GetString(captured.GetBuffer(), 0, (int)captured.Length), total > captured.Length);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static Dictionary<string, string> CollectHeaders(HttpResponseMessage response)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var h in response.Headers)
            headers[h.Key] = string.Join(", ", h.Value);
        foreach (var h in response.Content.Headers)
            headers[h.Key] = string.Join(", ", h.Value);
        return headers;
    }

    private static void AddHeaders(HttpRequestMessage request, IDictionary<string, string>? headers)
    {
        if (headers is null) return;
        foreach (var (key, value) in headers)
        {
            if (!request.Headers.TryAddWithoutValidation(key, value))
                request.Content?.Headers.TryAddWithoutValidation(key, value);
        }
    }

    internal static HttpErrorKind Classify(Exception ex, CancellationToken callerToken)
    {
        if (ex is OperationCanceledException)
            return callerToken.IsCancellationRequested ? HttpErrorKind.Cancelled : HttpErrorKind.Timeout;

        for (var e = ex; e is not null; e = e.InnerException)
        {
            switch (e)
            {
                case AuthenticationException:
                    return HttpErrorKind.TlsError;
                case SocketException se:
                    return se.SocketErrorCode switch
                    {
                        SocketError.ConnectionRefused => HttpErrorKind.ConnectionRefused,
                        SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain => HttpErrorKind.HostNotFound,
                        SocketError.TimedOut => HttpErrorKind.Timeout,
                        _ => HttpErrorKind.ConnectionError
                    };
                case HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError }:
                    return HttpErrorKind.HostNotFound;
                case HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError }:
                    return HttpErrorKind.TlsError;
            }
        }

        return ex is HttpRequestException or IOException ? HttpErrorKind.ConnectionError : HttpErrorKind.Unknown;
    }

    private static Exception Innermost(Exception ex)
    {
        while (ex.InnerException is not null) ex = ex.InnerException;
        return ex;
    }
}

public sealed class HttpApiClientFactory : IHttpApiClientFactory
{
    public IHttpApiClient Create(HttpClientSettings settings) => new HttpApiClient(settings);
}
