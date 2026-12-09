using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Globalization;
using Vyapar.Application.Orders;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Orders;
using Vyapar.Domain.Entities.Products;

namespace Vyapar.Infrastructure.Persistence.Repositories.Orders;

public sealed class OrderRepository(VyaparDbContext db) : IOrderRepository
{
    public async Task<OrderShopSettings?> GetShopSettingsAsync(Guid shopId, CancellationToken cancellationToken)
    {
        var shop = await db.Shops.Include(x => x.Setting)
            .SingleOrDefaultAsync(x => x.ShopId == shopId, cancellationToken);
        if (shop is null) return null;
        var settings = shop.Setting;
        return new OrderShopSettings(
            shop.TenantId,
            shop.ShopId,
            shop.State,
            settings?.CurrencyCode ?? "INR",
            settings?.OrderPriceLockMode ?? "at_confirmation",
            settings?.RequireOrderConfirmation ?? true,
            settings?.InventoryEnabled ?? false,
            settings?.AllowPartialFulfillment ?? false,
            settings?.OrderNumberPrefix ?? "ORD-");
    }

    public Task<bool> CustomerBelongsToShopAsync(Guid customerId, Guid shopId, CancellationToken cancellationToken) =>
        db.CustomerShopMappings.AnyAsync(x => x.CustomerId == customerId && x.ShopId == shopId, cancellationToken);

    public Task<bool> CustomerIsActiveAsync(Guid customerId, CancellationToken cancellationToken) =>
        db.Customers.AnyAsync(x => x.CustomerId == customerId && x.IsActive, cancellationToken);

    public Task<string?> GetCustomerStateAsync(Guid customerId, CancellationToken cancellationToken) =>
        db.Customers.Where(x => x.CustomerId == customerId).Select(x => x.State).SingleOrDefaultAsync(cancellationToken);

    public Task<string?> GetCustomerNameAsync(Guid customerId, CancellationToken cancellationToken) =>
        db.Customers.Where(x => x.CustomerId == customerId).Select(x => x.CustomerName).SingleOrDefaultAsync(cancellationToken);

    public async Task<OrderSkuData?> GetSkuAsync(Guid skuId, CancellationToken cancellationToken) =>
        Map(await SkuQuery().SingleOrDefaultAsync(x => x.ProductSkuId == skuId, cancellationToken));

    public async Task<List<OrderSkuData>> GetSkusAsync(IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken)
    {
        var skus = await SkuQuery().Where(x => skuIds.Contains(x.ProductSkuId)).ToListAsync(cancellationToken);
        return skus.Select(sku => Map(sku)!).ToList();
    }

    public Task<Order?> GetAsync(Guid orderId, CancellationToken cancellationToken) =>
        db.Orders
            .Include(x => x.Items)
            .Include(x => x.StatusHistory)
            .Include(x => x.Notes)
            .Include(x => x.PriceAdjustments)
            .SingleOrDefaultAsync(x => x.OrderId == orderId, cancellationToken);

    public async Task<Order?> FindByClientDraftIdAsync(Guid clientDraftId, CancellationToken cancellationToken)
    {
        var id = await db.Orders.Where(x => x.ClientDraftId == clientDraftId).Select(x => (Guid?)x.OrderId).SingleOrDefaultAsync(cancellationToken);
        return id is Guid orderId ? await GetAsync(orderId, cancellationToken) : null;
    }

    public Task<Order?> GetBulkOrderAsync(Guid orderId, CancellationToken cancellationToken) =>
        db.Orders
            .AsSplitQuery()
            .Include(x => x.Items)
            .Include(x => x.StatusHistory)
            .Include(x => x.Notes)
            .Include(x => x.PriceAdjustments)
            .Include(x => x.Fulfillments).ThenInclude(x => x.Items)
            .Include(x => x.BulkAmendments).ThenInclude(x => x.Items)
            .SingleOrDefaultAsync(x => x.OrderId == orderId && x.IsBulkOrder, cancellationToken);

    public async Task LockOrderForUpdateAsync(
        Guid tenantId, Guid shopId, Guid orderId, CancellationToken cancellationToken)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = """
            SELECT order_id
            FROM orders
            WHERE tenant_id = @tenantId AND shop_id = @shopId AND order_id = @orderId
            FOR UPDATE
            """;

        AddParameter(command, "tenantId", tenantId);
        AddParameter(command, "shopId", shopId);
        AddParameter(command, "orderId", orderId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        _ = await reader.ReadAsync(cancellationToken);
    }

    public async Task<(List<OrderListData> Items, int TotalCount)> SearchAsync(
        OrderSearchCriteria criteria,
        CancellationToken cancellationToken)
    {
        var query =
            from order in db.Orders
            join mapping in db.CustomerShopMappings
                on new { order.TenantId, order.CustomerId, order.ShopId }
                equals new { mapping.TenantId, mapping.CustomerId, mapping.ShopId }
            join customer in db.Customers
                on new { mapping.TenantId, mapping.CustomerId }
                equals new { customer.TenantId, customer.CustomerId }
            select new { Order = order, Customer = customer };

        if (!string.IsNullOrWhiteSpace(criteria.OrderNumber))
        {
            var orderNumber = criteria.OrderNumber.Trim();
            query = query.Where(x => EF.Functions.ILike(x.Order.OrderNumber, $"%{EscapeLike(orderNumber)}%"));
        }
        if (!string.IsNullOrWhiteSpace(criteria.Customer))
        {
            var customer = criteria.Customer.Trim();
            query = query.Where(x => EF.Functions.ILike(x.Customer.CustomerName, $"%{EscapeLike(customer)}%"));
        }
        if (!string.IsNullOrWhiteSpace(criteria.Status))
            query = query.Where(x => x.Order.Status == criteria.Status);
        if (!string.IsNullOrWhiteSpace(criteria.PaymentStatus))
            query = query.Where(x => x.Order.PaymentStatus == criteria.PaymentStatus);
        if (criteria.IsBulkOrder is bool isBulkOrder)
            query = query.Where(x => x.Order.IsBulkOrder == isBulkOrder);
        if (criteria.FromDate is DateOnly from)
            query = query.Where(x => x.Order.CreatedAt >= new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));
        if (criteria.ToDate is DateOnly to)
            query = query.Where(x => x.Order.CreatedAt < new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));

        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(x => x.Order.CreatedAt)
            .Skip((criteria.Page - 1) * criteria.PageSize)
            .Take(criteria.PageSize)
            .Select(x => new OrderListData(x.Order, x.Customer.CustomerName))
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<List<OrderStatusHistory>> GetStatusHistoryAsync(Guid orderId, CancellationToken cancellationToken) =>
        db.OrderStatusHistory.Where(x => x.OrderId == orderId)
            .OrderBy(x => x.ChangedAt)
            .ToListAsync(cancellationToken);

    public async Task<string> NextOrderNumberAsync(
        Guid tenantId, Guid shopId, string prefix, CancellationToken cancellationToken)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = """
            INSERT INTO order_number_sequences (tenant_id, shop_id, last_value)
            VALUES (@tenantId, @shopId, 1)
            ON CONFLICT (tenant_id, shop_id)
            DO UPDATE SET last_value = order_number_sequences.last_value + 1
            RETURNING last_value
            """;

        var tenantParameter = command.CreateParameter();
        tenantParameter.ParameterName = "tenantId";
        tenantParameter.Value = tenantId;
        command.Parameters.Add(tenantParameter);
        var shopParameter = command.CreateParameter();
        shopParameter.ParameterName = "shopId";
        shopParameter.Value = shopId;
        command.Parameters.Add(shopParameter);

        var result = await command.ExecuteScalarAsync(cancellationToken);
        var next = Convert.ToInt64(result, CultureInfo.InvariantCulture);
        return $"{prefix}{next:D6}";
    }

    public async Task<IOrderTransaction> BeginTransactionAsync(CancellationToken cancellationToken)
    {
        var current = db.Database.CurrentTransaction;
        if (current is not null)
        {
            const string savepoint = "order_operation";
            if (!current.SupportsSavepoints)
                throw new InvalidOperationException("The active database transaction does not support order-operation savepoints.");
            await current.CreateSavepointAsync(savepoint, cancellationToken);
            return new OrderTransaction(current, savepoint);
        }

        return new OrderTransaction(await db.Database.BeginTransactionAsync(cancellationToken));
    }

    public Task<bool> HasActiveInvoiceAsync(Guid orderId, CancellationToken cancellationToken) =>
        db.Invoices.AnyAsync(x => x.OrderId == orderId && x.Status == InvoiceStatuses.Issued, cancellationToken);

    public Task<bool> FulfillmentHasActiveInvoiceAsync(Guid fulfillmentId, CancellationToken cancellationToken) =>
        db.InvoiceItems.AnyAsync(
            x => x.OrderFulfillmentId == fulfillmentId && x.Invoice.Status == InvoiceStatuses.Issued, cancellationToken);

    public void Add(Order order) => db.Orders.Add(order);
    public void Remove(OrderItem item) => db.OrderItems.Remove(item);
    public void Remove(OrderNote note) => db.OrderNotes.Remove(note);
    public void Remove(OrderPriceAdjustment adjustment) => db.OrderPriceAdjustments.Remove(adjustment);
    public void Add(OrderFulfillment fulfillment) => db.OrderFulfillments.Add(fulfillment);
    public void Add(BulkOrderAmendment amendment) => db.BulkOrderAmendments.Add(amendment);
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    private IQueryable<ProductSku> SkuQuery() =>
        db.ProductSkus
            .Include(x => x.Product)
            .Include(x => x.Variant)
            .Include(x => x.PackagingOption)
                .ThenInclude(x => x.SellingUnit);

    private static OrderSkuData? Map(ProductSku? sku) => sku is null
        ? null
        : new OrderSkuData(
            sku,
            sku.Product.ProductName,
            sku.Variant?.VariantName,
            sku.PackagingOption.PackagingName,
            sku.PackagingOption.SellingUnit.UnitName);

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);

    private static void AddParameter(System.Data.Common.DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private sealed class OrderTransaction(IDbContextTransaction transaction, string? savepoint = null) : IOrderTransaction
    {
        private bool completed;

        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            if (savepoint is null)
                await transaction.CommitAsync(cancellationToken);
            else
                await transaction.ReleaseSavepointAsync(savepoint, cancellationToken);
            completed = true;
        }

        public async ValueTask DisposeAsync()
        {
            if (savepoint is null)
            {
                await transaction.DisposeAsync();
                return;
            }

            if (!completed)
                await transaction.RollbackToSavepointAsync(savepoint);
        }
    }
}
