using System.Net.Http.Headers;
using System.Text.Json.Serialization;
using LoadTester.Api.Clients;
using LoadTester.Api.Infrastructure;
using LoadTester.Api.Models;

namespace LoadTester.Api.Services.Auth;

/// <summary>Adds per-request auth that can't be baked into the template (e.g. expiring tokens).</summary>
public interface IAuthApplier
{
    ValueTask ApplyAsync(HttpRequestMessage request, CancellationToken ct);
}

public interface IAuthService
{
    /// <summary>
    /// Returns the per-request auth step for the spec. For OAuth2 this fetches the first
    /// token up front, so bad credentials fail the run before any load is sent.
    /// </summary>
    Task<IAuthApplier> CreateApplierAsync(AuthSpec auth, IHttpApiClient client, CancellationToken ct);
}

public sealed class AuthService(ILogger<AuthService> logger) : IAuthService
{
    public async Task<IAuthApplier> CreateApplierAsync(AuthSpec auth, IHttpApiClient client, CancellationToken ct)
    {
        if (auth.Type != AuthType.OAuth2ClientCredentials)
            return NoOpAuthApplier.Instance;

        var applier = new OAuth2ClientCredentialsApplier(auth, client, logger);
        try
        {
            await applier.GetTokenAsync(ct);
        }
        catch (ApiClientException ex)
        {
            throw new RequestValidationException("request.auth", $"Could not get an OAuth2 token: {ex.Message}");
        }
        return applier;
    }
}

internal sealed class NoOpAuthApplier : IAuthApplier
{
    public static readonly NoOpAuthApplier Instance = new();
    public ValueTask ApplyAsync(HttpRequestMessage request, CancellationToken ct) => ValueTask.CompletedTask;
}

/// <summary>
/// Shares one token across all workers and refreshes it shortly before it expires.
/// </summary>
internal sealed class OAuth2ClientCredentialsApplier(AuthSpec auth, IHttpApiClient client, ILogger logger) : IAuthApplier
{
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private volatile TokenState? _token;

    public async ValueTask ApplyAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var token = await GetTokenAsync(ct);
        request.Headers.Authorization = new AuthenticationHeaderValue(token.Type, token.AccessToken);
    }

    public async ValueTask<TokenState> GetTokenAsync(CancellationToken ct)
    {
        var current = _token;
        if (current is not null && DateTimeOffset.UtcNow < current.RefreshAt)
            return current;

        await _refreshLock.WaitAsync(ct);
        try
        {
            current = _token;
            if (current is not null && DateTimeOffset.UtcNow < current.RefreshAt)
                return current;

            var fields = new List<KeyValuePair<string, string>>
            {
                new("grant_type", "client_credentials"),
                new("client_id", auth.ClientId ?? ""),
                new("client_secret", auth.ClientSecret ?? "")
            };
            if (!string.IsNullOrWhiteSpace(auth.Scope))
                fields.Add(new("scope", auth.Scope));

            var response = await client.PostFormAsync<OAuthTokenResponse>(auth.TokenUrl!, fields, null, ct);
            if (string.IsNullOrEmpty(response?.AccessToken))
                throw new ApiClientException("Token endpoint returned no access_token.");

            var lifetime = TimeSpan.FromSeconds(response.ExpiresIn is > 0 ? response.ExpiresIn.Value : 3600);
            var refreshIn = lifetime > RefreshMargin * 2 ? lifetime - RefreshMargin : lifetime / 2;
            var tokenType = string.IsNullOrWhiteSpace(response.TokenType) ||
                            response.TokenType.Equals("bearer", StringComparison.OrdinalIgnoreCase)
                ? "Bearer"
                : response.TokenType;

            _token = current = new TokenState(response.AccessToken, tokenType, DateTimeOffset.UtcNow + refreshIn);
            logger.LogInformation("Fetched OAuth2 token from {TokenUrl}, valid for {Seconds}s", auth.TokenUrl, lifetime.TotalSeconds);
            return current;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    internal sealed record TokenState(string AccessToken, string Type, DateTimeOffset RefreshAt);

    private sealed class OAuthTokenResponse
    {
        [JsonPropertyName("access_token")] public string? AccessToken { get; set; }
        [JsonPropertyName("token_type")] public string? TokenType { get; set; }
        [JsonPropertyName("expires_in")] public int? ExpiresIn { get; set; }
    }
}
