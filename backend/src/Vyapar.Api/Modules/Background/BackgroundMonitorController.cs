using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Application.Common.Models;

namespace Vyapar.Api.Modules.Background;

/// <summary>Background work of the current shop (<c>background_jobs.view</c>; retry needs <c>background_jobs.manage</c>).</summary>
[ApiController, Authorize, Route("api/v1/background")]
public sealed class BackgroundMonitorController(BackgroundMonitorService monitor) : ControllerBase
{
    [HttpGet("summary")]
    public async Task<ActionResult<BackgroundSummaryResponse>> Summary(CancellationToken ct) => Ok(await monitor.SummaryAsync(ct));

    [HttpGet("events")]
    public async Task<ActionResult<PagedResult<BackgroundEventResponse>>> Events(
        [FromQuery] string? status, [FromQuery] string? eventType, [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default) =>
        Ok(await monitor.EventsAsync(status, eventType, page, pageSize, ct));

    [HttpPost("events/{outboxMessageId:guid}/retry")]
    public async Task<ActionResult<BackgroundEventResponse>> Retry(Guid outboxMessageId, CancellationToken ct) => Ok(await monitor.RetryAsync(outboxMessageId, ct));
}

/// <summary>Platform operators only (<c>system.monitor</c>): workers, queue totals and scheduled job history.</summary>
[ApiController, Authorize, Route("api/v1/system/background")]
public sealed class SystemBackgroundController(BackgroundMonitorService monitor) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<SystemBackgroundResponse>> Get(CancellationToken ct) => Ok(await monitor.SystemAsync(ct));
}
