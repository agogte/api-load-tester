using LoadTester.Api.Clients;
using LoadTester.Api.Infrastructure;
using LoadTester.Api.Models;
using LoadTester.Api.Services;
using Microsoft.Extensions.Options;

namespace LoadTester.Api.Orchestrators;

public interface IPreviewOrchestrator
{
    Task<PreviewResponse> SendOnceAsync(PreviewRequest request, CancellationToken ct);
}

public sealed class PreviewOrchestrator(
    IRequestBuilderService requestBuilder,
    IGuardrailService guardrails,
    IPreviewService previews,
    IOptions<LoadTesterOptions> options) : IPreviewOrchestrator
{
    public async Task<PreviewResponse> SendOnceAsync(PreviewRequest request, CancellationToken ct)
    {
        var max = options.Value.MaxTimeoutSeconds;
        if (request.TimeoutSeconds < 1 || request.TimeoutSeconds > max)
            throw new RequestValidationException("timeoutSeconds", $"Timeout must be between 1 and {max} seconds.");

        var template = requestBuilder.Build(request.Request);
        await guardrails.ValidateTargetAsync(template.Uri, request.AcknowledgeExternalTarget, ct);

        var settings = new HttpClientSettings
        {
            HttpVersion = request.HttpVersion,
            FollowRedirects = request.FollowRedirects,
            IgnoreTlsErrors = request.IgnoreTlsErrors,
            Timeout = TimeSpan.FromSeconds(request.TimeoutSeconds)
        };

        return await previews.SendOnceAsync(template, request.Request.Auth, settings, ct);
    }
}
