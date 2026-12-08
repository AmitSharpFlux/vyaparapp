using System.Globalization;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Billing;
using Vyapar.Api.Modules.Returns.DTOs;
using Vyapar.Application.Billing;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Returns;
using Vyapar.Application.Storage;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Returns;

namespace Vyapar.Api.Modules.Returns;

/// <summary>
/// GST credit notes for approved returns. Lines and tax come from the return lines, which were derived from the
/// original invoice's line and tax snapshots; nothing is recalculated from current rates, and the invoice is not
/// changed. A <c>value_only</c> return gets a credit note for the full value without reducing GST.
/// </summary>
public sealed class CreditNoteService(
    ISalesReturnRepository returns,
    IBillingRepository billing,
    ReturnSupport support,
    InvoiceNumberingService numbering,
    InvoicePdfService invoicePdfs,
    IFileStorageService storage,
    PermissionGuard guard)
{
    private BillingSupport Context => support.Billing;

    public async Task<CreditNoteResponse> IssueAsync(Guid salesReturnId, IssueCreditNoteRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ReturnsResolve, ct);
        await using var transaction = await billing.BeginTransactionAsync(ct);
        var salesReturn = await support.LockAsync(salesReturnId, ct);
        ReturnSupport.RequireStatus(salesReturn, "credited", SalesReturnStatuses.Approved);
        if (await returns.GetCreditNoteForReturnAsync(salesReturnId, ct) is not null)
            throw new BusinessRuleViolationException("A credit note has already been issued for this return.", "credit_note_exists");
        var note = await IssueCoreAsync(salesReturn, request.CreditNoteDate, ct);
        await returns.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetCoreAsync(note.CreditNoteId, ct);
    }

    /// <summary>The return's credit note, issuing it now (dated today) if it does not exist yet. Caller holds the return lock.</summary>
    internal async Task<CreditNote> EnsureAsync(SalesReturn salesReturn, CancellationToken ct) =>
        await returns.GetCreditNoteForReturnAsync(salesReturn.SalesReturnId, ct)
        ?? await IssueCoreAsync(salesReturn, null, ct);

    public async Task<CreditNoteResponse> GetAsync(Guid creditNoteId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.ReturnsView, ct);
        return await GetCoreAsync(creditNoteId, ct);
    }

    public async Task<CreditNoteResponse> GetForReturnAsync(Guid salesReturnId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.ReturnsView, ct);
        var note = await returns.GetCreditNoteForReturnAsync(salesReturnId, ct)
            ?? throw new ResourceNotFoundException("No credit note has been issued for this return.");
        return await GetCoreAsync(note.CreditNoteId, ct);
    }

    public async Task<IReadOnlyList<CreditNoteSummaryResponse>> ForInvoiceAsync(Guid invoiceId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.ReturnsView, ct);
        return (await returns.GetCreditNotesForInvoiceAsync(invoiceId, ct)).Select(x => new CreditNoteSummaryResponse(
            x.CreditNoteId, x.CreditNoteNumber, x.CreditNoteDate, x.GstTreatment, x.TaxableAmount, x.TaxAmount, x.TotalAmount)).ToList();
    }

    public sealed record CreditNotePdf(Stream Content, string FileName);

    /// <summary>The credit note PDF, rendered once and then served from private storage.</summary>
    public async Task<CreditNotePdf> PdfAsync(Guid creditNoteId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.ReturnsView, ct);
        var note = await returns.GetCreditNoteAsync(creditNoteId, ct) ?? throw new ResourceNotFoundException("Credit note not found.");
        var safe = new string(note.CreditNoteNumber.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '-').ToArray());
        var fileName = $"CreditNote-{safe}.pdf";
        if (note.PdfStorageKey is string key && note.PdfDocumentVersion == note.DocumentVersion
            && await storage.OpenReadAsync(key, ct) is Stream stored)
            return new CreditNotePdf(stored, fileName);

        var bytes = await invoicePdfs.RenderCreditNoteAsync(note, ct);
        var storageKey = string.Create(CultureInfo.InvariantCulture,
            $"{IFileStorageService.PrivatePrefix}tenants/{note.TenantId:D}/shops/{note.ShopId:D}/credit-notes/{note.CreditNoteId:D}/v{note.DocumentVersion}-{Guid.NewGuid():N}.pdf");
        using (var content = new MemoryStream(bytes, writable: false))
            await storage.SaveAsync(storageKey, content, "application/pdf", ct);
        note.PdfStorageKey = storageKey;
        note.PdfDocumentVersion = note.DocumentVersion;
        note.PdfGeneratedAt = Context.Now;
        await returns.SaveChangesAsync(ct);
        return new CreditNotePdf(new MemoryStream(bytes, writable: false), fileName);
    }

    private async Task<CreditNote> IssueCoreAsync(SalesReturn salesReturn, DateOnly? requestedDate, CancellationToken ct)
    {
        var invoice = await support.RequireInvoiceAsync(salesReturn.InvoiceId, ct);
        if (invoice.Status != InvoiceStatuses.Issued)
            throw new BusinessRuleViolationException($"Invoice {invoice.InvoiceNumber} is cancelled.", "invoice_cancelled");
        var shop = await Context.ShopAsync(ct);
        var date = SalesReturnService.ValidateDate(requestedDate, invoice, Context.Today(shop), "creditNoteDate");
        var number = await numbering.NextCreditNoteAsync(shop, date, ct);
        var valueOnly = salesReturn.GstTreatment == ReturnGstTreatments.ValueOnly;
        var invoiceLines = invoice.Items.ToDictionary(x => x.InvoiceItemId);
        var note = new CreditNote
        {
            TenantId = salesReturn.TenantId,
            ShopId = salesReturn.ShopId,
            CreditNoteNumber = number.InvoiceNumber,
            SequenceKey = number.PeriodKey,
            SequenceNumber = number.SequenceNumber,
            FinancialYear = number.FinancialYear,
            SalesReturnId = salesReturn.SalesReturnId,
            InvoiceId = invoice.InvoiceId,
            OrderId = invoice.OrderId,
            CustomerId = invoice.CustomerId,
            InvoiceNumberSnapshot = invoice.InvoiceNumber,
            InvoiceDateSnapshot = invoice.InvoiceDate,
            ReturnNumberSnapshot = salesReturn.ReturnNumber,
            CreditNoteDate = date,
            Reason = "Sales return: " + ReturnSupport.Label(salesReturn.ReasonCode),
            GstTreatment = salesReturn.GstTreatment,
            PlaceOfSupplyState = invoice.PlaceOfSupplyState,
            CurrencyCode = invoice.CurrencyCode,
            // The parties exactly as they appeared on the invoice being credited.
            ShopSnapshotJson = invoice.ShopSnapshotJson,
            CustomerSnapshotJson = invoice.CustomerSnapshotJson,
            ShowLogo = invoice.ShowLogo,
            FooterText = invoice.FooterText,
            CreatedByUserId = Context.UserId,
            CreatedAt = Context.Now,
        };
        var lineNumber = 0;
        foreach (var item in salesReturn.Items.OrderBy(x => invoiceLines.GetValueOrDefault(x.InvoiceItemId)?.LineNumber ?? 0))
        {
            var taxable = valueOnly ? item.TotalAmount : item.TaxableAmount;
            note.Items.Add(new CreditNoteItem
            {
                TenantId = note.TenantId,
                ShopId = note.ShopId,
                CreditNoteId = note.CreditNoteId,
                SalesReturnItemId = item.SalesReturnItemId,
                InvoiceItemId = item.InvoiceItemId,
                LineNumber = ++lineNumber,
                ProductNameSnapshot = item.ProductNameSnapshot,
                SkuCodeSnapshot = item.SkuCodeSnapshot,
                UnitNameSnapshot = item.UnitNameSnapshot,
                HsnSacCode = item.HsnSacCode,
                Quantity = item.Quantity,
                UnitPrice = valueOnly ? decimal.Round(item.TotalAmount / item.Quantity, 2, MidpointRounding.AwayFromZero) : item.UnitPrice,
                TaxableAmount = taxable,
                GstRate = valueOnly ? 0 : item.GstRate,
                IsTaxExempt = item.IsTaxExempt,
                CgstAmount = valueOnly ? 0 : item.CgstAmount,
                SgstAmount = valueOnly ? 0 : item.SgstAmount,
                IgstAmount = valueOnly ? 0 : item.IgstAmount,
                TaxAmount = valueOnly ? 0 : item.TaxAmount,
                TotalAmount = item.TotalAmount,
                TaxSnapshotJson = item.TaxSnapshotJson,
            });
        }
        note.TaxableAmount = note.Items.Sum(x => x.TaxableAmount);
        note.CgstAmount = note.Items.Sum(x => x.CgstAmount);
        note.SgstAmount = note.Items.Sum(x => x.SgstAmount);
        note.IgstAmount = note.Items.Sum(x => x.IgstAmount);
        note.TaxAmount = note.CgstAmount + note.SgstAmount + note.IgstAmount;
        note.TotalAmount = note.TaxableAmount + note.TaxAmount;
        if (note.TotalAmount != salesReturn.TotalAmount)
            throw new InvalidOperationException("Credit note total does not match the return total.");
        returns.Add(note);
        support.History(salesReturn, "credit_note_issued", salesReturn.Status, $"Credit note {note.CreditNoteNumber}");
        return note;
    }

    private async Task<CreditNoteResponse> GetCoreAsync(Guid creditNoteId, CancellationToken ct)
    {
        var note = await returns.GetCreditNoteAsync(creditNoteId, ct) ?? throw new ResourceNotFoundException("Credit note not found.");
        return new CreditNoteResponse(
            note.CreditNoteId, note.CreditNoteNumber, note.FinancialYear, note.CreditNoteDate, note.SalesReturnId, note.ReturnNumberSnapshot,
            note.InvoiceId, note.InvoiceNumberSnapshot, note.InvoiceDateSnapshot, note.CustomerId, note.Reason, note.GstTreatment,
            note.PlaceOfSupplyState, note.CurrencyCode, BillingSupport.ParseJson(note.ShopSnapshotJson)!.Value,
            BillingSupport.ParseJson(note.CustomerSnapshotJson)!.Value, note.TaxableAmount, note.CgstAmount, note.SgstAmount,
            note.IgstAmount, note.TaxAmount, note.TotalAmount, IndianAmountInWords.Convert(note.TotalAmount, note.CurrencyCode),
            note.CreatedByUserId, note.CreatedAt,
            note.Items.OrderBy(x => x.LineNumber).Select(x => new CreditNoteItemResponse(
                x.CreditNoteItemId, x.LineNumber, x.InvoiceItemId, x.ProductNameSnapshot, x.SkuCodeSnapshot, x.UnitNameSnapshot,
                x.HsnSacCode, x.Quantity, x.UnitPrice, x.TaxableAmount, x.GstRate, x.IsTaxExempt, x.CgstAmount, x.SgstAmount,
                x.IgstAmount, x.TaxAmount, x.TotalAmount, BillingSupport.ParseJson(x.TaxSnapshotJson))).ToList());
    }
}
