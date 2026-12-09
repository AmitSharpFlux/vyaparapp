using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Billing.DTOs;
using Vyapar.Application.Billing;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Application.Caching;

namespace Vyapar.Api.Modules.Billing;

/// <summary>
/// Per-shop payment methods. Cash, UPI, bank transfer, card and cheque are created on first use; shops can rename,
/// reorder or deactivate them and add their own. Methods are never deleted because payments reference them.
/// </summary>
public sealed class PaymentMethodService(IBillingRepository billing, BillingSupport support, PermissionGuard guard, ITenantCache cache)
{
    public async Task<IReadOnlyList<PaymentMethodResponse>> ListAsync(bool includeInactive, CancellationToken ct)
    {
        await guard.RequireAnyAsync(ct, PermissionCodes.PaymentsRecord, PermissionCodes.PaymentsView, PermissionCodes.PaymentMethodsManage);
        return await cache.GetOrCreateAsync($"payment-methods:{includeInactive}", [CacheRegion.Settings], perShop: true, async token =>
        {
            await billing.EnsureDefaultPaymentMethodsAsync(support.TenantId, support.ShopId, token);
            return (IReadOnlyList<PaymentMethodResponse>)(await billing.GetPaymentMethodsAsync(support.ShopId, token))
                .Where(x => includeInactive || x.IsActive).Select(Map).ToList();
        }, ct);
    }

    public async Task<PaymentMethodResponse> CreateAsync(CreatePaymentMethodRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.PaymentMethodsManage, ct);
        var code = request.MethodCode.Trim().ToLowerInvariant();
        var name = BillingSupport.Clean(request.MethodName)
            ?? throw new RequestValidationException(nameof(request.MethodName), "Enter the method name.");
        if (code == PaymentMethodCodes.CustomerCredit)
            throw new BusinessRuleViolationException("This code is reserved for customer credit.", "payment_method_reserved");
        await billing.EnsureDefaultPaymentMethodsAsync(support.TenantId, support.ShopId, ct);
        var existing = await billing.GetPaymentMethodsAsync(support.ShopId, ct);
        if (existing.Any(x => x.MethodCode == code))
            throw new BusinessRuleViolationException("A payment method with this code already exists.", "duplicate_payment_method");
        var method = new PaymentMethod
        {
            TenantId = support.TenantId,
            ShopId = support.ShopId,
            MethodCode = code,
            MethodName = name,
            RequiresReference = request.RequiresReference,
            SortOrder = request.SortOrder,
            CreatedAt = support.Now,
            UpdatedAt = support.Now,
        };
        billing.Add(method);
        await billing.SaveChangesAsync(ct);
        return Map(method);
    }

    public async Task<PaymentMethodResponse> UpdateAsync(Guid paymentMethodId, UpdatePaymentMethodRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.PaymentMethodsManage, ct);
        var method = await billing.GetPaymentMethodAsync(paymentMethodId, ct)
            ?? throw new ResourceNotFoundException("Payment method not found.");
        if (method.MethodCode == PaymentMethodCodes.CustomerCredit)
            throw new ResourceNotFoundException("Payment method not found.");
        var name = BillingSupport.Clean(request.MethodName)
            ?? throw new RequestValidationException(nameof(request.MethodName), "Enter the method name.");
        if (!request.IsActive && method.IsActive)
        {
            var activeCount = (await billing.GetPaymentMethodsAsync(support.ShopId, ct)).Count(x => x.IsActive);
            if (activeCount <= 1)
                throw new BusinessRuleViolationException("Keep at least one payment method active.", "last_active_payment_method");
        }
        method.MethodName = name;
        method.RequiresReference = request.RequiresReference;
        method.IsActive = request.IsActive;
        method.SortOrder = request.SortOrder;
        method.UpdatedAt = support.Now;
        await billing.SaveChangesAsync(ct);
        return Map(method);
    }

    private static PaymentMethodResponse Map(PaymentMethod x) =>
        new(x.PaymentMethodId, x.MethodCode, x.MethodName, x.RequiresReference, x.IsSystem, x.IsActive, x.SortOrder);
}
