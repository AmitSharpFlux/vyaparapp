using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Products.DTOs;
using Vyapar.Application.Common.Exceptions;

namespace Vyapar.Api.Modules.Products;

[ApiController, Authorize, Route("api/v1/product-categories")]
public sealed class ProductCategoryController(ProductCategoryService categories, ProductImageService images) : ControllerBase
{
    private const long ImageRequestLimit = 3 * 1024 * 1024;

    /// <summary>Flat list in tree order, with search and filters. Each item includes its level and path.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ProductCategoryResponse>>> Search([FromQuery] ProductCategorySearchRequest request, CancellationToken ct) =>
        Ok(await categories.SearchAsync(request, ct));

    /// <summary>The whole hierarchy with product counts (own and including subcategories).</summary>
    [HttpGet("tree")]
    public async Task<ActionResult<IReadOnlyList<ProductCategoryTreeNode>>> Tree([FromQuery] bool includeInactive = false, CancellationToken ct = default) =>
        Ok(await categories.GetTreeAsync(includeInactive, ct));

    [HttpGet("{categoryId:guid}")]
    public async Task<ActionResult<ProductCategoryResponse>> Get(Guid categoryId, CancellationToken ct) => Ok(await categories.GetAsync(categoryId, ct));

    [HttpPost]
    public async Task<ActionResult<ProductCategoryResponse>> Create(CreateProductCategoryRequest request, CancellationToken ct)
    {
        var category = await categories.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { categoryId = category.ProductCategoryId }, category);
    }

    [HttpPut("{categoryId:guid}")]
    public async Task<ActionResult<ProductCategoryResponse>> Update(Guid categoryId, UpdateProductCategoryRequest request, CancellationToken ct) =>
        Ok(await categories.UpdateAsync(categoryId, request, ct));

    /// <summary>Deactivating also deactivates all subcategories. Reactivating needs an active parent.</summary>
    [HttpPut("{categoryId:guid}/activation")]
    public async Task<ActionResult<CategoryActivationResponse>> SetActivation(Guid categoryId, SetActivationRequest request, CancellationToken ct) =>
        Ok(await categories.SetActivationAsync(categoryId, request.IsActive, ct));

    /// <summary>Deletes an unused category; 409 <c>category_in_use</c> when it has subcategories or products.</summary>
    [HttpDelete("{categoryId:guid}")]
    public async Task<IActionResult> Delete(Guid categoryId, CancellationToken ct)
    {
        await categories.DeleteAsync(categoryId, ct);
        return NoContent();
    }

    [HttpPost("{categoryId:guid}/image"), RequestSizeLimit(ImageRequestLimit), RequestFormLimits(MultipartBodyLengthLimit = ImageRequestLimit)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<ProductCategoryResponse>> UploadImage(Guid categoryId, IFormFile? file, CancellationToken ct)
    {
        if (file is null)
        {
            throw new RequestValidationException("file", "Select an image to upload.");
        }

        await using var content = file.OpenReadStream();
        return Ok(await images.UploadCategoryImageAsync(categoryId, file.FileName, file.Length, content, ct));
    }

    [HttpDelete("{categoryId:guid}/image")]
    public async Task<ActionResult<ProductCategoryResponse>> RemoveImage(Guid categoryId, CancellationToken ct) =>
        Ok(await images.RemoveCategoryImageAsync(categoryId, ct));
}
