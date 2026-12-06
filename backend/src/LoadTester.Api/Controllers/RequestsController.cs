using LoadTester.Api.Models;
using LoadTester.Api.Orchestrators;
using Microsoft.AspNetCore.Mvc;

namespace LoadTester.Api.Controllers;

[ApiController]
[Route("api/requests")]
[Produces("application/json")]
public sealed class RequestsController(IPreviewOrchestrator orchestrator) : ControllerBase
{
    /// <summary>Sends the request once and returns the full response, to check a config before load testing.</summary>
    /// <remarks>Transport errors (timeout, connection refused, ...) come back as 200 with <c>error</c> set.</remarks>
    [HttpPost("preview")]
    [ProducesResponseType<PreviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Preview([FromBody] PreviewRequest request, CancellationToken ct) =>
        Ok(await orchestrator.SendOnceAsync(request, ct));
}
