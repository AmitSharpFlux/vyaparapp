using System.Text.Json;
using Microsoft.Extensions.Options;
using Vyapar.Api.Configuration;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Billing.DTOs;
using Vyapar.Application.Billing;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Api.Modules.Billing;

/// <summary>
/// Invoice numbering: <c>prefix + sequence + separator + financial-year suffix</c>, e.g. <c>INV-1000-26</c>.
/// Numbers come from an atomic per-shop, per-period counter; a new financial year starts its own counter.
/// </summary>
public sealed class InvoiceNumberingService(
    IBillingRepository billing,
    BillingSupport support,
    PermissionGuard guard,
    IOptions<ShopDefaultsOptions> shopDefaults)
{
    public sealed record IssuedNumber(string InvoiceNumber, string PeriodKey, long SequenceNumber, string FinancialYear);

    public async Task<InvoiceNumberingResponse> GetAsync(CancellationToken ct)
    {
        await guard.RequireAnyAsync(ct, PermissionCodes.InvoicesView, PermissionCodes.InvoiceNumberingManage);
        var shop = await support.ShopAsync(ct);
        var settings = await SettingsAsync(shop, ct);
        return await MapAsync(settings, support.Today(shop), ct);
    }

    public async Task<InvoiceNumberingResponse> UpdateAsync(UpdateInvoiceNumberingRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InvoiceNumberingManage, ct);
        var reason = BillingSupport.Clean(request.Reason)
            ?? throw new RequestValidationException(nameof(request.Reason), "A reason is required to change invoice numbering.");
        if (!InvoiceNumberSuffixModes.IsKnown(request.SuffixMode))
            throw new RequestValidationException(nameof(request.SuffixMode), "Unknown suffix mode.");
        var customSuffix = BillingSupport.Clean(request.CustomSuffix)?.ToUpperInvariant();
        if (request.SuffixMode == InvoiceNumberSuffixModes.Custom && customSuffix is null)
            throw new RequestValidationException(nameof(request.CustomSuffix), "Enter the custom suffix.");
        if (request.ResetEveryFinancialYear && request.SuffixMode is InvoiceNumberSuffixModes.None or InvoiceNumberSuffixModes.Custom)
            throw new RequestValidationException(nameof(request.SuffixMode),
                "Numbers that restart every financial year need a financial-year suffix, otherwise invoice numbers would repeat.");
        var prefix = (request.Prefix ?? string.Empty).Trim().ToUpperInvariant();
        if (prefix.Length == 0 && request.SuffixMode == InvoiceNumberSuffixModes.None && request.MinimumDigits == 0)
            throw new RequestValidationException(nameof(request.Prefix), "Use a prefix, suffix or minimum digits so invoice numbers are recognisable.");

        await using var transaction = await billing.BeginTransactionAsync(ct);
        var shop = await support.ShopAsync(ct);
        var settings = await SettingsAsync(shop, ct);
        await billing.LockNumberSettingAsync(settings.TenantId, settings.ShopId, ct);
        var previous = Snapshot(settings);
        settings.Prefix = prefix;
        settings.MinimumDigits = request.MinimumDigits;
        settings.SuffixMode = request.SuffixMode;
        settings.CustomSuffix = request.SuffixMode == InvoiceNumberSuffixModes.Custom ? customSuffix : null;
        settings.SuffixSeparator = request.SuffixSeparator ?? string.Empty;
        settings.FinancialYearStartMonth = request.FinancialYearStartMonth;
        settings.ResetEveryFinancialYear = request.ResetEveryFinancialYear;
        settings.StartingNumber = request.StartingNumber;
        settings.UpdatedByUserId = support.UserId;
        settings.UpdatedAt = support.Now;
        billing.Add(new InvoiceNumberingAudit
        {
            TenantId = settings.TenantId,
            ShopId = settings.ShopId,
            Action = InvoiceNumberingActions.SettingsUpdated,
            PreviousValuesJson = previous,
            NewValuesJson = Snapshot(settings),
            Reason = reason,
            ChangedByUserId = support.UserId,
            ChangedAt = support.Now,
        });
        await billing.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await MapAsync(settings, support.Today(shop), ct);
    }

    /// <summary>
    /// Sets the next number of a financial-year period. The number must be above every number already issued in
    /// that period, so a reset can never produce a duplicate.
    /// </summary>
    public async Task<InvoiceNumberingResponse> ResetAsync(ResetInvoiceSequenceRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InvoiceNumberingManage, ct);
        var reason = BillingSupport.Clean(request.Reason)
            ?? throw new RequestValidationException(nameof(request.Reason), "A reason is required to reset the invoice sequence.");
        if (request.NextNumber < 1)
            throw new RequestValidationException(nameof(request.NextNumber), "The next number must be at least 1.");

        await using var transaction = await billing.BeginTransactionAsync(ct);
        var shop = await support.ShopAsync(ct);
        var settings = await SettingsAsync(shop, ct);
        await billing.LockNumberSettingAsync(settings.TenantId, settings.ShopId, ct);
        var today = support.Today(shop);
        var currentYear = FinancialYear.For(today, settings.FinancialYearStartMonth);
        var periodKey = InvoiceNumberFormatter.PeriodKey(settings, currentYear);
        if (BillingSupport.Clean(request.FinancialYear) is string label)
        {
            if (!settings.ResetEveryFinancialYear)
                throw new RequestValidationException(nameof(request.FinancialYear),
                    "This shop uses one continuous sequence; omit the financial year.");
            var requested = ParseYear(label, settings.FinancialYearStartMonth);
            if (requested.StartYear > currentYear.StartYear + 1 || requested.StartYear < currentYear.StartYear - 1)
                throw new RequestValidationException(nameof(request.FinancialYear), "Only the previous, current or next financial year can be reset.");
            periodKey = requested.Label;
        }

        var highest = await billing.HighestIssuedSequenceNumberAsync(settings.ShopId, periodKey, ct);
        if (highest is long issued && request.NextNumber <= issued)
            throw new BusinessRuleViolationException(
                $"Invoice number {issued} has already been issued in {periodKey}. The next number must be greater than {issued}.",
                "sequence_reset_conflict", new { periodKey, highestIssued = issued });
        var previousLast = await billing.GetSequenceLastValueAsync(settings.ShopId, DocumentSequenceTypes.Invoice, periodKey, ct);
        await billing.SetSequenceLastValueAsync(
            settings.TenantId, settings.ShopId, DocumentSequenceTypes.Invoice, periodKey, request.NextNumber - 1, ct);
        billing.Add(new InvoiceNumberingAudit
        {
            TenantId = settings.TenantId,
            ShopId = settings.ShopId,
            Action = InvoiceNumberingActions.SequenceReset,
            PeriodKey = periodKey,
            PreviousValuesJson = JsonSerializer.Serialize(new { nextNumber = previousLast is long last ? last + 1 : (long?)null }, BillingSupport.JsonOptions),
            NewValuesJson = JsonSerializer.Serialize(new { nextNumber = request.NextNumber }, BillingSupport.JsonOptions),
            Reason = reason,
            ChangedByUserId = support.UserId,
            ChangedAt = support.Now,
        });
        await billing.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await MapAsync(settings, today, ct);
    }

    /// <summary>Draws the next number for an invoice dated <paramref name="invoiceDate"/>. Call inside the issuing transaction.</summary>
    internal async Task<IssuedNumber> NextAsync(Shop shop, DateOnly invoiceDate, CancellationToken ct)
    {
        await EnsureSettingsAsync(shop, ct);
        await billing.ShareLockNumberSettingAsync(shop.TenantId, shop.ShopId, ct);
        var settings = await SettingsAsync(shop, ct);
        var year = FinancialYear.For(invoiceDate, settings.FinancialYearStartMonth);
        var periodKey = InvoiceNumberFormatter.PeriodKey(settings, year);
        var number = await billing.NextSequenceValueAsync(
            settings.TenantId, settings.ShopId, DocumentSequenceTypes.Invoice, periodKey, settings.StartingNumber, ct);
        return new IssuedNumber(InvoiceNumberFormatter.Format(settings, year, number), periodKey, number, year.Label);
    }

    public const string CreditNotePrefix = "CN-";

    /// <summary>
    /// Next credit note number: the shop's invoice format (digits, suffix, financial-year reset) with the prefix
    /// <c>CN-</c> and its own sequence starting at 1, e.g. <c>CN-1-26</c>.
    /// </summary>
    internal async Task<IssuedNumber> NextCreditNoteAsync(Shop shop, DateOnly creditNoteDate, CancellationToken ct)
    {
        await EnsureSettingsAsync(shop, ct);
        await billing.ShareLockNumberSettingAsync(shop.TenantId, shop.ShopId, ct);
        var settings = await SettingsAsync(shop, ct);
        var year = FinancialYear.For(creditNoteDate, settings.FinancialYearStartMonth);
        var periodKey = InvoiceNumberFormatter.PeriodKey(settings, year);
        var number = await billing.NextSequenceValueAsync(
            settings.TenantId, settings.ShopId, DocumentSequenceTypes.CreditNote, periodKey, 1, ct);
        var formatted = InvoiceNumberFormatter.Format(settings, year, number);
        return new IssuedNumber(CreditNotePrefix + formatted[settings.Prefix.Length..], periodKey, number, year.Label);
    }

    private async Task<InvoiceNumberSetting> SettingsAsync(Shop shop, CancellationToken ct)
    {
        if (await billing.GetNumberSettingAsync(shop.ShopId, ct) is InvoiceNumberSetting existing) return existing;
        await EnsureSettingsAsync(shop, ct);
        return await billing.GetNumberSettingAsync(shop.ShopId, ct)
            ?? throw new InvalidOperationException("Invoice numbering settings could not be created.");
    }

    // Shops get default numbering on first use. The insert is idempotent, so concurrent first invoices do not collide.
    private Task EnsureSettingsAsync(Shop shop, CancellationToken ct) =>
        billing.EnsureNumberSettingAsync(shop.TenantId, shop.ShopId,
            shopDefaults.Value.InvoicePrefix.Trim().ToUpperInvariant(), support.Now, ct);

    private async Task<InvoiceNumberingResponse> MapAsync(InvoiceNumberSetting settings, DateOnly today, CancellationToken ct)
    {
        var year = FinancialYear.For(today, settings.FinancialYearStartMonth);
        var periodKey = InvoiceNumberFormatter.PeriodKey(settings, year);
        var last = await billing.GetSequenceLastValueAsync(settings.ShopId, DocumentSequenceTypes.Invoice, periodKey, ct);
        var next = last is long value ? value + 1 : settings.StartingNumber;
        var audit = await billing.GetNumberingAuditAsync(settings.ShopId, 20, ct);
        var names = await billing.GetUserNamesAsync(audit.Select(x => x.ChangedByUserId).Distinct().ToList(), ct);
        return new InvoiceNumberingResponse(
            settings.Prefix, settings.MinimumDigits, settings.SuffixMode, settings.CustomSuffix, settings.SuffixSeparator,
            settings.FinancialYearStartMonth, settings.ResetEveryFinancialYear, settings.StartingNumber,
            year.Label, periodKey, next, InvoiceNumberFormatter.Format(settings, year, next), last,
            settings.UpdatedByUserId is null ? null : settings.UpdatedAt,
            audit.Select(x => new InvoiceNumberingAuditResponse(
                x.InvoiceNumberingAuditId, x.Action, x.PeriodKey, BillingSupport.ParseJson(x.PreviousValuesJson),
                BillingSupport.ParseJson(x.NewValuesJson)!.Value, x.Reason, x.ChangedByUserId,
                names.GetValueOrDefault(x.ChangedByUserId), x.ChangedAt)).ToList());
    }

    private static FinancialYear ParseYear(string label, int startMonth)
    {
        var startYearText = label.Length >= 4 ? label[..4] : label;
        if (!int.TryParse(startYearText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var startYear)
            || startYear is < 2000 or > 2200)
            throw new RequestValidationException("financialYear", "Use a financial-year label such as 2026-27.");
        var year = new FinancialYear(startYear, startMonth);
        if (!string.Equals(year.Label, label, StringComparison.Ordinal))
            throw new RequestValidationException("financialYear", $"Use the financial-year label {year.Label}.");
        return year;
    }

    private static string Snapshot(InvoiceNumberSetting settings) => JsonSerializer.Serialize(new
    {
        settings.Prefix,
        settings.MinimumDigits,
        settings.SuffixMode,
        settings.CustomSuffix,
        settings.SuffixSeparator,
        settings.FinancialYearStartMonth,
        settings.ResetEveryFinancialYear,
        settings.StartingNumber,
    }, BillingSupport.JsonOptions);
}
