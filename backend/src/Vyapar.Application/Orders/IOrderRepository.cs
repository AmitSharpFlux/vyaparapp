using Vyapar.Domain.Entities.Orders;
using Vyapar.Domain.Entities.Products;

namespace Vyapar.Application.Orders;

public sealed record OrderShopSettings(
    Guid TenantId,
    Guid ShopId,
    string? ShopState,
    string CurrencyCode,
    string PriceLockMode,
    bool RequireConfirmation,
    bool InventoryEnabled,
    bool AllowPartialFulfillment,
    string OrderNumberPrefix);

public sealed record OrderSearchCriteria(
    string? OrderNumber,
    string? Customer,
    string? Status,
    string? PaymentStatus,
    DateOnly? FromDate,
    DateOnly? ToDate,
    int Page,
    int PageSize,
    bool? IsBulkOrder = null);

public sealed record OrderSkuData(
    ProductSku Sku,
    string ProductName,
    string? VariantName,
    string PackagingName,
    string UnitName);

public sealed record OrderListData(Order Order, string CustomerName);

public interface IOrderTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken);
}

public interface IOrderRepository
{
    Task<OrderShopSettings?> GetShopSettingsAsync(Guid shopId, CancellationToken cancellationToken);
    Task<bool> CustomerBelongsToShopAsync(Guid customerId, Guid shopId, CancellationToken cancellationToken);
    Task<bool> CustomerIsActiveAsync(Guid customerId, CancellationToken cancellationToken);
    Task<string?> GetCustomerStateAsync(Guid customerId, CancellationToken cancellationToken);
    Task<string?> GetCustomerNameAsync(Guid customerId, CancellationToken cancellationToken);
    Task<OrderSkuData?> GetSkuAsync(Guid skuId, CancellationToken cancellationToken);
    Task<List<OrderSkuData>> GetSkusAsync(IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken);
    Task<Order?> GetAsync(Guid orderId, CancellationToken cancellationToken);
    Task<Order?> FindByClientDraftIdAsync(Guid clientDraftId, CancellationToken cancellationToken);
    Task<Order?> GetBulkOrderAsync(Guid orderId, CancellationToken cancellationToken);
    Task LockOrderForUpdateAsync(Guid tenantId, Guid shopId, Guid orderId, CancellationToken cancellationToken);
    Task<(List<OrderListData> Items, int TotalCount)> SearchAsync(OrderSearchCriteria criteria, CancellationToken cancellationToken);
    Task<List<OrderStatusHistory>> GetStatusHistoryAsync(Guid orderId, CancellationToken cancellationToken);
    Task<string> NextOrderNumberAsync(Guid tenantId, Guid shopId, string prefix, CancellationToken cancellationToken);
    Task<IOrderTransaction> BeginTransactionAsync(CancellationToken cancellationToken);

    /// <summary>True when an issued (not cancelled) invoice bills this order.</summary>
    Task<bool> HasActiveInvoiceAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>True when an issued (not cancelled) invoice bills quantities of this fulfillment.</summary>
    Task<bool> FulfillmentHasActiveInvoiceAsync(Guid fulfillmentId, CancellationToken cancellationToken);
    void Add(Order order);
    void Remove(OrderItem item);
    void Remove(OrderNote note);
    void Remove(OrderPriceAdjustment adjustment);
    void Add(OrderFulfillment fulfillment);
    void Add(BulkOrderAmendment amendment);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
