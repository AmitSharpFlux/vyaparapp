using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Pricing;
using Vyapar.Domain.Entities.Customers;
using Vyapar.Domain.Entities.Pricing;

namespace Vyapar.Infrastructure.Persistence.Repositories.Pricing;

public sealed class CustomerPricingRepository(VyaparDbContext db) : ICustomerPricingRepository
{
    private static readonly Dictionary<string, (string Message, string Code)> OverlapRules = new(StringComparer.Ordinal)
    {
        ["ex_customer_sku_prices_no_overlap"] = ("Another active special price of this customer applies to the same SKU, dates and quantities.", "rule_conflict"),
        ["ex_customer_type_sku_prices_no_overlap"] = ("Another active rule of this customer type with the same priority applies to the same SKU, dates and quantities.", "rule_conflict"),
        ["ex_customer_price_list_assignments_no_overlap"] = ("The customer already has a price list assigned for these dates.", "assignment_overlap"),
    };

    public Task<Customer?> GetCustomerAsync(Guid customerId, CancellationToken cancellationToken) =>
        db.Customers.Include(x => x.CustomerType).AsNoTracking().SingleOrDefaultAsync(x => x.CustomerId == customerId, cancellationToken);

    public Task<bool> IsCustomerInShopAsync(Guid customerId, Guid shopId, CancellationToken cancellationToken) =>
        db.CustomerShopMappings.AnyAsync(x => x.CustomerId == customerId && x.ShopId == shopId, cancellationToken);

    public Task<CustomerType?> GetCustomerTypeAsync(Guid customerTypeId, CancellationToken cancellationToken) =>
        db.CustomerTypes.AsNoTracking().SingleOrDefaultAsync(x => x.CustomerTypeId == customerTypeId, cancellationToken);

    public Task<List<CustomerSkuPrice>> ListCustomerPricesAsync(Guid shopId, Guid customerId, bool includeInactive, CancellationToken cancellationToken) =>
        WithSku(db.CustomerSkuPrices.Where(x => x.ShopId == shopId && x.CustomerId == customerId && (includeInactive || x.IsActive)))
            .OrderBy(x => x.Sku.SkuCode).ThenBy(x => x.EffectiveFrom).ThenBy(x => x.MinQuantity)
            .AsNoTracking().ToListAsync(cancellationToken);

    public Task<CustomerSkuPrice?> GetCustomerPriceAsync(Guid customerSkuPriceId, CancellationToken cancellationToken) =>
        WithSku(db.CustomerSkuPrices).SingleOrDefaultAsync(x => x.CustomerSkuPriceId == customerSkuPriceId, cancellationToken);

    public Task<List<CustomerSkuPrice>> ListActiveCustomerPricesAsync(Guid shopId, Guid customerId, Guid productSkuId, CancellationToken cancellationToken) =>
        db.CustomerSkuPrices.Where(x => x.ShopId == shopId && x.CustomerId == customerId && x.ProductSkuId == productSkuId && x.IsActive).ToListAsync(cancellationToken);

    public Task<List<CustomerTypeSkuPrice>> ListTypePricesAsync(Guid shopId, Guid? customerTypeId, Guid? productSkuId, bool includeInactive, CancellationToken cancellationToken) =>
        WithSku(db.CustomerTypeSkuPrices.Include(x => x.CustomerType)
                .Where(x => x.ShopId == shopId && (customerTypeId == null || x.CustomerTypeId == customerTypeId) && (productSkuId == null || x.ProductSkuId == productSkuId) && (includeInactive || x.IsActive)))
            .OrderBy(x => x.CustomerType.SortOrder).ThenBy(x => x.Sku.SkuCode).ThenBy(x => x.Priority).ThenBy(x => x.EffectiveFrom)
            .AsNoTracking().ToListAsync(cancellationToken);

    public Task<CustomerTypeSkuPrice?> GetTypePriceAsync(Guid customerTypeSkuPriceId, CancellationToken cancellationToken) =>
        WithSku(db.CustomerTypeSkuPrices.Include(x => x.CustomerType)).SingleOrDefaultAsync(x => x.CustomerTypeSkuPriceId == customerTypeSkuPriceId, cancellationToken);

    public Task<List<CustomerTypeSkuPrice>> ListActiveTypePricesAsync(Guid shopId, Guid customerTypeId, Guid productSkuId, CancellationToken cancellationToken) =>
        db.CustomerTypeSkuPrices.Where(x => x.ShopId == shopId && x.CustomerTypeId == customerTypeId && x.ProductSkuId == productSkuId && x.IsActive).ToListAsync(cancellationToken);

    public Task<List<CustomerPriceListAssignment>> ListAssignmentsAsync(Guid shopId, Guid customerId, CancellationToken cancellationToken) =>
        db.CustomerPriceListAssignments.Include(x => x.PriceList)
            .Where(x => x.ShopId == shopId && x.CustomerId == customerId)
            .OrderByDescending(x => x.EffectiveFrom).ThenByDescending(x => x.CreatedAt)
            .AsNoTracking().ToListAsync(cancellationToken);

    public Task<List<CustomerPriceListAssignment>> ListActiveAssignmentsAsync(Guid shopId, Guid customerId, CancellationToken cancellationToken) =>
        db.CustomerPriceListAssignments.Include(x => x.PriceList)
            .Where(x => x.ShopId == shopId && x.CustomerId == customerId && x.IsActive)
            .OrderBy(x => x.EffectiveFrom).ToListAsync(cancellationToken);

    public Task<List<CustomerSkuPrice>> CustomerRulesOnAsync(Guid shopId, Guid customerId, IReadOnlyCollection<Guid> productSkuIds, DateOnly asOf, CancellationToken cancellationToken) =>
        db.CustomerSkuPrices
            .Where(x => x.ShopId == shopId && x.CustomerId == customerId && productSkuIds.Contains(x.ProductSkuId) && x.IsActive
                && x.EffectiveFrom <= asOf && (x.EffectiveTo == null || x.EffectiveTo >= asOf))
            .AsNoTracking().ToListAsync(cancellationToken);

    public Task<List<CustomerTypeSkuPrice>> TypeRulesOnAsync(Guid shopId, Guid customerTypeId, IReadOnlyCollection<Guid> productSkuIds, DateOnly asOf, CancellationToken cancellationToken) =>
        db.CustomerTypeSkuPrices
            .Where(x => x.ShopId == shopId && x.CustomerTypeId == customerTypeId && productSkuIds.Contains(x.ProductSkuId) && x.IsActive
                && x.EffectiveFrom <= asOf && (x.EffectiveTo == null || x.EffectiveTo >= asOf))
            .AsNoTracking().ToListAsync(cancellationToken);

    public Task<CustomerPriceListAssignment?> AssignmentOnAsync(Guid shopId, Guid customerId, DateOnly asOf, CancellationToken cancellationToken) =>
        db.CustomerPriceListAssignments.Include(x => x.PriceList)
            .Where(x => x.ShopId == shopId && x.CustomerId == customerId && x.IsActive && x.EffectiveFrom <= asOf && (x.EffectiveTo == null || x.EffectiveTo >= asOf))
            .AsNoTracking().FirstOrDefaultAsync(cancellationToken);

    public async Task<(List<CustomerPricingHistory> Items, int TotalCount)> SearchHistoryAsync(Guid shopId, Guid? customerId, Guid? customerTypeId, Guid? productSkuId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = db.CustomerPricingHistory.Where(x => x.ShopId == shopId
            && (customerId == null || x.CustomerId == customerId)
            && (customerTypeId == null || x.CustomerTypeId == customerTypeId)
            && (productSkuId == null || x.ProductSkuId == productSkuId));
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(x => x.ChangedAt).ThenByDescending(x => x.CustomerPricingHistoryId)
            .Skip((page - 1) * pageSize).Take(pageSize).AsNoTracking().ToListAsync(cancellationToken);
        return (items, total);
    }

    public void Add(CustomerSkuPrice price) => db.CustomerSkuPrices.Add(price);

    public void Add(CustomerTypeSkuPrice price) => db.CustomerTypeSkuPrices.Add(price);

    public void Add(CustomerPriceListAssignment assignment) => db.CustomerPriceListAssignments.Add(assignment);

    public void Add(CustomerPricingHistory history) => db.CustomerPricingHistory.Add(history);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => DeferredConstraintSaver.SaveAsync(db, OverlapRules, cancellationToken);

    private static IQueryable<T> WithSku<T>(IQueryable<T> query)
        where T : class =>
        typeof(T) == typeof(CustomerSkuPrice)
            ? (IQueryable<T>)((IQueryable<CustomerSkuPrice>)query).Include(x => x.Sku).ThenInclude(s => s.Product).Include(x => x.Sku).ThenInclude(s => s.Variant).Include(x => x.Sku).ThenInclude(s => s.PackagingOption).ThenInclude(p => p.SellingUnit)
            : (IQueryable<T>)((IQueryable<CustomerTypeSkuPrice>)query).Include(x => x.Sku).ThenInclude(s => s.Product).Include(x => x.Sku).ThenInclude(s => s.Variant).Include(x => x.Sku).ThenInclude(s => s.PackagingOption).ThenInclude(p => p.SellingUnit);
}
