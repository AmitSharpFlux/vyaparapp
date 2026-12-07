using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Products;
using Vyapar.Domain.Entities.Products;

namespace Vyapar.Infrastructure.Persistence.Repositories.Products;

public sealed class ProductPackagingRepository(VyaparDbContext db) : IProductPackagingRepository
{
    public Task<List<ProductPackagingOption>> ListAsync(Guid productId, CancellationToken cancellationToken) =>
        WithUnits().Where(x => x.ProductId == productId)
            .OrderBy(x => x.DisplayOrder).ThenBy(x => x.BaseQuantity)
            .AsNoTracking().ToListAsync(cancellationToken);

    public Task<List<ProductPackagingOption>> ListAllAsync(CancellationToken cancellationToken) =>
        WithUnits().Include(x => x.Product).AsNoTracking().ToListAsync(cancellationToken);

    public Task<ProductPackagingOption?> GetAsync(Guid packagingOptionId, CancellationToken cancellationToken) =>
        WithUnits().SingleOrDefaultAsync(x => x.ProductPackagingOptionId == packagingOptionId, cancellationToken);

    public Task<int> CountSkusUsingAsync(Guid packagingOptionId, CancellationToken cancellationToken) =>
        db.ProductSkus.CountAsync(x => x.ProductPackagingOptionId == packagingOptionId, cancellationToken);

    public Task<bool> IsUsedAsInnerAsync(Guid packagingOptionId, CancellationToken cancellationToken) =>
        db.ProductPackagingOptions.AnyAsync(x => x.InnerPackagingOptionId == packagingOptionId, cancellationToken);

    public Task<bool> AnyForProductAsync(Guid productId, CancellationToken cancellationToken) =>
        db.ProductPackagingOptions.AnyAsync(x => x.ProductId == productId, cancellationToken);

    public void Add(ProductPackagingOption packaging) => db.ProductPackagingOptions.Add(packaging);

    public void Remove(ProductPackagingOption packaging) => db.ProductPackagingOptions.Remove(packaging);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => CatalogueChangeSaver.SaveAsync(db, cancellationToken);

    private IQueryable<ProductPackagingOption> WithUnits() =>
        db.ProductPackagingOptions
            .Include(x => x.SellingUnit)
            .Include(x => x.PackUnit)
            .Include(x => x.InnerPackagingOption).ThenInclude(i => i!.SellingUnit);
}
