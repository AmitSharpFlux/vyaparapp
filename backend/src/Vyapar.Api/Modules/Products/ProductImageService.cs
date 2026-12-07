using System.Globalization;
using Microsoft.Extensions.Options;
using Vyapar.Api.Configuration;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Files;
using Vyapar.Api.Modules.Products.DTOs;
using Vyapar.Application.Storage;

namespace Vyapar.Api.Modules.Products;

/// <summary>
/// Product and category images through <see cref="IFileStorageService"/>; PostgreSQL stores only the storage key.
/// Every upload gets a new key, so replaced images are never served stale from caches.
/// </summary>
public sealed class ProductImageService(
    ProductService products,
    ProductCategoryService categories,
    IFileStorageService storage,
    PermissionGuard guard,
    IOptions<ProductCatalogueOptions> options)
{
    public async Task<ProductResponse> UploadProductImageAsync(Guid productId, string fileName, long length, Stream content, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductImagesManage, cancellationToken);
        var product = await products.FindAsync(productId, cancellationToken);
        var image = await ImageUploadValidator.ValidateAsync(fileName, length, content, options.Value.MaxImageBytes, "image", cancellationToken);
        var key = string.Create(CultureInfo.InvariantCulture, $"tenants/{product.TenantId:N}/products/{product.ProductId:N}/image-{Guid.CreateVersion7():N}{image.Extension}");
        var previous = product.ImageStorageKey;
        await storage.SaveAsync(key, content, image.ContentType, cancellationToken);
        product.ImageStorageKey = key;
        product.UpdatedAt = DateTimeOffset.UtcNow;
        await SaveOrDiscardAsync(products.SaveAsync, key, cancellationToken);
        await DeleteIfAnyAsync(previous, cancellationToken);
        return await products.ResponseAsync(product, cancellationToken);
    }

    public async Task<ProductResponse> RemoveProductImageAsync(Guid productId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductImagesManage, cancellationToken);
        var product = await products.FindAsync(productId, cancellationToken);
        var previous = product.ImageStorageKey;
        if (previous is not null)
        {
            product.ImageStorageKey = null;
            product.UpdatedAt = DateTimeOffset.UtcNow;
            await products.SaveAsync(cancellationToken);
            await storage.DeleteAsync(previous, cancellationToken);
        }

        return await products.ResponseAsync(product, cancellationToken);
    }

    public async Task<ProductCategoryResponse> UploadCategoryImageAsync(Guid categoryId, string fileName, long length, Stream content, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductCategoriesManage, cancellationToken);
        var category = await categories.FindAsync(categoryId, cancellationToken);
        var image = await ImageUploadValidator.ValidateAsync(fileName, length, content, options.Value.MaxImageBytes, "image", cancellationToken);
        var key = string.Create(CultureInfo.InvariantCulture, $"tenants/{category.TenantId:N}/product-categories/{category.ProductCategoryId:N}/image-{Guid.CreateVersion7():N}{image.Extension}");
        var previous = category.ImageStorageKey;
        await storage.SaveAsync(key, content, image.ContentType, cancellationToken);
        category.ImageStorageKey = key;
        category.UpdatedAt = DateTimeOffset.UtcNow;
        await SaveOrDiscardAsync(categories.SaveAsync, key, cancellationToken);
        await DeleteIfAnyAsync(previous, cancellationToken);
        return await categories.ResponseAsync(categoryId, cancellationToken);
    }

    public async Task<ProductCategoryResponse> RemoveCategoryImageAsync(Guid categoryId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductCategoriesManage, cancellationToken);
        var category = await categories.FindAsync(categoryId, cancellationToken);
        var previous = category.ImageStorageKey;
        if (previous is not null)
        {
            category.ImageStorageKey = null;
            category.UpdatedAt = DateTimeOffset.UtcNow;
            await categories.SaveAsync(cancellationToken);
            await storage.DeleteAsync(previous, cancellationToken);
        }

        return await categories.ResponseAsync(categoryId, cancellationToken);
    }

    /// <summary>If the database update fails, the just-written file is removed so no orphan is left.</summary>
    private async Task SaveOrDiscardAsync(Func<CancellationToken, Task> save, string newKey, CancellationToken cancellationToken)
    {
        try
        {
            await save(cancellationToken);
        }
        catch
        {
            await storage.DeleteAsync(newKey, CancellationToken.None);
            throw;
        }
    }

    private Task DeleteIfAnyAsync(string? key, CancellationToken cancellationToken) =>
        key is null ? Task.CompletedTask : storage.DeleteAsync(key, cancellationToken);
}
