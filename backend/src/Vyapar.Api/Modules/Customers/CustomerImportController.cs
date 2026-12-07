using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Customers.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Spreadsheets;

namespace Vyapar.Api.Modules.Customers;

[ApiController, Authorize, Route("api/v1/customers")]
public sealed class CustomerImportController(CustomerImportService importer) : ControllerBase
{
    private const long ImportRequestLimit = 6 * 1024 * 1024;

    /// <summary>Downloads an empty import template (<c>format=csv</c> or <c>xlsx</c>).</summary>
    [HttpGet("import/template")]
    public async Task<IActionResult> Template([FromQuery] string format = "xlsx", CancellationToken ct = default)
    {
        var file = await importer.GetTemplateAsync(ParseFormat(format), ct);
        return File(file.Content, file.ContentType, file.FileName);
    }

    /// <summary>
    /// Validates (<c>commit=false</c>, default) or imports (<c>commit=true</c>) a CSV/XLSX file.
    /// <c>duplicateHandling=skip</c> (default) leaves out possible duplicates; <c>import</c> imports them after review.
    /// </summary>
    [HttpPost("import"), RequestSizeLimit(ImportRequestLimit), RequestFormLimits(MultipartBodyLengthLimit = ImportRequestLimit)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<CustomerImportResponse>> Import(IFormFile? file, [FromQuery] bool commit = false, [FromQuery] string duplicateHandling = "skip", CancellationToken ct = default)
    {
        if (file is null)
        {
            throw new RequestValidationException("file", "Select a CSV or Excel file to import.");
        }

        var handling = duplicateHandling.ToUpperInvariant() switch
        {
            "SKIP" => DuplicateHandling.Skip,
            "IMPORT" => DuplicateHandling.Import,
            _ => throw new RequestValidationException("duplicateHandling", "Use skip or import."),
        };
        await using var content = file.OpenReadStream();
        return Ok(await importer.ImportAsync(file.FileName, file.Length, content, commit, handling, ct));
    }

    /// <summary>Exports customers matching the same filters as the list (<c>format=csv</c> or <c>xlsx</c>).</summary>
    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] CustomerSearchRequest request, [FromQuery] string format = "xlsx", CancellationToken ct = default)
    {
        var file = await importer.ExportAsync(request, ParseFormat(format), ct);
        return File(file.Content, file.ContentType, file.FileName);
    }

    private static TabularFileFormat ParseFormat(string format) => format.ToUpperInvariant() switch
    {
        "CSV" => TabularFileFormat.Csv,
        "XLSX" => TabularFileFormat.Xlsx,
        _ => throw new RequestValidationException("format", "Use csv or xlsx."),
    };
}
