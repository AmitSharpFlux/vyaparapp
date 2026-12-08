using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Billing.DTOs;
using Vyapar.Application.Billing;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Domain.Entities.Billing;

namespace Vyapar.Api.Modules.Billing;

/// <summary>Outstanding invoices, ageing and customer balances for the current shop.</summary>
public sealed class ReceivablesService(IBillingRepository billing, BillingSupport support, PermissionGuard guard)
{
    public async Task<OutstandingInvoicesResponse> OutstandingInvoicesAsync(OutstandingInvoicesRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InvoicesView, ct);
        var today = support.Today(await support.ShopAsync(ct));
        var (items, totals) = await billing.SearchInvoicesAsync(new InvoiceSearchCriteria(
            null, request.Customer, request.CustomerId, null, null, null, null, null,
            request.OverdueOnly ? InvoicePaymentStatuses.Overdue : null, true, today, request.Page, request.PageSize, "due_date"), ct);
        var open = await billing.GetOpenInvoiceDueAmountsAsync(request.CustomerId, request.Customer, ct);
        if (request.OverdueOnly) open = open.Where(x => x.DueDate < today).ToList();
        return new OutstandingInvoicesResponse(
            items.Select(x => BillingSupport.MapListItem(x, today)).ToList(), request.Page, request.PageSize, totals.Count,
            (int)Math.Ceiling(totals.Count / (double)request.PageSize), BillingSupport.MapTotals(totals),
            BillingSupport.Ageing(open, today));
    }

    public async Task<CustomerBalancePageResponse> CustomerBalancesAsync(CustomerBalanceListRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InvoicesView, ct);
        var today = support.Today(await support.ShopAsync(ct));
        var (items, total) = await billing.SearchCustomerBalancesAsync(
            support.ShopId, request.Customer, request.OutstandingOnly, today, request.Page, request.PageSize, ct);
        return new CustomerBalancePageResponse(items.Select(Map).ToList(), request.Page, request.PageSize, total,
            (int)Math.Ceiling(total / (double)request.PageSize));
    }

    public async Task<CustomerBalanceResponse> CustomerBalanceAsync(Guid customerId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.InvoicesView, ct);
        var today = support.Today(await support.ShopAsync(ct));
        return Map(await billing.GetCustomerBalanceAsync(support.ShopId, customerId, today, ct)
            ?? throw new ResourceNotFoundException("Customer not found in this shop."));
    }

    public async Task<CustomerPaymentSummaryResponse> CustomerSummaryAsync(Guid customerId, CancellationToken ct)
    {
        var balance = await CustomerBalanceAsync(customerId, ct);
        var today = support.Today(await support.ShopAsync(ct));
        var (open, _) = await billing.SearchInvoicesAsync(new InvoiceSearchCriteria(
            null, null, customerId, null, null, null, null, null, null, true, today, 1, 100, "due_date"), ct);
        var canViewPayments = await guard.HasAsync(PermissionCodes.PaymentsView, ct);
        IReadOnlyList<PaymentListItemResponse> recent = [];
        IReadOnlyList<PaymentListItemResponse> advances = [];
        if (canViewPayments)
        {
            recent = (await billing.SearchPaymentsAsync(new PaymentSearchCriteria(
                customerId, null, null, null, null, null, null, null, 1, 10), ct)).Items.Select(PaymentService.MapListItem).ToList();
            advances = (await billing.SearchPaymentsAsync(new PaymentSearchCriteria(
                customerId, null, null, null, null, null, null, true, 1, 50), ct)).Items.Select(PaymentService.MapListItem).ToList();
        }
        return new CustomerPaymentSummaryResponse(
            balance,
            open.Select(x => BillingSupport.MapListItem(x, today)).ToList(),
            BillingSupport.Ageing(await billing.GetOpenInvoiceDueAmountsAsync(customerId, null, ct), today),
            recent,
            advances);
    }

    private static CustomerBalanceResponse Map(CustomerBalanceData x) => new(
        x.CustomerId, x.CustomerCode, x.CustomerName, x.MobileNumber, x.OpenInvoiceCount, x.TotalInvoiced, x.TotalPaid,
        x.Outstanding, x.OverdueAmount, x.AdvanceBalance, x.Outstanding - x.AdvanceBalance - x.CreditBalance, x.OldestDueDate, x.CreditBalance);
}
