using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Products.DTOs;

namespace Vyapar.Api.Modules.Products;

[ApiController, Authorize, Route("api/v1")]
public sealed class ProductPackagingController(ProductPackagingService packaging) : ControllerBase
{
    [HttpGet("products/{productId:guid}/packaging")]
    public async Task<ActionResult<IReadOnlyList<ProductPackagingResponse>>> List(Guid productId, CancellationToken ct) => Ok(await packaging.ListAsync(productId, ct));

    [HttpGet("product-packaging/{packagingOptionId:guid}")]
    public async Task<ActionResult<ProductPackagingResponse>> Get(Guid packagingOptionId, CancellationToken ct) => Ok(await packaging.GetAsync(packagingOptionId, ct));

    [HttpPost("products/{productId:guid}/packaging")]
    public async Task<ActionResult<ProductPackagingResponse>> Create(Guid productId, ProductPackagingRequest request, CancellationToken ct)
    {
        var option = await packaging.CreateAsync(productId, request, ct);
        return CreatedAtAction(nameof(Get), new { packagingOptionId = option.ProductPackagingOptionId }, option);
    }

    /// <summary>Contents are locked once SKUs or other packs use the option (409 <c>packaging_in_use</c>).</summary>
    [HttpPut("product-packaging/{packagingOptionId:guid}")]
    public async Task<ActionResult<ProductPackagingResponse>> Update(Guid packagingOptionId, ProductPackagingRequest request, CancellationToken ct) =>
        Ok(await packaging.UpdateAsync(packagingOptionId, request, ct));

    [HttpPut("product-packaging/{packagingOptionId:guid}/activation")]
    public async Task<ActionResult<ProductPackagingResponse>> SetActivation(Guid packagingOptionId, SetActivationRequest request, CancellationToken ct) =>
        Ok(await packaging.SetActivationAsync(packagingOptionId, request.IsActive, ct));

    [HttpDelete("product-packaging/{packagingOptionId:guid}")]
    public async Task<IActionResult> Delete(Guid packagingOptionId, CancellationToken ct)
    {
        await packaging.DeleteAsync(packagingOptionId, ct);
        return NoContent();
    }
}
