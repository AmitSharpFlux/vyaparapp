using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Application.Common.Models;
using Vyapar.Application.Reports;

namespace Vyapar.Api.Modules.Reports;

[ApiController, Authorize, Route("api/v1/dashboard")]
public sealed class DashboardController(ReportService reports) : ControllerBase
{
    /// <summary>Dashboard figures for a date preset or custom range. Sections the caller may not see are null.</summary>
    [HttpGet]
    public async Task<ActionResult<DashboardResponse>> Get([FromQuery] DashboardRequest request, CancellationToken ct) =>
        Ok(await reports.DashboardAsync(request, ct));
}

[ApiController, Authorize, Route("api/v1/reports")]
public sealed class ReportsController(ReportService reports) : ControllerBase
{
    /// <summary>The reports the caller may open for the shop (inventory reports only when inventory is enabled).</summary>
    [HttpGet]
    public async Task<ActionResult<ReportCatalogueResponse>> Catalogue([FromQuery] Guid? shopId, CancellationToken ct) =>
        Ok(await reports.CatalogueAsync(shopId, ct));

    [HttpGet("exports")]
    public async Task<ActionResult<PagedResult<ReportExportResponse>>> Exports(
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Ok(await reports.ListExportsAsync(page, pageSize, ct));

    [HttpGet("exports/{reportExportId:guid}")]
    public async Task<ActionResult<ReportExportResponse>> Export(Guid reportExportId, CancellationToken ct) =>
        Ok(await reports.GetExportAsync(reportExportId, ct));

    [HttpGet("exports/{reportExportId:guid}/download")]
    public async Task<IActionResult> Download(Guid reportExportId, CancellationToken ct)
    {
        var (content, contentType, fileName) = await reports.DownloadAsync(reportExportId, ct);
        return File(content, contentType, fileName);
    }

    /// <summary>One page of a report with totals over all matching rows.</summary>
    [HttpGet("{key}")]
    public async Task<ActionResult<ReportTable>> Run(string key, [FromQuery] ReportRequest request, CancellationToken ct) =>
        Ok(await reports.RunAsync(key, request, ct));

    /// <summary>
    /// The whole report (all pages) as CSV, Excel or PDF. Small exports return the file; larger ones are queued and
    /// answer 202 with the export to poll and download.
    /// </summary>
    [HttpGet("{key}/export")]
    public async Task<IActionResult> ExportReport(string key, [FromQuery] ReportRequest request, CancellationToken ct)
    {
        var outcome = await reports.ExportAsync(key, request, ct);
        if (outcome.Queued is { } queued)
            return AcceptedAtAction(nameof(Export), new { reportExportId = queued.ReportExportId }, queued);
        return File(outcome.Content!, outcome.ContentType!, outcome.FileName);
    }
}
