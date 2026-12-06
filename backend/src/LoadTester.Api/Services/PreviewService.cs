using LoadTester.Api.Clients;
using LoadTester.Api.Models;
using LoadTester.Api.Services.Auth;

namespace LoadTester.Api.Services;

public interface IPreviewService
{
    /// <summary>Sends the request once and returns the full response, for checking a config before a run.</summary>
    Task<PreviewResponse> SendOnceAsync(RequestTemplate template, AuthSpec auth, HttpClientSettings settings, CancellationToken ct);
}

public sealed class PreviewService(IHttpApiClientFactory clientFactory, IAuthService authService) : IPreviewService
{
    public async Task<PreviewResponse> SendOnceAsync(RequestTemplate template, AuthSpec auth, HttpClientSettings settings, CancellationToken ct)
    {
        using var client = clientFactory.Create(settings);
        var applier = await authService.CreateApplierAsync(auth, client, ct);

        using var message = template.CreateMessage();
        await applier.ApplyAsync(message, ct);
        var result = await client.SendAsync(message, HttpCallOptions.Capture, ct);

        return new PreviewResponse
        {
            Url = template.Uri.ToString(),
            StatusCode = result.StatusCode,
            ReasonPhrase = result.ReasonPhrase,
            LatencyMs = Math.Round(result.Elapsed.TotalMilliseconds, 3),
            BytesReceived = result.BytesReceived,
            Headers = result.Headers ?? [],
            Body = result.Body,
            BodyTruncated = result.BodyTruncated,
            Error = result.Error == HttpErrorKind.None ? null : result.Error.ToString(),
            ErrorMessage = result.ErrorMessage
        };
    }
}
