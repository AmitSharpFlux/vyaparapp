using System.Text.Json;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Application.Billing;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Storage;
using Vyapar.Domain.Entities.Billing;

namespace Vyapar.Api.Modules.Billing;

/// <summary>
/// Renders invoice PDFs from the stored invoice snapshots and keeps them in file storage under a private key.
/// A stored PDF is reused while the invoice's document version is unchanged; a payment or cancellation bumps
/// the version so the next download renders a fresh copy. Earlier files are kept.
/// </summary>
public sealed partial class InvoicePdfService(
    IBillingRepository billing,
    IFileStorageService storage,
    IInvoicePdfRenderer renderer,
    BillingSupport support,
    PermissionGuard guard,
    ILogger<InvoicePdfService> logger)
{
    public sealed record InvoicePdf(Stream Content, string FileName);

    public async Task<InvoicePdf> GetAsync(Guid invoiceId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.InvoicesView, ct);
        var invoice = await billing.GetInvoiceAsync(invoiceId, ct) ?? throw new ResourceNotFoundException("Invoice not found.");
        var fileName = FileName(invoice);
        if (invoice.PdfStorageKey is string key && invoice.PdfDocumentVersion == invoice.DocumentVersion
            && await storage.OpenReadAsync(key, ct) is Stream stored)
            return new InvoicePdf(stored, fileName);

        var bytes = await RenderAsync(invoice, ct);
        var storageKey = string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{IFileStorageService.PrivatePrefix}tenants/{invoice.TenantId:D}/shops/{invoice.ShopId:D}/invoices/{invoice.InvoiceId:D}/v{invoice.DocumentVersion}-{Guid.NewGuid():N}.pdf");
        using (var content = new MemoryStream(bytes, writable: false))
            await storage.SaveAsync(storageKey, content, "application/pdf", ct);
        invoice.PdfStorageKey = storageKey;
        invoice.PdfDocumentVersion = invoice.DocumentVersion;
        invoice.PdfGeneratedAt = support.Now;
        await billing.SaveChangesAsync(ct);
        return new InvoicePdf(new MemoryStream(bytes, writable: false), fileName);
    }

    internal async Task<byte[]> RenderAsync(Invoice invoice, CancellationToken ct)
    {
        var allocations = await billing.GetInvoiceAllocationsAsync(invoice.InvoiceId, ct);
        var reversed = allocations.Where(x => x.Allocation.ReversesAllocationId is not null)
            .Select(x => x.Allocation.ReversesAllocationId!.Value).ToHashSet();
        var seller = Party(invoice.ShopSnapshotJson, isSeller: true);
        var buyer = Party(invoice.CustomerSnapshotJson, isSeller: false);
        var today = support.Today(await support.ShopAsync(ct));
        var status = InvoiceMath.EffectivePaymentStatus(invoice.PaymentStatus, invoice.DueDate, today);
        var document = new InvoiceDocument(
            invoice.InvoiceNumber, invoice.InvoiceDate, invoice.DueDate, invoice.PaymentTerms, invoice.OrderNumberSnapshot,
            invoice.CurrencyCode, invoice.PlaceOfSupplyState, invoice.Status == InvoiceStatuses.Cancelled, invoice.CancellationReason,
            seller, buyer, DeliveryAddress(invoice.DeliveryAddressSnapshot),
            invoice.ShowLogo ? await LogoAsync(invoice.ShopSnapshotJson, ct) : null,
            invoice.Items.OrderBy(x => x.LineNumber).Select(x => new InvoiceLineDocument(
                x.LineNumber, x.ProductNameSnapshot,
                string.Join(" · ", new[] { x.SkuCodeSnapshot, x.VariantSnapshot, x.PackagingSnapshot }.Where(v => !string.IsNullOrWhiteSpace(v))),
                x.HsnSacCode, x.Quantity, x.UnitNameSnapshot, x.UnitPrice, x.DiscountAmount, x.TaxableAmount, x.GstRate,
                x.TaxAmount, x.FinalLineAmount)).ToList(),
            BillingSupport.GstBreakdown(invoice.Items).Where(x => x.TaxAmount > 0 || x.GstRate > 0).Select(x => new InvoiceTaxSummaryDocument(
                x.HsnSacCode, x.GstRate, x.TaxableAmount, x.CgstAmount, x.SgstAmount, x.IgstAmount, x.TaxAmount)).ToList(),
            invoice.Adjustments.OrderBy(x => x.CreatedAt).Select(x => new InvoiceAdjustmentDocument(x.Description, x.Amount)).ToList(),
            invoice.Subtotal, invoice.DiscountAmount, invoice.TaxableAmount, invoice.CgstAmount, invoice.SgstAmount,
            invoice.IgstAmount, invoice.TaxAmount, invoice.GrandTotal, invoice.AmountPaid, invoice.OutstandingAmount,
            StatusLabel(status), IndianAmountInWords.Convert(invoice.GrandTotal, invoice.CurrencyCode),
            allocations.Where(x => x.Allocation.ReversesAllocationId is null && !reversed.Contains(x.Allocation.PaymentAllocationId))
                .Select(x => new InvoicePaymentDocument(x.Payment.PaymentDate, x.Payment.PaymentNumber, x.Payment.MethodNameSnapshot,
                    x.Payment.ReferenceNumber, x.Allocation.Amount)).ToList(),
            invoice.PaymentInstructions, invoice.Notes, invoice.TermsAndConditions, invoice.FooterText, support.Now);
        return renderer.Render(document);
    }

    /// <summary>Renders a credit note with the invoice layout: parties from the credited invoice, lines and GST from the note.</summary>
    internal async Task<byte[]> RenderCreditNoteAsync(Vyapar.Domain.Entities.Returns.CreditNote note, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(note);
        var lines = note.Items.OrderBy(x => x.LineNumber).ToList();
        var document = new InvoiceDocument(
            note.CreditNoteNumber, note.CreditNoteDate, note.CreditNoteDate, null, string.Empty,
            note.CurrencyCode, note.PlaceOfSupplyState, false, null,
            Party(note.ShopSnapshotJson, isSeller: true), Party(note.CustomerSnapshotJson, isSeller: false), null,
            note.ShowLogo ? await LogoAsync(note.ShopSnapshotJson, ct) : null,
            lines.Select(x => new InvoiceLineDocument(
                x.LineNumber, x.ProductNameSnapshot, x.SkuCodeSnapshot, x.HsnSacCode, x.Quantity, x.UnitNameSnapshot, x.UnitPrice,
                0, x.TaxableAmount, x.GstRate, x.TaxAmount, x.TotalAmount)).ToList(),
            lines.Where(x => x.TaxAmount > 0 || x.GstRate > 0).GroupBy(x => (x.HsnSacCode, x.GstRate))
                .OrderBy(x => x.Key.GstRate).ThenBy(x => x.Key.HsnSacCode, StringComparer.Ordinal)
                .Select(x => new InvoiceTaxSummaryDocument(x.Key.HsnSacCode, x.Key.GstRate, x.Sum(i => i.TaxableAmount),
                    x.Sum(i => i.CgstAmount), x.Sum(i => i.SgstAmount), x.Sum(i => i.IgstAmount), x.Sum(i => i.TaxAmount))).ToList(),
            [],
            note.TaxableAmount, 0, note.TaxableAmount, note.CgstAmount, note.SgstAmount, note.IgstAmount, note.TaxAmount,
            note.TotalAmount, 0, 0, string.Empty, IndianAmountInWords.Convert(note.TotalAmount, note.CurrencyCode), [],
            null, null, null, note.FooterText, support.Now,
            new InvoiceCreditNoteDocument(note.InvoiceNumberSnapshot, note.InvoiceDateSnapshot, note.ReturnNumberSnapshot, note.Reason,
                note.GstTreatment == Vyapar.Domain.Entities.Returns.ReturnGstTreatments.ReverseGst));
        return renderer.Render(document);
    }

    private async Task<byte[]?> LogoAsync(string shopSnapshotJson, CancellationToken ct)
    {
        using var json = JsonDocument.Parse(shopSnapshotJson);
        if (!json.RootElement.TryGetProperty("logoStorageKey", out var keyElement) || keyElement.GetString() is not string key)
            return null;
        try
        {
            await using var stream = await storage.OpenReadAsync(key, ct);
            if (stream is null) return null;
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, ct);
            return buffer.ToArray();
        }
        catch (ArgumentException ex)
        {
            // A logo replaced or removed since the invoice was issued is left out rather than failing the download.
            LogoUnreadable(logger, ex, key);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Invoice logo {StorageKey} could not be read.")]
    private static partial void LogoUnreadable(ILogger logger, Exception exception, string storageKey);

    private static InvoicePartyDocument Party(string json, bool isSeller)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        string? Get(string name) => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;
        var lines = isSeller
            ? new[] { Get("address"), Join(", ", Get("city"), Get("state"), Get("pincode")), Get("country") }
            : [Get("addressLine1"), Get("addressLine2"), Join(", ", Get("city"), Get("state"), Get("pinCode")), Get("country")];
        return new InvoicePartyDocument(
            Get("name") ?? string.Empty,
            isSeller ? Get("legalName") : Get("companyName"),
            lines.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).ToList(),
            Get("gstin"), Get("pan"), isSeller ? Get("phone") : Get("mobile"), Get("email"), Get("state"),
            isSeller ? null : Get("customerCode"));
    }

    private static string? DeliveryAddress(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object) return null;
        var parts = document.RootElement.EnumerateObject()
            .Where(x => x.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(x.Value.GetString())
                && !x.Name.Contains("id", StringComparison.OrdinalIgnoreCase))
            .Select(x => x.Value.GetString()!.Trim());
        var text = string.Join(", ", parts);
        return text.Length == 0 ? null : text;
    }

    private static string StatusLabel(string status) => status switch
    {
        InvoicePaymentStatuses.PartiallyPaid => "Partially paid",
        InvoicePaymentStatuses.Paid => "Paid",
        InvoicePaymentStatuses.Overdue => "Overdue",
        InvoicePaymentStatuses.Cancelled => "Cancelled",
        _ => "Unpaid",
    };

    private static string FileName(Invoice invoice)
    {
        var safe = new string(invoice.InvoiceNumber.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '-').ToArray());
        return $"Invoice-{safe}.pdf";
    }

    private static string? Join(string separator, params string?[] values)
    {
        var text = string.Join(separator, values.Where(x => !string.IsNullOrWhiteSpace(x)));
        return text.Length == 0 ? null : text;
    }
}
