using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Products.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Models;

namespace Vyapar.Api.Modules.Products;

[ApiController, Authorize, Route("api/v1/products")]
public sealed class ProductController(ProductService products, ProductImageService images) : ControllerBase
{
    private const long ImageRequestLimit = 3 * 1024 * 1024;

    /// <summary>Paginated list. Search by name, code or barcode; filter by category (with subcategories by default) and status.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<ProductListItemResponse>>> Search([FromQuery] ProductSearchRequest request, CancellationToken ct) =>
        Ok(await products.SearchAsync(request, ct));

    [HttpGet("{productId:guid}")]
    public async Task<ActionResult<ProductResponse>> Get(Guid productId, CancellationToken ct) => Ok(await products.GetAsync(productId, ct));

    [HttpPost]
    public async Task<ActionResult<ProductResponse>> Create(CreateProductRequest request, CancellationToken ct)
    {
        var product = await products.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { productId = product.ProductId }, product);
    }

    [HttpPut("{productId:guid}")]
    public async Task<ActionResult<ProductResponse>> Update(Guid productId, UpdateProductRequest request, CancellationToken ct) =>
        Ok(await products.UpdateAsync(productId, request, ct));

    [HttpPut("{productId:guid}/activation")]
    public async Task<ActionResult<ProductResponse>> SetActivation(Guid productId, SetActivationRequest request, CancellationToken ct) =>
        Ok(await products.SetActivationAsync(productId, request.IsActive, ct));

    [HttpGet("{productId:guid}/attributes")]
    public async Task<ActionResult<IReadOnlyList<ProductAttributeAssignmentResponse>>> GetAttributes(Guid productId, CancellationToken ct) =>
        Ok(await products.GetAttributesAsync(productId, ct));

    /// <summary>Replaces the product's attributes with the given set.</summary>
    [HttpPut("{productId:guid}/attributes")]
    public async Task<ActionResult<IReadOnlyList<ProductAttributeAssignmentResponse>>> SetAttributes(Guid productId, SetProductAttributesRequest request, CancellationToken ct) =>
        Ok(await products.SetAttributesAsync(productId, request, ct));

    /// <summary>Uploads or replaces the product image (PNG, JPEG or WebP, checked by content).</summary>
    [HttpPost("{productId:guid}/image"), RequestSizeLimit(ImageRequestLimit), RequestFormLimits(MultipartBodyLengthLimit = ImageRequestLimit)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<ProductResponse>> UploadImage(Guid productId, IFormFile? file, CancellationToken ct)
    {
        if (file is null)
        {
            throw new RequestValidationException("file", "Select an image to upload.");
        }

        await using var content = file.OpenReadStream();
        return Ok(await images.UploadProductImageAsync(productId, file.FileName, file.Length, content, ct));
    }

    [HttpDelete("{productId:guid}/image")]
    public async Task<ActionResult<ProductResponse>> RemoveImage(Guid productId, CancellationToken ct) => Ok(await images.RemoveProductImageAsync(productId, ct));
}
