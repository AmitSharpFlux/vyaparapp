using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Files;
using Vyapar.Api.Modules.Pricing.DTOs;
using Vyapar.Application.Common.Exceptions;

namespace Vyapar.Api.Modules.Pricing;

/// <summary>Price lists of the active shop, their SKU prices, bulk updates and import/export.</summary>
[ApiController, Authorize, Route("api/v1/price-lists")]
public sealed class PriceListController(
    PriceListService priceLists,
    PriceListItemService items,
    BulkPriceUpdateService bulk,
    PriceImportService import) : ControllerBase
{
    private const long ImportRequestLimit = 6 * 1024 * 1024;

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PriceListResponse>>> List([FromQuery] PriceListQuery query, CancellationToken ct) => Ok(await priceLists.ListAsync(query, ct));

    [HttpGet("{priceListId:guid}")]
    public async Task<ActionResult<PriceListResponse>> Get(Guid priceListId, CancellationToken ct) => Ok(await priceLists.GetAsync(priceListId, ct));

    [HttpPost]
    public async Task<ActionResult<PriceListResponse>> Create(CreatePriceListRequest request, CancellationToken ct)
    {
        var list = await priceLists.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { priceListId = list.PriceListId }, list);
    }

    [HttpPut("{priceListId:guid}")]
    public async Task<ActionResult<PriceListResponse>> Update(Guid priceListId, UpdatePriceListRequest request, CancellationToken ct) =>
        Ok(await priceLists.UpdateAsync(priceListId, request, ct));

    [HttpPut("{priceListId:guid}/activation")]
    public async Task<ActionResult<PriceListResponse>> SetActivation(Guid priceListId, SetActivationRequest request, CancellationToken ct) =>
        Ok(await priceLists.SetActivationAsync(priceListId, request.IsActive, ct));

    /// <summary>Makes the list the shop's default; overlapping default lists stop being default and are listed.</summary>
    [HttpPut("{priceListId:guid}/default")]
    public async Task<ActionResult<SetDefaultPriceListResponse>> SetDefault(Guid priceListId, CancellationToken ct) => Ok(await priceLists.SetDefaultAsync(priceListId, ct));

    [HttpPost("{priceListId:guid}/copy")]
    public async Task<ActionResult<CopyPriceListResponse>> Copy(Guid priceListId, CopyPriceListRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await priceLists.CopyAsync(priceListId, request, ct));

    /// <summary>SKUs with their current and scheduled prices; filter by search, category, product and priced/unpriced.</summary>
    [HttpGet("{priceListId:guid}/items")]
    public async Task<ActionResult<SkuPricesPage>> Items(Guid priceListId, [FromQuery] SkuPriceQuery query, CancellationToken ct) => Ok(await items.SearchAsync(priceListId, query, ct));

    /// <summary>Sets one SKU's price (now or scheduled). A reason is required when changing an existing price.</summary>
    [HttpPut("{priceListId:guid}/items")]
    public async Task<ActionResult<SkuPriceChangeResponse>> SetPrice(Guid priceListId, UpdateSkuPriceRequest request, CancellationToken ct) =>
        Ok(await items.SetPriceAsync(priceListId, request, ct));

    [HttpPost("{priceListId:guid}/items/{productSkuId:guid}/remove")]
    public async Task<ActionResult<SkuPriceRow>> RemovePrice(Guid priceListId, Guid productSkuId, RemoveSkuPriceRequest request, CancellationToken ct) =>
        Ok(await items.RemovePriceAsync(priceListId, productSkuId, request, ct));

    /// <summary>Shows affected SKUs with old and new prices, and a token to confirm them.</summary>
    [HttpPost("{priceListId:guid}/bulk-updates/preview")]
    public async Task<ActionResult<BulkPricePreviewResponse>> PreviewBulk(Guid priceListId, BulkPriceUpdateRequest request, CancellationToken ct) =>
        Ok(await bulk.PreviewAsync(priceListId, request, ct));

    /// <summary>Applies a previewed bulk change; 409 <c>preview_outdated</c> if prices changed since the preview.</summary>
    [HttpPost("{priceListId:guid}/bulk-updates/apply")]
    public async Task<ActionResult<BulkPriceApplyResponse>> ApplyBulk(Guid priceListId, BulkPriceUpdateRequest request, CancellationToken ct) =>
        Ok(await bulk.ApplyAsync(priceListId, request, ct));

    [HttpGet("import/template")]
    public async Task<IActionResult> Template([FromQuery] string format = "xlsx", CancellationToken ct = default)
    {
        var file = await import.TemplateAsync(TabularUpload.ParseFormat(format), ct);
        return File(file.Content, file.ContentType, file.FileName);
    }

    /// <summary>Validates and previews (<c>commit=false</c>) or imports (<c>commit=true</c>, needs <c>reason</c>) a CSV/XLSX file.</summary>
    [HttpPost("{priceListId:guid}/import"), RequestSizeLimit(ImportRequestLimit), RequestFormLimits(MultipartBodyLengthLimit = ImportRequestLimit)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<PriceImportResponse>> Import(Guid priceListId, IFormFile? file, [FromQuery] bool commit = false, [FromQuery] string? reason = null, CancellationToken ct = default)
    {
        if (file is null)
        {
            throw new RequestValidationException("file", "Select a CSV or Excel file to import.");
        }

        await using var content = file.OpenReadStream();
        return Ok(await import.ImportAsync(priceListId, file.FileName, file.Length, content, commit, reason, ct));
    }

    [HttpGet("{priceListId:guid}/export")]
    public async Task<IActionResult> Export(Guid priceListId, [FromQuery] string format = "xlsx", [FromQuery] bool includeUnpriced = false, [FromQuery] DateOnly? asOf = null, CancellationToken ct = default)
    {
        var file = await import.ExportAsync(priceListId, TabularUpload.ParseFormat(format), includeUnpriced, asOf, ct);
        return File(file.Content, file.ContentType, file.FileName);
    }
}
