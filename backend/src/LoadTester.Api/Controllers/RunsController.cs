using LoadTester.Api.Models;
using LoadTester.Api.Orchestrators;
using Microsoft.AspNetCore.Mvc;

namespace LoadTester.Api.Controllers;

/// <summary>Start, watch, stop, and report on load test runs.</summary>
[ApiController]
[Route("api/runs")]
[Produces("application/json")]
public sealed class RunsController(ILoadTestOrchestrator orchestrator, IReportOrchestrator reports) : ControllerBase
{
    /// <summary>Starts a load test. Only one run can be active at a time.</summary>
    /// <remarks>
    /// The run continues in the background. Poll <c>GET /api/runs/{id}</c> or subscribe
    /// to the SignalR hub at <c>/hubs/runs</c> for live metrics.
    /// </remarks>
    [HttpPost]
    [ProducesResponseType<RunDetails>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Start([FromBody] StartRunRequest request, CancellationToken ct)
    {
        var run = await orchestrator.StartAsync(request, ct);
        return AcceptedAtAction(nameof(Get), new { id = run.Id }, run);
    }

    /// <summary>Lists runs held in memory, newest first.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<RunListItem>>(StatusCodes.Status200OK)]
    public IActionResult List() => Ok(orchestrator.List());

    /// <summary>The currently active run, or 204 if none.</summary>
    [HttpGet("active")]
    [ProducesResponseType<RunDetails>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public IActionResult Active() => orchestrator.GetActive() is { } run ? Ok(run) : NoContent();

    /// <summary>Run status, config (secrets masked) and totals so far.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<RunDetails>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public IActionResult Get(Guid id) => Ok(orchestrator.Get(id));

    /// <summary>Per-second metrics. Pass <c>fromSecond</c> to fetch only new snapshots.</summary>
    [HttpGet("{id:guid}/timeseries")]
    [ProducesResponseType<IReadOnlyList<MetricsSnapshot>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public IActionResult Timeseries(Guid id, [FromQuery] int fromSecond = 1) => Ok(orchestrator.GetTimeseries(id, fromSecond));

    /// <summary>Stops a run gracefully: no new requests are sent and in-flight ones finish.</summary>
    [HttpPost("{id:guid}/stop")]
    [ProducesResponseType<RunDetails>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public IActionResult Stop(Guid id) => Accepted(orchestrator.Stop(id));

    /// <summary>Downloads the report for a finished run.</summary>
    /// <param name="id">Run id.</param>
    /// <param name="format">html (default, self-contained with charts), json (everything), or csv (per-second time series).</param>
    [HttpGet("{id:guid}/report")]
    [Produces("text/html", "application/json", "text/csv")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public IActionResult Report(Guid id, [FromQuery] ReportFormat format = ReportFormat.Html)
    {
        var file = reports.GetReport(id, format);
        return File(file.Content, file.ContentType, file.FileName);
    }
}
