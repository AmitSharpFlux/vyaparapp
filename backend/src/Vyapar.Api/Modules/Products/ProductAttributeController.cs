using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Products.DTOs;

namespace Vyapar.Api.Modules.Products;

[ApiController, Authorize, Route("api/v1/product-attributes")]
public sealed class ProductAttributeController(ProductAttributeService attributes) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ProductAttributeResponse>>> List([FromQuery] bool includeInactive = false, CancellationToken ct = default) =>
        Ok(await attributes.ListAsync(includeInactive, ct));

    [HttpGet("{attributeId:guid}")]
    public async Task<ActionResult<ProductAttributeResponse>> Get(Guid attributeId, CancellationToken ct) => Ok(await attributes.GetAsync(attributeId, ct));

    [HttpPost]
    public async Task<ActionResult<ProductAttributeResponse>> Create(CreateProductAttributeRequest request, CancellationToken ct)
    {
        var attribute = await attributes.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { attributeId = attribute.ProductAttributeId }, attribute);
    }

    [HttpPut("{attributeId:guid}")]
    public async Task<ActionResult<ProductAttributeResponse>> Update(Guid attributeId, UpdateProductAttributeRequest request, CancellationToken ct) =>
        Ok(await attributes.UpdateAsync(attributeId, request, ct));

    [HttpPut("{attributeId:guid}/activation")]
    public async Task<ActionResult<ProductAttributeResponse>> SetActivation(Guid attributeId, SetActivationRequest request, CancellationToken ct) =>
        Ok(await attributes.SetActivationAsync(attributeId, request.IsActive, ct));

    /// <summary>Deletes an unused attribute; 409 <c>attribute_in_use</c> when products use it.</summary>
    [HttpDelete("{attributeId:guid}")]
    public async Task<IActionResult> Delete(Guid attributeId, CancellationToken ct)
    {
        await attributes.DeleteAsync(attributeId, ct);
        return NoContent();
    }

    [HttpPost("{attributeId:guid}/values")]
    public async Task<ActionResult<ProductAttributeResponse>> AddValue(Guid attributeId, ProductAttributeValueRequest request, CancellationToken ct) =>
        Ok(await attributes.AddValueAsync(attributeId, request, ct));

    [HttpPut("{attributeId:guid}/values/{valueId:guid}")]
    public async Task<ActionResult<ProductAttributeResponse>> UpdateValue(Guid attributeId, Guid valueId, ProductAttributeValueRequest request, CancellationToken ct) =>
        Ok(await attributes.UpdateValueAsync(attributeId, valueId, request, ct));

    /// <summary>Deletes an unused value; 409 <c>attribute_value_in_use</c> when products use it.</summary>
    [HttpDelete("{attributeId:guid}/values/{valueId:guid}")]
    public async Task<ActionResult<ProductAttributeResponse>> DeleteValue(Guid attributeId, Guid valueId, CancellationToken ct) =>
        Ok(await attributes.DeleteValueAsync(attributeId, valueId, ct));
}
