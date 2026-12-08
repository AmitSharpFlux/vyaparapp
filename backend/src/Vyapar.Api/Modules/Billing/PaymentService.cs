using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Billing.DTOs;
using Vyapar.Api.Modules.Returns;
using Vyapar.Application.Billing;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Returns;

namespace Vyapar.Api.Modules.Billing;

/// <summary>
/// Records payments and their allocations to invoices. Every operation runs in one transaction with the
/// affected payment and invoice rows locked; allocations are append-only and corrections are reversal rows.
/// </summary>
public sealed class PaymentService(
    IBillingRepository billing,
    BillingSupport support,
    PermissionGuard guard,
    CustomerCreditLedger creditLedger)
{
    private const string PaymentNumberPrefix = "PAY-";

    /// <summary>Records a payment for one invoice. The amount may not exceed the invoice's outstanding amount.</summary>
    public async Task<PaymentResponse> RecordForInvoiceAsync(Guid invoiceId, InvoicePaymentRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.PaymentsRecord, ct);
        var invoice = (await billing.GetInvoicesAsync([invoiceId], ct)).SingleOrDefault()
            ?? throw new ResourceNotFoundException("Invoice not found.");
        return await RecordAsync(new RecordPaymentRequest
        {
            CustomerId = invoice.CustomerId,
            PaymentMethodId = request.PaymentMethodId,
            Amount = request.Amount,
            PaymentDate = request.PaymentDate,
            ReferenceNumber = request.ReferenceNumber,
            Notes = request.Notes,
            ReceivedByUserId = request.ReceivedByUserId,
            Allocations = [new PaymentAllocationRequest { InvoiceId = invoiceId, Amount = request.Amount }],
            AllowAdvance = false,
        }, ct);
    }

    public async Task<PaymentResponse> RecordAsync(RecordPaymentRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.PaymentsRecord, ct);
        BillingSupport.RequireMoney(request.Amount, nameof(request.Amount));
        if (request.Allocations.Count > 50)
            throw new RequestValidationException(nameof(request.Allocations), "Allocate to at most 50 invoices at once.");
        if (request.Allocations.Select(x => x.InvoiceId).Distinct().Count() != request.Allocations.Count)
            throw new RequestValidationException(nameof(request.Allocations), "List each invoice once.");
        foreach (var allocation in request.Allocations) BillingSupport.RequireMoney(allocation.Amount, nameof(allocation.Amount));
        var allocated = request.Allocations.Sum(x => x.Amount);
        if (allocated > request.Amount)
            throw new RequestValidationException(nameof(request.Allocations), "Allocations cannot exceed the payment amount.");
        if (allocated < request.Amount && !request.AllowAdvance)
            throw new BusinessRuleViolationException(
                "The payment is more than the amount allocated to invoices. Allocate the full amount, or record the excess as an advance.",
                "unallocated_requires_advance", new { amount = request.Amount, allocated, unallocated = request.Amount - allocated });

        var shop = await support.ShopAsync(ct);
        var today = support.Today(shop);
        var paymentDate = request.PaymentDate ?? today;
        if (paymentDate > today)
            throw new RequestValidationException(nameof(request.PaymentDate), "The payment date cannot be in the future.");
        if (!await billing.CustomerBelongsToShopAsync(request.CustomerId, shop.ShopId, ct))
            throw new ResourceNotFoundException("Customer not found in this shop.");
        var receivedBy = request.ReceivedByUserId ?? support.UserId;
        if (receivedBy != support.UserId && !await billing.TenantMemberIsActiveAsync(receivedBy, ct))
            throw new RequestValidationException(nameof(request.ReceivedByUserId), "The receiving user must be an active member of this business.");
        var reference = BillingSupport.Clean(request.ReferenceNumber);

        await using var transaction = await billing.BeginTransactionAsync(ct);
        await billing.EnsureDefaultPaymentMethodsAsync(support.TenantId, shop.ShopId, ct);
        var method = await billing.GetPaymentMethodAsync(request.PaymentMethodId, ct)
            ?? throw new ResourceNotFoundException("Payment method not found.");
        if (method.MethodCode == PaymentMethodCodes.CustomerCredit)
            throw new BusinessRuleViolationException(
                "Customer credit is applied from the customer's credit balance, not recorded as a payment.", "payment_method_reserved");
        if (!method.IsActive)
            throw new BusinessRuleViolationException($"The payment method {method.MethodName} is inactive.", "payment_method_inactive");
        if (method.RequiresReference && reference is null)
            throw new RequestValidationException(nameof(request.ReferenceNumber), $"A reference number is required for {method.MethodName} payments.");

        var invoiceIds = request.Allocations.Select(x => x.InvoiceId).ToList();
        await billing.LockInvoicesAsync(support.TenantId, shop.ShopId, invoiceIds, ct);
        var invoices = (await billing.GetInvoicesAsync(invoiceIds, ct)).ToDictionary(x => x.InvoiceId);
        foreach (var allocation in request.Allocations)
        {
            if (!invoices.TryGetValue(allocation.InvoiceId, out var invoice))
                throw new ResourceNotFoundException("Invoice not found.");
            EnsureAllocatable(invoice, request.CustomerId, allocation.Amount);
        }

        var sequence = await billing.NextSequenceValueAsync(
            support.TenantId, shop.ShopId, DocumentSequenceTypes.Payment, "all", 1, ct);
        var payment = new Payment
        {
            TenantId = support.TenantId,
            ShopId = shop.ShopId,
            CustomerId = request.CustomerId,
            PaymentNumber = PaymentNumberPrefix + sequence.ToString("D6", System.Globalization.CultureInfo.InvariantCulture),
            PaymentMethodId = method.PaymentMethodId,
            MethodCodeSnapshot = method.MethodCode,
            MethodNameSnapshot = method.MethodName,
            CurrencyCode = (shop.Setting?.CurrencyCode ?? "INR").Trim().ToUpperInvariant(),
            Amount = request.Amount,
            AllocatedAmount = allocated,
            UnallocatedAmount = request.Amount - allocated,
            IsAdvance = allocated < request.Amount,
            PaymentDate = paymentDate,
            ReferenceNumber = reference,
            Notes = BillingSupport.Clean(request.Notes),
            ReceivedByUserId = receivedBy,
            RecordedByUserId = support.UserId,
            RecordedAt = support.Now,
        };
        billing.Add(payment);
        foreach (var allocation in request.Allocations)
        {
            var invoice = invoices[allocation.InvoiceId];
            billing.Add(NewAllocation(payment, invoice, allocation.Amount, null, null));
            support.ApplyPayment(invoice, allocation.Amount,
                $"Payment {payment.PaymentNumber} ({method.MethodName}) of {allocation.Amount:0.00} received.");
        }

        await billing.SaveChangesAsync(ct);
        await support.SyncOrderPaymentStatusAsync(invoices.Values.Select(x => x.OrderId), ct);
        await billing.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetCoreAsync(payment.PaymentId, ct);
    }

    /// <summary>Allocates part of a payment's unallocated (advance) amount to an invoice of the same customer.</summary>
    public async Task<PaymentResponse> AllocateAsync(Guid paymentId, AllocatePaymentRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.PaymentsRecord, ct);
        BillingSupport.RequireMoney(request.Amount, nameof(request.Amount));
        await using var transaction = await billing.BeginTransactionAsync(ct);
        await billing.LockPaymentAsync(support.TenantId, support.ShopId, paymentId, ct);
        await billing.LockInvoicesAsync(support.TenantId, support.ShopId, [request.InvoiceId], ct);
        var payment = await RequirePaymentAsync(paymentId, ct);
        if (payment.Status != PaymentStatuses.Recorded)
            throw new BusinessRuleViolationException("A reversed payment cannot be allocated.", "payment_reversed");
        if (request.Amount > payment.UnallocatedAmount)
            throw new BusinessRuleViolationException(
                $"Only {payment.UnallocatedAmount:0.00} of payment {payment.PaymentNumber} is unallocated.", "allocation_exceeds_unallocated",
                new { payment.UnallocatedAmount });
        var invoice = (await billing.GetInvoicesAsync([request.InvoiceId], ct)).SingleOrDefault()
            ?? throw new ResourceNotFoundException("Invoice not found.");
        EnsureAllocatable(invoice, payment.CustomerId, request.Amount);

        billing.Add(NewAllocation(payment, invoice, request.Amount, null, null));
        payment.AllocatedAmount += request.Amount;
        payment.UnallocatedAmount -= request.Amount;
        support.ApplyPayment(invoice, request.Amount, $"Advance from payment {payment.PaymentNumber} of {request.Amount:0.00} allocated.");
        await billing.SaveChangesAsync(ct);
        await support.SyncOrderPaymentStatusAsync([invoice.OrderId], ct);
        await billing.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetCoreAsync(paymentId, ct);
    }

    /// <summary>
    /// Reverses one allocation: a negative allocation row is added, the invoice's paid amount drops and the money
    /// returns to the payment's unallocated (advance) balance. The original row is kept.
    /// </summary>
    public async Task<PaymentResponse> ReverseAllocationAsync(Guid paymentId, Guid allocationId, ReversalRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.PaymentsReverse, ct);
        var reason = RequireReason(request.Reason);
        await using var transaction = await billing.BeginTransactionAsync(ct);
        await billing.LockPaymentAsync(support.TenantId, support.ShopId, paymentId, ct);
        var payment = await RequirePaymentAsync(paymentId, ct);
        var allocation = payment.Allocations.SingleOrDefault(x => x.PaymentAllocationId == allocationId)
            ?? throw new ResourceNotFoundException("Allocation not found on this payment.");
        if (payment.MethodCodeSnapshot == PaymentMethodCodes.CustomerCredit)
            throw new BusinessRuleViolationException(
                "Customer credit applied to an invoice is undone by reversing the whole payment, which restores the credit.",
                "customer_credit_allocation_reversal");
        if (allocation.ReversesAllocationId is not null || payment.Allocations.Any(x => x.ReversesAllocationId == allocationId))
            throw new BusinessRuleViolationException("This allocation has already been reversed.", "allocation_already_reversed");
        await billing.LockInvoicesAsync(support.TenantId, support.ShopId, [allocation.InvoiceId], ct);
        var invoice = (await billing.GetInvoicesAsync([allocation.InvoiceId], ct)).Single();
        ReverseAllocation(payment, allocation, invoice, reason);
        await billing.SaveChangesAsync(ct);
        await support.SyncOrderPaymentStatusAsync([invoice.OrderId], ct);
        await billing.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetCoreAsync(paymentId, ct);
    }

    /// <summary>
    /// Reverses a whole payment (for example a bounced cheque or a recording mistake): every active allocation is
    /// reversed and the payment is marked reversed with the reason. Nothing is deleted.
    /// </summary>
    public async Task<PaymentResponse> ReversePaymentAsync(Guid paymentId, ReversalRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.PaymentsReverse, ct);
        var reason = RequireReason(request.Reason);
        await using var transaction = await billing.BeginTransactionAsync(ct);
        await billing.LockPaymentAsync(support.TenantId, support.ShopId, paymentId, ct);
        var payment = await RequirePaymentAsync(paymentId, ct);
        if (payment.Status == PaymentStatuses.Reversed)
            throw new BusinessRuleViolationException("This payment is already reversed.", "payment_already_reversed");
        // Credit writers lock the customer's ledger before invoices; keep the same order here.
        if (payment.MethodCodeSnapshot == PaymentMethodCodes.CustomerCredit) await creditLedger.LockAsync(payment.CustomerId, ct);
        var active = ActiveAllocations(payment).ToList();
        var invoiceIds = active.Select(x => x.InvoiceId).Distinct().ToList();
        await billing.LockInvoicesAsync(support.TenantId, support.ShopId, invoiceIds, ct);
        var invoices = (await billing.GetInvoicesAsync(invoiceIds, ct)).ToDictionary(x => x.InvoiceId);
        foreach (var allocation in active) ReverseAllocation(payment, allocation, invoices[allocation.InvoiceId], reason);
        payment.Status = PaymentStatuses.Reversed;
        payment.ReversedAt = support.Now;
        payment.ReversedByUserId = support.UserId;
        payment.ReversalReason = reason;
        if (payment.MethodCodeSnapshot == PaymentMethodCodes.CustomerCredit)
        {
            // The credit used by this payment goes back to the customer's credit balance.
            await creditLedger.AppendAsync(payment.CustomerId, CustomerCreditTransactionTypes.Restored, payment.Amount,
                new CustomerCreditLedger.CreditLinks(PaymentId: payment.PaymentId,
                    InvoiceId: active.Select(x => (Guid?)x.InvoiceId).FirstOrDefault()),
                $"Payment {payment.PaymentNumber} reversed: {reason}", ct);
        }
        await billing.SaveChangesAsync(ct);
        await support.SyncOrderPaymentStatusAsync(invoices.Values.Select(x => x.OrderId), ct);
        await billing.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetCoreAsync(paymentId, ct);
    }

    /// <summary>
    /// Records customer credit used to pay a locked invoice: a fully allocated payment with the reserved
    /// <c>customer_credit</c> method. The caller holds the transaction and the invoice lock and writes the ledger entry.
    /// </summary>
    internal async Task<Payment> RecordCustomerCreditAsync(Invoice invoice, decimal amount, string? notes, CancellationToken ct)
    {
        EnsureAllocatable(invoice, invoice.CustomerId, amount);
        await billing.EnsureDefaultPaymentMethodsAsync(support.TenantId, support.ShopId, ct);
        var method = await billing.GetPaymentMethodByCodeAsync(PaymentMethodCodes.CustomerCredit, ct)
            ?? throw new InvalidOperationException("The customer credit payment method is missing.");
        var shop = await support.ShopAsync(ct);
        var sequence = await billing.NextSequenceValueAsync(
            support.TenantId, shop.ShopId, DocumentSequenceTypes.Payment, "all", 1, ct);
        var payment = new Payment
        {
            TenantId = support.TenantId,
            ShopId = shop.ShopId,
            CustomerId = invoice.CustomerId,
            PaymentNumber = PaymentNumberPrefix + sequence.ToString("D6", System.Globalization.CultureInfo.InvariantCulture),
            PaymentMethodId = method.PaymentMethodId,
            MethodCodeSnapshot = method.MethodCode,
            MethodNameSnapshot = method.MethodName,
            CurrencyCode = invoice.CurrencyCode,
            Amount = amount,
            AllocatedAmount = amount,
            UnallocatedAmount = 0,
            IsAdvance = false,
            PaymentDate = support.Today(shop),
            Notes = notes,
            ReceivedByUserId = support.UserId,
            RecordedByUserId = support.UserId,
            RecordedAt = support.Now,
        };
        billing.Add(payment);
        billing.Add(NewAllocation(payment, invoice, amount, null, null));
        support.ApplyPayment(invoice, amount, $"Customer credit of {amount:0.00} applied (payment {payment.PaymentNumber}).");
        return payment;
    }

    public async Task<PaymentResponse> GetAsync(Guid paymentId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.PaymentsView, ct);
        return await GetCoreAsync(paymentId, ct);
    }

    public async Task<PaymentPageResponse> SearchAsync(PaymentListRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.PaymentsView, ct);
        if (request.FromDate > request.ToDate)
            throw new RequestValidationException(nameof(request.FromDate), "Start date must not be after end date.");
        var (items, total, amount) = await billing.SearchPaymentsAsync(new PaymentSearchCriteria(
            request.CustomerId, request.Customer, request.InvoiceId, request.PaymentMethodId, request.Status,
            request.FromDate, request.ToDate, request.HasUnallocated, request.Page, request.PageSize), ct);
        return new PaymentPageResponse(
            items.Select(MapListItem).ToList(), request.Page, request.PageSize, total,
            (int)Math.Ceiling(total / (double)request.PageSize), amount);
    }

    internal static PaymentListItemResponse MapListItem(PaymentListData x) => new(
        x.Payment.PaymentId, x.Payment.PaymentNumber, x.Payment.CustomerId, x.CustomerName, x.Payment.MethodNameSnapshot,
        x.Payment.Amount, x.Payment.AllocatedAmount, x.Payment.UnallocatedAmount, x.Payment.PaymentDate,
        x.Payment.ReferenceNumber, x.Payment.Status, x.Payment.RecordedAt);

    private void ReverseAllocation(Payment payment, PaymentAllocation allocation, Invoice invoice, string reason)
    {
        billing.Add(NewAllocation(payment, invoice, -allocation.Amount, allocation.PaymentAllocationId, reason));
        payment.AllocatedAmount -= allocation.Amount;
        payment.UnallocatedAmount += allocation.Amount;
        support.ApplyPayment(invoice, -allocation.Amount,
            $"Payment {payment.PaymentNumber} allocation of {allocation.Amount:0.00} reversed: {reason}");
    }

    private static IEnumerable<PaymentAllocation> ActiveAllocations(Payment payment)
    {
        var reversed = payment.Allocations.Where(x => x.ReversesAllocationId is not null)
            .Select(x => x.ReversesAllocationId!.Value).ToHashSet();
        return payment.Allocations.Where(x => x.ReversesAllocationId is null && !reversed.Contains(x.PaymentAllocationId));
    }

    private PaymentAllocation NewAllocation(Payment payment, Invoice invoice, decimal amount, Guid? reverses, string? reason) => new()
    {
        TenantId = payment.TenantId,
        ShopId = payment.ShopId,
        PaymentId = payment.PaymentId,
        InvoiceId = invoice.InvoiceId,
        CustomerId = payment.CustomerId,
        Amount = amount,
        ReversesAllocationId = reverses,
        Reason = reason,
        CreatedByUserId = support.UserId,
        CreatedAt = support.Now,
    };

    private static void EnsureAllocatable(Invoice invoice, Guid customerId, decimal amount)
    {
        if (invoice.CustomerId != customerId)
            throw new BusinessRuleViolationException(
                $"Invoice {invoice.InvoiceNumber} belongs to a different customer.", "invoice_customer_mismatch");
        if (invoice.Status != InvoiceStatuses.Issued)
            throw new BusinessRuleViolationException($"Invoice {invoice.InvoiceNumber} is cancelled.", "invoice_cancelled");
        if (amount > invoice.OutstandingAmount)
            throw new BusinessRuleViolationException(
                $"The amount exceeds the outstanding {invoice.OutstandingAmount:0.00} on invoice {invoice.InvoiceNumber}.",
                "payment_exceeds_outstanding", new { invoice.InvoiceId, invoice.InvoiceNumber, invoice.OutstandingAmount });
    }

    private async Task<Payment> RequirePaymentAsync(Guid paymentId, CancellationToken ct) =>
        await billing.GetPaymentAsync(paymentId, ct) ?? throw new ResourceNotFoundException("Payment not found.");

    private async Task<PaymentResponse> GetCoreAsync(Guid paymentId, CancellationToken ct)
    {
        var payment = await RequirePaymentAsync(paymentId, ct);
        var customer = await billing.GetCustomerAsync(payment.CustomerId, ct);
        var invoiceNumbers = (await billing.GetInvoicesAsync(payment.Allocations.Select(x => x.InvoiceId).Distinct().ToList(), ct))
            .ToDictionary(x => x.InvoiceId, x => x.InvoiceNumber);
        var names = await billing.GetUserNamesAsync([payment.ReceivedByUserId], ct);
        var reversed = payment.Allocations.Where(x => x.ReversesAllocationId is not null)
            .Select(x => x.ReversesAllocationId!.Value).ToHashSet();
        return new PaymentResponse(
            payment.PaymentId, payment.PaymentNumber, payment.CustomerId, customer?.CustomerName ?? string.Empty,
            payment.PaymentMethodId, payment.MethodCodeSnapshot, payment.MethodNameSnapshot, payment.CurrencyCode,
            payment.Amount, payment.AllocatedAmount, payment.UnallocatedAmount, payment.PaymentDate, payment.ReferenceNumber,
            payment.Notes, payment.IsAdvance, payment.Status, payment.ReceivedByUserId, names.GetValueOrDefault(payment.ReceivedByUserId),
            payment.RecordedByUserId, payment.RecordedAt, payment.ReversedByUserId, payment.ReversedAt, payment.ReversalReason,
            payment.Allocations.OrderBy(x => x.CreatedAt).Select(x => new PaymentAllocationResponse(
                x.PaymentAllocationId, x.InvoiceId, invoiceNumbers.GetValueOrDefault(x.InvoiceId) ?? string.Empty, x.Amount,
                x.ReversesAllocationId, reversed.Contains(x.PaymentAllocationId), x.Reason, x.CreatedByUserId, x.CreatedAt)).ToList());
    }

    private static string RequireReason(string? reason) =>
        BillingSupport.Clean(reason) ?? throw new RequestValidationException(nameof(reason), "A reason is required for a reversal.");
}
