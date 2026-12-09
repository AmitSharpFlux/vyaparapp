using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Products;
using Vyapar.Domain.Entities.Products;

namespace Vyapar.Infrastructure.Persistence.Repositories.Products;

public sealed class ProductSkuRepository(VyaparDbContext db) : IProductSkuRepository
{
    public async Task<(List<ProductSku> Items, int TotalCount)> SearchAsync(ProductSkuSearchCriteria criteria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var query = db.ProductSkus.AsQueryable();
        if (criteria.ProductId is Guid productId)
        {
            query = query.Where(x => x.ProductId == productId);
        }

        if (criteria.VariantId is Guid variantId)
        {
            query = query.Where(x => x.ProductVariantId == variantId);
        }

        if (criteria.IsActive is bool active)
        {
            query = query.Where(x => x.IsActive == active);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Term))
        {
            // Every word must appear in the SKU code, product name, brand, variant or packaging name
            // ("president apple", "turdal 30kg"). A single-word term also matches an exact barcode.
            var term = criteria.Term.Trim();
            var words = term.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(6).ToList();
            var barcode = words.Count == 1 ? term : null;
            foreach (var word in words)
            {
                var like = "%" + EscapeLike(word) + "%";
                query = query.Where(x =>
                    (barcode != null && x.Barcode == barcode)
                    || EF.Functions.ILike(x.SkuCode, like, "\\")
                    || EF.Functions.ILike(x.Product.ProductName, like, "\\")
                    || (x.Product.Brand != null && EF.Functions.ILike(x.Product.Brand, like, "\\"))
                    || (x.Variant != null && EF.Functions.ILike(x.Variant.VariantName, like, "\\"))
                    || EF.Functions.ILike(x.PackagingOption.PackagingName, like, "\\"));
            }
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await Details(query.OrderBy(x => x.SkuCode))
            .Skip((criteria.Page - 1) * criteria.PageSize).Take(criteria.PageSize)
            .AsNoTracking().ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<List<ProductSku>> ListForProductAsync(Guid productId, CancellationToken cancellationToken) =>
        Details(db.ProductSkus.Where(x => x.ProductId == productId))
            .OrderBy(x => x.Variant == null ? 0 : x.Variant.DisplayOrder).ThenBy(x => x.Variant == null ? "" : x.Variant.NormalizedName)
            .ThenBy(x => x.PackagingOption.DisplayOrder).ThenBy(x => x.PackagingOption.BaseQuantity)
            .AsNoTracking().ToListAsync(cancellationToken);

    public Task<ProductSku?> GetAsync(Guid skuId, CancellationToken cancellationToken) =>
        Details(db.ProductSkus).SingleOrDefaultAsync(x => x.ProductSkuId == skuId, cancellationToken);

    public Task<List<ProductSku>> ListForVariantAsync(Guid variantId, CancellationToken cancellationToken) =>
        db.ProductSkus.Where(x => x.ProductVariantId == variantId).ToListAsync(cancellationToken);

    public Task<List<ProductSku>> FindExactAsync(string term, bool includeInactive, CancellationToken cancellationToken)
    {
        var code = term.Trim().ToUpperInvariant();
        var barcode = term.Trim();
        return Details(db.ProductSkus.Where(x => (x.SkuCode == code || x.Barcode == barcode) && (includeInactive || x.IsActive)))
            .AsNoTracking().ToListAsync(cancellationToken);
    }

    public Task<List<ProductSku>> MatchAsync(IReadOnlyList<string> tokens, bool includeInactive, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        var query = db.ProductSkus.Where(x => includeInactive || (x.IsActive && x.Product.IsActive && (x.Variant == null || x.Variant.IsActive) && x.PackagingOption.IsActive));
        foreach (var token in tokens)
        {
            // Every token must match somewhere: "basmati 5 kg" narrows to Basmati SKUs whose packaging mentions 5 kg.
            var like = "%" + EscapeLike(token) + "%";
            query = query.Where(x =>
                EF.Functions.ILike(x.Product.NormalizedName, like, "\\")
                || EF.Functions.ILike(x.Product.ProductCode, like, "\\")
                || (x.Variant != null && (EF.Functions.ILike(x.Variant.NormalizedName, like, "\\") || EF.Functions.ILike(x.Variant.VariantCode, like, "\\")))
                || EF.Functions.ILike(x.PackagingOption.PackagingName, like, "\\")
                || EF.Functions.ILike(x.SkuCode, like, "\\"));
        }

        return Details(query)
            .OrderBy(x => x.Product.NormalizedName)
            .ThenBy(x => x.Variant == null ? "" : x.Variant.NormalizedName)
            .ThenBy(x => x.PackagingOption.BaseQuantity)
            .Take(limit)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }

    public Task<bool> CodeExistsAsync(string skuCode, Guid? excludeSkuId, CancellationToken cancellationToken) =>
        db.ProductSkus.AnyAsync(x => x.SkuCode == skuCode && x.ProductSkuId != excludeSkuId, cancellationToken);

    public async Task<bool> BarcodeInUseAsync(string barcode, Guid? excludeSkuId, CancellationToken cancellationToken) =>
        await db.ProductSkus.AnyAsync(x => x.Barcode == barcode && x.ProductSkuId != excludeSkuId, cancellationToken)
        || await db.Products.AnyAsync(x => x.Barcode == barcode, cancellationToken);

    public Task<bool> CombinationExistsAsync(Guid productId, Guid? variantId, Guid packagingOptionId, CancellationToken cancellationToken) =>
        db.ProductSkus.AnyAsync(x => x.ProductId == productId && x.ProductVariantId == variantId && x.ProductPackagingOptionId == packagingOptionId, cancellationToken);

    public void Add(ProductSku sku) => db.ProductSkus.Add(sku);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => CatalogueChangeSaver.SaveAsync(db, cancellationToken);

    private static IQueryable<ProductSku> Details(IQueryable<ProductSku> query) =>
        query
            .Include(x => x.Product).ThenInclude(p => p.BaseUnit)
            .Include(x => x.Variant)
            .Include(x => x.PackagingOption).ThenInclude(p => p.SellingUnit)
            .Include(x => x.PackagingOption).ThenInclude(p => p.PackUnit)
            .Include(x => x.PackagingOption).ThenInclude(p => p.InnerPackagingOption)
            .AsSplitQuery();

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}
