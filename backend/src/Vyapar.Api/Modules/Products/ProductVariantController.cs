using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Products.DTOs;

namespace Vyapar.Api.Modules.Products;

[ApiController, Authorize, Route("api/v1")]
public sealed class ProductVariantController(ProductVariantService variants) : ControllerBase
{
    [HttpGet("products/{productId:guid}/variants")]
    public async Task<ActionResult<IReadOnlyList<ProductVariantResponse>>> List(Guid productId, [FromQuery] bool includeInactive = false, CancellationToken ct = default) =>
        Ok(await variants.ListAsync(productId, includeInactive, ct));

    /// <summary>The product's attributes left open for variants, with their values (for variant forms).</summary>
    [HttpGet("products/{productId:guid}/variant-attributes")]
    public async Task<ActionResult<IReadOnlyList<VariantAttributeDefinition>>> VariantAttributes(Guid productId, CancellationToken ct) =>
        Ok(await variants.ListVariantAttributesAsync(productId, ct));

    [HttpGet("product-variants/{variantId:guid}")]
    public async Task<ActionResult<ProductVariantResponse>> Get(Guid variantId, CancellationToken ct) => Ok(await variants.GetAsync(variantId, ct));

    [HttpPost("products/{productId:guid}/variants")]
    public async Task<ActionResult<ProductVariantResponse>> Create(Guid productId, CreateProductVariantRequest request, CancellationToken ct)
    {
        var variant = await variants.CreateAsync(productId, request, ct);
        return CreatedAtAction(nameof(Get), new { variantId = variant.ProductVariantId }, variant);
    }

    [HttpPut("product-variants/{variantId:guid}")]
    public async Task<ActionResult<ProductVariantResponse>> Update(Guid variantId, UpdateProductVariantRequest request, CancellationToken ct) =>
        Ok(await variants.UpdateAsync(variantId, request, ct));

    /// <summary>Deactivating also deactivates the variant's SKUs.</summary>
    [HttpPut("product-variants/{variantId:guid}/activation")]
    public async Task<ActionResult<VariantActivationResponse>> SetActivation(Guid variantId, SetActivationRequest request, CancellationToken ct) =>
        Ok(await variants.SetActivationAsync(variantId, request.IsActive, ct));
}
