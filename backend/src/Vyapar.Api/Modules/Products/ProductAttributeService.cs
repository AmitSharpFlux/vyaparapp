using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Vyapar.Api.Configuration;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Products.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Products;
using Vyapar.Domain.Entities.Products;
using static Vyapar.Api.Modules.Products.ProductCategoryService;

namespace Vyapar.Api.Modules.Products;

/// <summary>
/// Configurable attributes (Variety, Grade, Origin…) and their values, defined per business so new characteristics
/// need no schema change; plus assigning attributes to products.
/// </summary>
public sealed partial class ProductAttributeService(
    IProductAttributeRepository attributes,
    IProductRepository products,
    IProductVariantRepository variants,
    PermissionGuard guard,
    IOptions<ProductCatalogueOptions> options)
{
    public async Task<IReadOnlyList<ProductAttributeResponse>> ListAsync(bool includeInactive, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductsView, cancellationToken);
        return (await attributes.ListAsync(includeInactive, cancellationToken)).Select(x => Map(x, null)).ToList();
    }

    public async Task<ProductAttributeResponse> GetAsync(Guid attributeId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductsView, cancellationToken);
        var attribute = await FindAsync(attributeId, cancellationToken);
        return Map(attribute, await attributes.CountProductsUsingAsync(attributeId, cancellationToken));
    }

    public async Task<ProductAttributeResponse> CreateAsync(CreateProductAttributeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductAttributesManage, cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var name = ValidateName(request.AttributeName, errors);
        var dataType = ValidateDataType(request.DataType, errors);
        var code = CatalogueText.Clean(request.AttributeCode)?.ToLowerInvariant();
        if (code is not null && !CodePattern().IsMatch(code))
        {
            Error(errors, nameof(request.AttributeCode), "Use 1–50 lower-case letters, digits or '_', starting with a letter.");
        }

        var values = (request.Values ?? []).Select(CatalogueText.Clean).OfType<string>().ToList();
        if (values.Count > 0 && dataType == ProductAttributeDataTypes.Text)
        {
            Error(errors, nameof(request.Values), "Only list attributes have predefined values.");
        }

        if (values.Any(v => v.Length > 100))
        {
            Error(errors, nameof(request.Values), "Values must be at most 100 characters.");
        }

        if (values.Count > options.Value.MaxValuesPerAttribute)
        {
            Error(errors, nameof(request.Values), $"An attribute can have at most {options.Value.MaxValuesPerAttribute} values.");
        }

        if (values.GroupBy(CatalogueText.NormalizeName).Any(g => g.Count() > 1))
        {
            Error(errors, nameof(request.Values), "Values must be unique.");
        }

        ThrowIfAny(errors);
        if (code is null)
        {
            var baseCode = CatalogueText.CodeFromName(name!, "ATTRIBUTE", 40).ToLowerInvariant().Replace('-', '_');
            code = baseCode;
            for (var n = 2; await attributes.CodeExistsAsync(code, null, cancellationToken); n++)
            {
                code = $"{baseCode}_{n}";
            }
        }
        else if (await attributes.CodeExistsAsync(code, null, cancellationToken))
        {
            throw new RequestValidationException(nameof(request.AttributeCode), "This attribute code is already used.");
        }

        var attribute = new ProductAttribute
        {
            AttributeCode = code,
            AttributeName = name!,
            DataType = dataType!,
            Description = CatalogueText.Clean(request.Description),
            IsVariantDimension = request.IsVariantDimension,
            DisplayOrder = request.DisplayOrder,
        };
        attributes.Add(attribute);
        for (var i = 0; i < values.Count; i++)
        {
            var value = new ProductAttributeValue { ProductAttributeId = attribute.ProductAttributeId, Value = values[i], NormalizedValue = CatalogueText.NormalizeName(values[i]), DisplayOrder = (i + 1) * 10 };
            attribute.Values.Add(value);
        }

        await attributes.SaveChangesAsync(cancellationToken);
        return Map(attribute, 0);
    }

    public async Task<ProductAttributeResponse> UpdateAsync(Guid attributeId, UpdateProductAttributeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductAttributesManage, cancellationToken);
        var attribute = await FindAsync(attributeId, cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var name = ValidateName(request.AttributeName, errors);
        var dataType = ValidateDataType(request.DataType, errors);
        ThrowIfAny(errors);
        var used = await attributes.CountProductsUsingAsync(attributeId, cancellationToken);
        if (dataType != attribute.DataType)
        {
            if (used > 0)
            {
                throw new BusinessRuleViolationException($"The type cannot change while {used} products use this attribute.", "attribute_in_use", new { productCount = used });
            }

            if (dataType == ProductAttributeDataTypes.Text && attribute.Values.Count > 0)
            {
                throw new BusinessRuleViolationException("Delete the predefined values before changing the attribute to text.", "attribute_has_values");
            }
        }

        attribute.AttributeName = name!;
        attribute.DataType = dataType!;
        attribute.Description = CatalogueText.Clean(request.Description);
        attribute.IsVariantDimension = request.IsVariantDimension;
        attribute.DisplayOrder = request.DisplayOrder;
        attribute.UpdatedAt = DateTimeOffset.UtcNow;
        await attributes.SaveChangesAsync(cancellationToken);
        return Map(attribute, used);
    }

    /// <summary>Inactive attributes stay on the products that use them but cannot be newly assigned.</summary>
    public async Task<ProductAttributeResponse> SetActivationAsync(Guid attributeId, bool isActive, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductAttributesManage, cancellationToken);
        var attribute = await FindAsync(attributeId, cancellationToken);
        if (attribute.IsActive != isActive)
        {
            attribute.IsActive = isActive;
            attribute.UpdatedAt = DateTimeOffset.UtcNow;
            await attributes.SaveChangesAsync(cancellationToken);
        }

        return Map(attribute, await attributes.CountProductsUsingAsync(attributeId, cancellationToken));
    }

    public async Task DeleteAsync(Guid attributeId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductAttributesManage, cancellationToken);
        var attribute = await FindAsync(attributeId, cancellationToken);
        var used = await attributes.CountProductsUsingAsync(attributeId, cancellationToken);
        if (used > 0)
        {
            throw new BusinessRuleViolationException($"{used} products use this attribute. Remove it from them first, or deactivate it instead.", "attribute_in_use", new { productCount = used });
        }

        attributes.Remove(attribute);
        await attributes.SaveChangesAsync(cancellationToken);
    }

    public async Task<ProductAttributeResponse> AddValueAsync(Guid attributeId, ProductAttributeValueRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductAttributesManage, cancellationToken);
        var attribute = await FindAsync(attributeId, cancellationToken);
        if (attribute.DataType != ProductAttributeDataTypes.List)
        {
            throw new BusinessRuleViolationException("Only list attributes have predefined values.", "attribute_not_list");
        }

        if (attribute.Values.Count >= options.Value.MaxValuesPerAttribute)
        {
            throw new BusinessRuleViolationException($"An attribute can have at most {options.Value.MaxValuesPerAttribute} values.", "too_many_values");
        }

        var value = ValidateValue(attribute, request, excludeValueId: null);
        var entity = new ProductAttributeValue { ProductAttributeId = attributeId, Value = value, NormalizedValue = CatalogueText.NormalizeName(value), DisplayOrder = request.DisplayOrder, IsActive = request.IsActive };
        attributes.AddValue(entity);
        attribute.UpdatedAt = DateTimeOffset.UtcNow;
        await attributes.SaveChangesAsync(cancellationToken);
        return Map(attribute, null);
    }

    public async Task<ProductAttributeResponse> UpdateValueAsync(Guid attributeId, Guid valueId, ProductAttributeValueRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductAttributesManage, cancellationToken);
        var attribute = await FindAsync(attributeId, cancellationToken);
        var entity = attribute.Values.SingleOrDefault(x => x.ProductAttributeValueId == valueId) ?? throw new ResourceNotFoundException("Attribute value not found.");
        var value = ValidateValue(attribute, request, valueId);
        entity.Value = value;
        entity.NormalizedValue = CatalogueText.NormalizeName(value);
        entity.DisplayOrder = request.DisplayOrder;
        entity.IsActive = request.IsActive;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        await attributes.SaveChangesAsync(cancellationToken);
        return Map(attribute, null);
    }

    public async Task<ProductAttributeResponse> DeleteValueAsync(Guid attributeId, Guid valueId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductAttributesManage, cancellationToken);
        var attribute = await FindAsync(attributeId, cancellationToken);
        var entity = attribute.Values.SingleOrDefault(x => x.ProductAttributeValueId == valueId) ?? throw new ResourceNotFoundException("Attribute value not found.");
        if (await attributes.IsValueInUseAsync(valueId, cancellationToken))
        {
            throw new BusinessRuleViolationException("Products use this value. Deactivate it instead, or change those products first.", "attribute_value_in_use");
        }

        attributes.RemoveValue(entity);
        attribute.Values.Remove(entity);
        await attributes.SaveChangesAsync(cancellationToken);
        return Map(attribute, null);
    }

    /// <summary>
    /// Validates requested assignments and syncs them onto a tracked product (adds, updates, removes).
    /// Already-assigned inactive attributes or values may stay; new assignments need active ones.
    /// </summary>
    internal async Task ApplyAssignmentsAsync(Product product, IReadOnlyList<ProductAttributeAssignmentRequest> requested, string fieldPrefix, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(requested);
        var errors = new Dictionary<string, string[]>();
        var ids = requested.Select(x => x.ProductAttributeId).ToList();
        if (ids.Count != ids.Distinct().Count())
        {
            Error(errors, fieldPrefix, "Each attribute can be assigned only once.");
        }

        var loaded = (await attributes.GetManyAsync(ids.Distinct().ToList(), cancellationToken)).ToDictionary(x => x.ProductAttributeId);
        var existing = product.AttributeAssignments.ToDictionary(x => x.ProductAttributeId);
        var resolved = new List<(Guid AttributeId, Guid? ValueId, string? Text)>();
        for (var i = 0; i < requested.Count; i++)
        {
            var item = requested[i];
            var field = $"{fieldPrefix}[{i}]";
            existing.TryGetValue(item.ProductAttributeId, out var current);
            if (!loaded.TryGetValue(item.ProductAttributeId, out var attribute))
            {
                Error(errors, $"{field}.ProductAttributeId", "Select a valid attribute.");
                continue;
            }

            if (!attribute.IsActive && current is null)
            {
                Error(errors, $"{field}.ProductAttributeId", $"The attribute '{attribute.AttributeName}' is inactive.");
            }

            var text = CatalogueText.Clean(item.TextValue);
            if (attribute.DataType == ProductAttributeDataTypes.List)
            {
                if (text is not null)
                {
                    Error(errors, $"{field}.TextValue", $"Choose one of the values of '{attribute.AttributeName}'.");
                }

                if (item.ProductAttributeValueId is Guid valueId)
                {
                    var value = attribute.Values.SingleOrDefault(v => v.ProductAttributeValueId == valueId);
                    if (value is null)
                    {
                        Error(errors, $"{field}.ProductAttributeValueId", $"Select a valid value of '{attribute.AttributeName}'.");
                    }
                    else if (!value.IsActive && current?.ProductAttributeValueId != valueId)
                    {
                        Error(errors, $"{field}.ProductAttributeValueId", $"The value '{value.Value}' is inactive.");
                    }
                }

                resolved.Add((attribute.ProductAttributeId, item.ProductAttributeValueId, null));
            }
            else
            {
                if (item.ProductAttributeValueId is not null)
                {
                    Error(errors, $"{field}.ProductAttributeValueId", $"'{attribute.AttributeName}' is a text attribute.");
                }

                if (text is { Length: > 200 })
                {
                    Error(errors, $"{field}.TextValue", "Text values must be at most 200 characters.");
                }

                resolved.Add((attribute.ProductAttributeId, null, text));
            }
        }

        // Attributes that variants define values for must stay assigned and open (without a product-level value).
        foreach (var current in existing.Values)
        {
            var kept = resolved.FirstOrDefault(r => r.AttributeId == current.ProductAttributeId);
            var closing = kept.AttributeId == Guid.Empty || kept.ValueId is not null || kept.Text is not null;
            if (closing && await variants.IsAttributeUsedAsync(product.ProductId, current.ProductAttributeId, cancellationToken))
            {
                Error(errors, fieldPrefix, $"Variants of this product use '{current.Attribute.AttributeName}', so it must stay assigned without a product-level value.");
            }
        }

        ThrowIfAny(errors);
        foreach (var stale in existing.Values.Where(x => !ids.Contains(x.ProductAttributeId)).ToList())
        {
            products.RemoveAssignment(stale);
        }

        foreach (var (attributeId, valueId, text) in resolved)
        {
            if (existing.TryGetValue(attributeId, out var current))
            {
                current.ProductAttributeValueId = valueId;
                current.TextValue = text;
                current.AttributeValue = valueId is Guid v ? loaded[attributeId].Values.Single(x => x.ProductAttributeValueId == v) : null;
            }
            else
            {
                var assignment = new ProductAttributeAssignment
                {
                    TenantId = product.TenantId,
                    ProductId = product.ProductId,
                    ProductAttributeId = attributeId,
                    ProductAttributeValueId = valueId,
                    TextValue = text,
                    Attribute = loaded[attributeId],
                    AttributeValue = valueId is Guid v ? loaded[attributeId].Values.Single(x => x.ProductAttributeValueId == v) : null,
                };
                products.AddAssignment(assignment);
            }
        }
    }

    private async Task<ProductAttribute> FindAsync(Guid attributeId, CancellationToken cancellationToken) =>
        await attributes.GetAsync(attributeId, cancellationToken) ?? throw new ResourceNotFoundException("Attribute not found.");

    private static string ValidateValue(ProductAttribute attribute, ProductAttributeValueRequest request, Guid? excludeValueId)
    {
        var value = CatalogueText.Clean(request.Value);
        if (value is null || value.Length > 100)
        {
            throw new RequestValidationException(nameof(request.Value), "Enter a value of at most 100 characters.");
        }

        var normalized = CatalogueText.NormalizeName(value);
        if (attribute.Values.Any(x => x.NormalizedValue == normalized && x.ProductAttributeValueId != excludeValueId))
        {
            throw new RequestValidationException(nameof(request.Value), "This value already exists.");
        }

        return value;
    }

    private static string? ValidateName(string? value, Dictionary<string, string[]> errors)
    {
        var name = CatalogueText.Clean(value);
        if (name is null || name.Length > 100)
        {
            Error(errors, nameof(CreateProductAttributeRequest.AttributeName), "Enter a name of at most 100 characters.");
        }

        return name;
    }

    private static string? ValidateDataType(string? value, Dictionary<string, string[]> errors)
    {
        var type = value?.Trim().ToLowerInvariant();
        if (type is null || !ProductAttributeDataTypes.All.Contains(type))
        {
            Error(errors, nameof(CreateProductAttributeRequest.DataType), "Use 'text' or 'list'.");
        }

        return type;
    }

    private static ProductAttributeResponse Map(ProductAttribute a, int? productCount) => new(
        a.ProductAttributeId,
        a.AttributeCode,
        a.AttributeName,
        a.DataType,
        a.Description,
        a.IsVariantDimension,
        a.DisplayOrder,
        a.IsActive,
        a.Values.OrderBy(v => v.DisplayOrder).ThenBy(v => v.NormalizedValue, StringComparer.Ordinal)
            .Select(v => new ProductAttributeValueResponse(v.ProductAttributeValueId, v.Value, v.DisplayOrder, v.IsActive)).ToList(),
        productCount,
        a.CreatedAt,
        a.UpdatedAt);

    [GeneratedRegex("^[a-z][a-z0-9_]{0,49}$")]
    private static partial Regex CodePattern();
}
