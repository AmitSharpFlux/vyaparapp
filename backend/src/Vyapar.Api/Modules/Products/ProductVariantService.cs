using System.Text.RegularExpressions;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Products.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Products;
using Vyapar.Domain.Entities.Products;
using static Vyapar.Api.Modules.Products.ProductCategoryService;

namespace Vyapar.Api.Modules.Products;

/// <summary>
/// Variants of a product (Rice › Basmati, Kolam…). A variant sets values only for the product's open attributes,
/// those assigned in Prompt 07 without a product-level value, and two variants cannot share the same values.
/// </summary>
public sealed partial class ProductVariantService(
    IProductVariantRepository variants,
    IProductAttributeRepository attributes,
    IProductSkuRepository skus,
    ProductService products,
    PermissionGuard guard)
{
    public async Task<IReadOnlyList<ProductVariantResponse>> ListAsync(Guid productId, bool includeInactive, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductVariantsView, cancellationToken);
        await products.FindAsync(productId, cancellationToken);
        return (await variants.ListAsync(productId, includeInactive, cancellationToken)).Select(Map).ToList();
    }

    public async Task<ProductVariantResponse> GetAsync(Guid variantId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductVariantsView, cancellationToken);
        return Map(await FindAsync(variantId, cancellationToken));
    }

    /// <summary>The product's open attributes with their values, for building variant forms.</summary>
    public async Task<IReadOnlyList<VariantAttributeDefinition>> ListVariantAttributesAsync(Guid productId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductVariantsView, cancellationToken);
        var product = await products.FindAsync(productId, cancellationToken);
        var open = OpenAttributeIds(product);
        var definitions = await attributes.GetManyAsync(open.ToList(), cancellationToken);
        return definitions
            .OrderBy(a => a.DisplayOrder).ThenBy(a => a.AttributeName, StringComparer.OrdinalIgnoreCase)
            .Select(a => new VariantAttributeDefinition(
                a.ProductAttributeId, a.AttributeCode, a.AttributeName, a.DataType, a.IsVariantDimension, a.IsActive,
                a.Values.OrderBy(v => v.DisplayOrder).ThenBy(v => v.NormalizedValue, StringComparer.Ordinal)
                    .Select(v => new ProductAttributeValueResponse(v.ProductAttributeValueId, v.Value, v.DisplayOrder, v.IsActive)).ToList()))
            .ToList();
    }

    public async Task<ProductVariantResponse> CreateAsync(Guid productId, CreateProductVariantRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductVariantsManage, cancellationToken);
        var product = await products.FindAsync(productId, cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var name = ValidateName(request.VariantName, errors);
        var code = ValidateCode(request.VariantCode, required: false, errors);
        ValidateDescription(request.Description, errors);
        ThrowIfAny(errors);
        var normalized = CatalogueText.NormalizeName(name!);
        await RequireUniqueAsync(productId, normalized, code, null, cancellationToken);
        if (code is null)
        {
            var baseCode = CatalogueText.CodeFromName(name!, "VAR", 12);
            code = baseCode;
            for (var n = 2; await variants.CodeExistsAsync(productId, code, null, cancellationToken); n++)
            {
                code = $"{baseCode}-{n}";
            }
        }

        var variant = new ProductVariant
        {
            TenantId = product.TenantId,
            ProductId = productId,
            VariantCode = code,
            VariantName = name!,
            NormalizedName = normalized,
            Description = CatalogueText.Clean(request.Description),
            DisplayOrder = request.DisplayOrder,
        };
        variants.Add(variant);
        await ApplyAttributesAsync(product, variant, request.Attributes ?? [], cancellationToken);
        await variants.SaveChangesAsync(cancellationToken);
        return Map(await FindAsync(variant.ProductVariantId, cancellationToken));
    }

    public async Task<ProductVariantResponse> UpdateAsync(Guid variantId, UpdateProductVariantRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductVariantsManage, cancellationToken);
        var variant = await FindAsync(variantId, cancellationToken);
        var product = await products.FindAsync(variant.ProductId, cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var name = ValidateName(request.VariantName, errors);
        var code = ValidateCode(request.VariantCode, required: true, errors);
        ValidateDescription(request.Description, errors);
        ThrowIfAny(errors);
        var normalized = CatalogueText.NormalizeName(name!);
        await RequireUniqueAsync(variant.ProductId, normalized, code, variantId, cancellationToken);
        variant.VariantName = name!;
        variant.NormalizedName = normalized;
        variant.VariantCode = code!;
        variant.Description = CatalogueText.Clean(request.Description);
        variant.DisplayOrder = request.DisplayOrder;
        variant.UpdatedAt = DateTimeOffset.UtcNow;
        await ApplyAttributesAsync(product, variant, request.Attributes ?? [], cancellationToken);
        await variants.SaveChangesAsync(cancellationToken);
        return Map(await FindAsync(variantId, cancellationToken));
    }

    /// <summary>Deactivating a variant also deactivates its SKUs; reactivating does not reactivate them.</summary>
    public async Task<VariantActivationResponse> SetActivationAsync(Guid variantId, bool isActive, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductVariantsManage, cancellationToken);
        var variant = await FindAsync(variantId, cancellationToken);
        var deactivated = 0;
        var now = DateTimeOffset.UtcNow;
        if (variant.IsActive != isActive)
        {
            variant.IsActive = isActive;
            variant.UpdatedAt = now;
            if (!isActive)
            {
                foreach (var sku in (await skus.ListForVariantAsync(variantId, cancellationToken)).Where(s => s.IsActive))
                {
                    sku.IsActive = false;
                    sku.UpdatedAt = now;
                    deactivated++;
                }
            }

            await variants.SaveChangesAsync(cancellationToken);
        }

        return new VariantActivationResponse(Map(variant), deactivated);
    }

    internal async Task<ProductVariant> FindAsync(Guid variantId, CancellationToken cancellationToken) =>
        await variants.GetAsync(variantId, cancellationToken) ?? throw new ResourceNotFoundException("Variant not found.");

    /// <summary>Attributes assigned to the product without a product-level value: the ones variants define.</summary>
    internal static HashSet<Guid> OpenAttributeIds(Product product) =>
        product.AttributeAssignments.Where(a => a.ProductAttributeValueId is null && a.TextValue is null).Select(a => a.ProductAttributeId).ToHashSet();

    private async Task ApplyAttributesAsync(Product product, ProductVariant variant, IReadOnlyList<VariantAttributeValueRequest> requested, CancellationToken cancellationToken)
    {
        const string prefix = nameof(CreateProductVariantRequest.Attributes);
        var errors = new Dictionary<string, string[]>();
        var open = OpenAttributeIds(product);
        var ids = requested.Select(r => r.ProductAttributeId).ToList();
        if (ids.Count != ids.Distinct().Count())
        {
            Error(errors, prefix, "Each attribute can be set only once.");
        }

        var loaded = (await attributes.GetManyAsync(ids.Distinct().ToList(), cancellationToken)).ToDictionary(a => a.ProductAttributeId);
        var existing = variant.AttributeValues.ToDictionary(v => v.ProductAttributeId);
        var resolved = new List<(ProductAttribute Attribute, ProductAttributeValue? Value, string? Text)>();
        for (var i = 0; i < requested.Count; i++)
        {
            var item = requested[i];
            var field = $"{prefix}[{i}]";
            if (!loaded.TryGetValue(item.ProductAttributeId, out var attribute) || !open.Contains(item.ProductAttributeId))
            {
                Error(errors, $"{field}.ProductAttributeId", "Choose an attribute the product leaves open for variants.");
                continue;
            }

            existing.TryGetValue(attribute.ProductAttributeId, out var current);
            if (!attribute.IsActive && current is null)
            {
                Error(errors, $"{field}.ProductAttributeId", $"The attribute '{attribute.AttributeName}' is inactive.");
            }

            if (attribute.DataType == ProductAttributeDataTypes.List)
            {
                var value = item.ProductAttributeValueId is Guid valueId ? attribute.Values.SingleOrDefault(v => v.ProductAttributeValueId == valueId) : null;
                if (value is null)
                {
                    Error(errors, $"{field}.ProductAttributeValueId", $"Choose a value for '{attribute.AttributeName}'.");
                }
                else if (!value.IsActive && current?.ProductAttributeValueId != value.ProductAttributeValueId)
                {
                    Error(errors, $"{field}.ProductAttributeValueId", $"The value '{value.Value}' is inactive.");
                }

                resolved.Add((attribute, value, null));
            }
            else
            {
                var text = CatalogueText.Clean(item.TextValue);
                if (text is null || text.Length > 200)
                {
                    Error(errors, $"{field}.TextValue", $"Enter a value of at most 200 characters for '{attribute.AttributeName}'.");
                }

                resolved.Add((attribute, null, text));
            }
        }

        ThrowIfAny(errors);

        // Two variants with identical attribute values would be indistinguishable.
        var signature = Signature(resolved.Select(r => (r.Attribute.ProductAttributeId, r.Value?.ProductAttributeValueId, r.Text)));
        if (signature.Length > 0)
        {
            var siblings = await variants.ListAsync(variant.ProductId, includeInactive: true, cancellationToken);
            var twin = siblings.FirstOrDefault(s => s.ProductVariantId != variant.ProductVariantId
                && Signature(s.AttributeValues.Select(v => (v.ProductAttributeId, v.ProductAttributeValueId, v.TextValue))) == signature);
            if (twin is not null)
            {
                throw new RequestValidationException(prefix, $"The variant '{twin.VariantName}' already has these attribute values.");
            }
        }

        foreach (var stale in existing.Values.Where(v => !ids.Contains(v.ProductAttributeId)).ToList())
        {
            variants.RemoveAttributeValue(stale);
            variant.AttributeValues.Remove(stale);
        }

        foreach (var (attribute, value, text) in resolved)
        {
            if (existing.TryGetValue(attribute.ProductAttributeId, out var current))
            {
                current.ProductAttributeValueId = value?.ProductAttributeValueId;
                current.AttributeValue = value;
                current.TextValue = text;
            }
            else
            {
                variants.AddAttributeValue(new ProductVariantAttributeValue
                {
                    TenantId = variant.TenantId,
                    ProductId = variant.ProductId,
                    ProductVariantId = variant.ProductVariantId,
                    ProductAttributeId = attribute.ProductAttributeId,
                    ProductAttributeValueId = value?.ProductAttributeValueId,
                    TextValue = text,
                    Attribute = attribute,
                    AttributeValue = value,
                });
            }
        }
    }

    private static string Signature(IEnumerable<(Guid AttributeId, Guid? ValueId, string? Text)> values) =>
        string.Join('|', values.OrderBy(v => v.AttributeId).Select(v => $"{v.AttributeId:N}={v.ValueId?.ToString("N") ?? CatalogueText.NormalizeName(v.Text ?? string.Empty)}"));

    private async Task RequireUniqueAsync(Guid productId, string normalizedName, string? code, Guid? excludeId, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (await variants.NameExistsAsync(productId, normalizedName, excludeId, cancellationToken))
        {
            Error(errors, nameof(CreateProductVariantRequest.VariantName), "This product already has a variant with this name.");
        }

        if (code is not null && await variants.CodeExistsAsync(productId, code, excludeId, cancellationToken))
        {
            Error(errors, nameof(CreateProductVariantRequest.VariantCode), "This product already has a variant with this code.");
        }

        ThrowIfAny(errors);
    }

    private static string? ValidateName(string? value, Dictionary<string, string[]> errors)
    {
        var name = CatalogueText.Clean(value);
        if (name is null || name.Length > 150)
        {
            Error(errors, nameof(CreateProductVariantRequest.VariantName), "Enter a variant name of at most 150 characters.");
        }

        return name;
    }

    private static string? ValidateCode(string? value, bool required, Dictionary<string, string[]> errors)
    {
        var code = CatalogueText.Clean(value)?.ToUpperInvariant();
        if (code is null)
        {
            if (required)
            {
                Error(errors, nameof(CreateProductVariantRequest.VariantCode), "Variant code is required.");
            }

            return null;
        }

        if (!CodePattern().IsMatch(code))
        {
            Error(errors, nameof(CreateProductVariantRequest.VariantCode), "Use 1–20 letters, digits or '-', starting with a letter or digit.");
        }

        return code;
    }

    private static void ValidateDescription(string? value, Dictionary<string, string[]> errors)
    {
        if (value is { Length: > 1000 })
        {
            Error(errors, nameof(CreateProductVariantRequest.Description), "Description must be at most 1000 characters.");
        }
    }

    internal static ProductVariantResponse Map(ProductVariant v) => new(
        v.ProductVariantId,
        v.ProductId,
        v.VariantCode,
        v.VariantName,
        v.Description,
        v.DisplayOrder,
        v.IsActive,
        v.AttributeValues
            .OrderBy(a => a.Attribute.DisplayOrder).ThenBy(a => a.Attribute.AttributeName, StringComparer.OrdinalIgnoreCase)
            .Select(a => new VariantAttributeValueResponse(a.ProductAttributeId, a.Attribute.AttributeCode, a.Attribute.AttributeName, a.ProductAttributeValueId, a.AttributeValue?.Value ?? a.TextValue ?? string.Empty))
            .ToList(),
        v.CreatedAt,
        v.UpdatedAt);

    [GeneratedRegex("^[A-Z0-9][A-Z0-9-]{0,19}$")]
    private static partial Regex CodePattern();
}
