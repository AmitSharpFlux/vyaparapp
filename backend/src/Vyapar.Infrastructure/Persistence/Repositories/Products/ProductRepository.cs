using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Products;
using Vyapar.Domain.Entities.Products;

namespace Vyapar.Infrastructure.Persistence.Repositories.Products;

public sealed class ProductRepository(VyaparDbContext db, ITenantContext tenant) : IProductRepository
{
    public async Task<(List<Product> Items, int TotalCount)> SearchAsync(ProductSearchCriteria criteria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var query = db.Products.AsQueryable();
        if (criteria.CategoryIds is { } categoryIds)
        {
            query = query.Where(x => categoryIds.Contains(x.ProductCategoryId));
        }

        if (criteria.IsActive is bool active)
        {
            query = query.Where(x => x.IsActive == active);
        }

        var term = criteria.Term?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            // Contains-search served by the trigram indexes; LIKE wildcards in the term are literal.
            var like = "%" + EscapeLike(term) + "%";
            query = query.Where(x =>
                EF.Functions.ILike(x.NormalizedName, like, "\\")
                || EF.Functions.ILike(x.ProductCode, like, "\\")
                || x.Barcode == term);
        }

        var total = await query.CountAsync(cancellationToken);
        var sorted = (criteria.SortBy, criteria.Descending) switch
        {
            (ProductSortField.Code, false) => query.OrderBy(x => x.ProductCode),
            (ProductSortField.Code, true) => query.OrderByDescending(x => x.ProductCode),
            (ProductSortField.CreatedAt, false) => query.OrderBy(x => x.CreatedAt).ThenBy(x => x.ProductCode),
            (ProductSortField.CreatedAt, true) => query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.ProductCode),
            (_, true) => query.OrderByDescending(x => x.NormalizedName).ThenByDescending(x => x.ProductCode),
            _ => query.OrderBy(x => x.NormalizedName).ThenBy(x => x.ProductCode),
        };
        var items = await sorted
            .Include(x => x.Category)
            .Skip((criteria.Page - 1) * criteria.PageSize)
            .Take(criteria.PageSize)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<Product?> GetAsync(Guid productId, bool includeDetails, CancellationToken cancellationToken)
    {
        var query = db.Products.Include(x => x.Category).Include(x => x.BaseUnit).AsQueryable();
        if (includeDetails)
        {
            query = query
                .Include(x => x.AttributeAssignments).ThenInclude(a => a.Attribute)
                .Include(x => x.AttributeAssignments).ThenInclude(a => a.AttributeValue)
                .AsSplitQuery();
        }

        return query.SingleOrDefaultAsync(x => x.ProductId == productId, cancellationToken);
    }

    public Task<bool> CodeExistsAsync(string productCode, Guid? excludeProductId, CancellationToken cancellationToken) =>
        db.Products.AnyAsync(x => x.ProductCode == productCode && x.ProductId != excludeProductId, cancellationToken);

    public Task<bool> BarcodeExistsAsync(string barcode, Guid? excludeProductId, CancellationToken cancellationToken) =>
        db.Products.AnyAsync(x => x.Barcode == barcode && x.ProductId != excludeProductId, cancellationToken);

    public async Task<long> ReserveProductNumberAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenant.CurrentTenantId ?? throw new InvalidOperationException("Tenant context required.");
        var value = await db.Database
            .SqlQuery<long>($"""
                INSERT INTO product_code_sequences (tenant_id, last_value) VALUES ({tenantId}, 1)
                ON CONFLICT (tenant_id) DO UPDATE SET last_value = product_code_sequences.last_value + 1
                RETURNING last_value AS "Value"
                """)
            .ToListAsync(cancellationToken);
        return value[0];
    }

    public void Add(Product product) => db.Products.Add(product);

    public void AddAssignment(ProductAttributeAssignment assignment) => db.ProductAttributeAssignments.Add(assignment);

    public void RemoveAssignment(ProductAttributeAssignment assignment) => db.ProductAttributeAssignments.Remove(assignment);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => CatalogueChangeSaver.SaveAsync(db, cancellationToken);

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}
