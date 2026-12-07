using Vyapar.Domain.Entities.Customers;
using Vyapar.Domain.Entities.Pricing;

namespace Vyapar.Application.Pricing;

/// <summary>Customer-specific prices, customer-type rules, price-list assignments and their history.</summary>
public interface ICustomerPricingRepository
{
    Task<Customer?> GetCustomerAsync(Guid customerId, CancellationToken cancellationToken);
    Task<bool> IsCustomerInShopAsync(Guid customerId, Guid shopId, CancellationToken cancellationToken);
    Task<CustomerType?> GetCustomerTypeAsync(Guid customerTypeId, CancellationToken cancellationToken);

    Task<List<CustomerSkuPrice>> ListCustomerPricesAsync(Guid shopId, Guid customerId, bool includeInactive, CancellationToken cancellationToken);
    Task<CustomerSkuPrice?> GetCustomerPriceAsync(Guid customerSkuPriceId, CancellationToken cancellationToken);

    /// <summary>Active rules of the customer for the SKU (any dates), for overlap checks.</summary>
    Task<List<CustomerSkuPrice>> ListActiveCustomerPricesAsync(Guid shopId, Guid customerId, Guid productSkuId, CancellationToken cancellationToken);

    Task<List<CustomerTypeSkuPrice>> ListTypePricesAsync(Guid shopId, Guid? customerTypeId, Guid? productSkuId, bool includeInactive, CancellationToken cancellationToken);
    Task<CustomerTypeSkuPrice?> GetTypePriceAsync(Guid customerTypeSkuPriceId, CancellationToken cancellationToken);
    Task<List<CustomerTypeSkuPrice>> ListActiveTypePricesAsync(Guid shopId, Guid customerTypeId, Guid productSkuId, CancellationToken cancellationToken);

    Task<List<CustomerPriceListAssignment>> ListAssignmentsAsync(Guid shopId, Guid customerId, CancellationToken cancellationToken);

    /// <summary>Tracked active assignments of the customer (current and future).</summary>
    Task<List<CustomerPriceListAssignment>> ListActiveAssignmentsAsync(Guid shopId, Guid customerId, CancellationToken cancellationToken);

    /// <summary>Active customer rules in effect on the date, for the pricing engine.</summary>
    Task<List<CustomerSkuPrice>> CustomerRulesOnAsync(Guid shopId, Guid customerId, IReadOnlyCollection<Guid> productSkuIds, DateOnly asOf, CancellationToken cancellationToken);

    /// <summary>Active customer-type rules in effect on the date, for the pricing engine.</summary>
    Task<List<CustomerTypeSkuPrice>> TypeRulesOnAsync(Guid shopId, Guid customerTypeId, IReadOnlyCollection<Guid> productSkuIds, DateOnly asOf, CancellationToken cancellationToken);

    /// <summary>The customer's active assignment in effect on the date, with its price list.</summary>
    Task<CustomerPriceListAssignment?> AssignmentOnAsync(Guid shopId, Guid customerId, DateOnly asOf, CancellationToken cancellationToken);

    Task<(List<CustomerPricingHistory> Items, int TotalCount)> SearchHistoryAsync(Guid shopId, Guid? customerId, Guid? customerTypeId, Guid? productSkuId, int page, int pageSize, CancellationToken cancellationToken);

    void Add(CustomerSkuPrice price);
    void Add(CustomerTypeSkuPrice price);
    void Add(CustomerPriceListAssignment assignment);
    void Add(CustomerPricingHistory history);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
