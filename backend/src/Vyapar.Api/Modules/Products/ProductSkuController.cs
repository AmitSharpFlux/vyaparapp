using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Products.DTOs;
using Vyapar.Application.Common.Models;

namespace Vyapar.Api.Modules.Products;

[ApiController, Authorize, Route("api/v1")]
public sealed class ProductSkuController(ProductSkuService skus, ProductSelectionService selection) : ControllerBase
{
    /// <summary>Paged SKU search by code (contains) or barcode (exact), with product, variant and status filters.</summary>
    [HttpGet("product-skus")]
    public async Task<ActionResult<PagedResult<ProductSkuResponse>>> Search([FromQuery] ProductSkuSearchRequest request, CancellationToken ct) =>
        Ok(await skus.SearchAsync(request, ct));

    /// <summary>Exact SKU code or barcode, e.g. from a scanner.</summary>
    [HttpGet("product-skus/lookup")]
    public async Task<ActionResult<ProductSkuResponse>> Lookup([FromQuery] string code, CancellationToken ct) => Ok(await skus.LookupAsync(code, ct));

    /// <summary>
    /// Candidate SKUs for a free-text request ("rice", "basmati 5kg"), grouped by product and variant. Only an exact
    /// code or barcode is auto-selected; everything else must be confirmed by the user.
    /// </summary>
    [HttpGet("product-skus/match")]
    public async Task<ActionResult<SkuMatchResponse>> Match([FromQuery] string query, [FromQuery] bool includeInactive = false, CancellationToken ct = default) =>
        Ok(await selection.MatchAsync(query, includeInactive, ct));

    [HttpGet("product-skus/{skuId:guid}")]
    public async Task<ActionResult<ProductSkuResponse>> Get(Guid skuId, CancellationToken ct) => Ok(await skus.GetAsync(skuId, ct));

    [HttpGet("products/{productId:guid}/skus")]
    public async Task<ActionResult<IReadOnlyList<ProductSkuResponse>>> ListForProduct(Guid productId, CancellationToken ct) => Ok(await skus.ListForProductAsync(productId, ct));

    [HttpPost("products/{productId:guid}/skus")]
    public async Task<ActionResult<ProductSkuResponse>> Create(Guid productId, CreateProductSkuRequest request, CancellationToken ct)
    {
        var sku = await skus.CreateAsync(productId, request, ct);
        return CreatedAtAction(nameof(Get), new { skuId = sku.ProductSkuId }, sku);
    }

    /// <summary>Creates several SKUs (e.g. every variant × packaging); nothing is saved unless all are valid.</summary>
    [HttpPost("products/{productId:guid}/skus/bulk")]
    public async Task<ActionResult<IReadOnlyList<ProductSkuResponse>>> BulkCreate(Guid productId, BulkCreateProductSkusRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await skus.BulkCreateAsync(productId, request, ct));

    /// <summary>Suggests an unused SKU code for a variant and packaging.</summary>
    [HttpPost("products/{productId:guid}/skus/generate-code")]
    public async Task<ActionResult<GeneratedSkuCodeResponse>> GenerateCode(Guid productId, GenerateSkuCodeRequest request, CancellationToken ct) =>
        Ok(await skus.GenerateCodeAsync(productId, request, ct));

    [HttpPut("product-skus/{skuId:guid}")]
    public async Task<ActionResult<ProductSkuResponse>> Update(Guid skuId, UpdateProductSkuRequest request, CancellationToken ct) => Ok(await skus.UpdateAsync(skuId, request, ct));

    [HttpPut("product-skus/{skuId:guid}/activation")]
    public async Task<ActionResult<ProductSkuResponse>> SetActivation(Guid skuId, SetActivationRequest request, CancellationToken ct) =>
        Ok(await skus.SetActivationAsync(skuId, request.IsActive, ct));

    /// <summary>Checks an order quantity against the SKU's packaging rules and converts it to the base unit.</summary>
    [HttpPost("product-skus/{skuId:guid}/quantity-check")]
    public async Task<ActionResult<QuantityCheckResponse>> CheckQuantity(Guid skuId, QuantityCheckRequest request, CancellationToken ct) =>
        Ok(await skus.CheckQuantityAsync(skuId, request.Quantity, ct));
}
