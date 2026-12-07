using Microsoft.EntityFrameworkCore;
using Npgsql;
using Vyapar.Application.Common.Exceptions;

namespace Vyapar.Infrastructure.Persistence.Repositories.Products;

/// <summary>
/// Services check uniqueness before saving; this turns the remaining race (two requests saving the same code at
/// once) into the same 409 the check would have produced, instead of a 500.
/// </summary>
internal static class CatalogueChangeSaver
{
    private static readonly Dictionary<string, (string Message, string Code)> Messages = new(StringComparer.Ordinal)
    {
        ["ux_product_categories_tenant_id_category_code"] = ("A category with this code already exists.", "duplicate_category_code"),
        ["ux_product_categories_sibling_name"] = ("A category with this name already exists at this level.", "duplicate_category_name"),
        ["ux_products_tenant_id_product_code"] = ("A product with this code already exists.", "duplicate_product_code"),
        ["ux_products_tenant_id_barcode"] = ("Another product already uses this barcode.", "duplicate_barcode"),
        ["ux_product_attributes_tenant_id_attribute_code"] = ("An attribute with this code already exists.", "duplicate_attribute_code"),
        ["ux_product_attribute_values_attribute_value"] = ("This value already exists for the attribute.", "duplicate_attribute_value"),
        ["ux_product_attribute_assignments_product_attribute"] = ("The attribute is already assigned to the product.", "duplicate_assignment"),
        ["ux_measurement_units_tenant_id_unit_code"] = ("A unit with this code already exists.", "duplicate_unit_code"),
        ["ux_unit_conversions_pair"] = ("This conversion already exists.", "duplicate_conversion"),
        ["ux_product_variants_product_code"] = ("A variant with this code already exists for the product.", "duplicate_variant_code"),
        ["ux_product_variants_product_name"] = ("A variant with this name already exists for the product.", "duplicate_variant_name"),
        ["ux_product_variant_attribute_values_variant_attribute"] = ("The variant already has a value for this attribute.", "duplicate_variant_attribute"),
        ["ux_product_packaging_options_name"] = ("A packaging option with this name already exists.", "duplicate_packaging_name"),
        ["ux_product_skus_tenant_id_sku_code"] = ("An SKU with this code already exists. Existing SKUs are never overwritten.", "duplicate_sku_code"),
        ["ux_product_skus_tenant_id_barcode"] = ("Another SKU already uses this barcode.", "duplicate_barcode"),
        ["ux_product_skus_combination"] = ("An SKU for this variant and packaging already exists.", "duplicate_sku_combination"),
        ["ux_price_lists_shop_code"] = ("A price list with this code already exists in this shop.", "duplicate_price_list_code"),
    };

    public static async Task SaveAsync(VyaparDbContext db, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg
            && pg.ConstraintName is not null && Messages.TryGetValue(pg.ConstraintName, out var message))
        {
            throw new BusinessRuleViolationException(message.Message, message.Code);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation } pg)
        {
            throw pg.ConstraintName == "ex_price_lists_one_default_per_shop"
                ? new BusinessRuleViolationException("Another active default price list already covers these dates for this shop.", "default_price_list_overlap")
                : new BusinessRuleViolationException("Prices for this SKU overlap another price in the list for these dates.", "price_overlap");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.RestrictViolation })
        {
            // A category, attribute or value referenced by the change was removed concurrently, or is still in use.
            throw new BusinessRuleViolationException("The change conflicts with related catalogue data. Reload and try again.", "catalogue_conflict");
        }
    }
}
