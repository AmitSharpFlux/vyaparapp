using System.Globalization;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Billing;
using Vyapar.Api.Modules.Files;
using Vyapar.Api.Modules.Returns.DTOs;
using Vyapar.Application.Billing;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Returns;
using Vyapar.Application.Storage;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Returns;

namespace Vyapar.Api.Modules.Returns;

/// <summary>
/// Creates and maintains sales returns against issued invoices. A return starts as a draft (or is submitted at once),
/// holds only quantities that are still returnable on the invoice, and never changes the invoice itself.
/// </summary>
public sealed class SalesReturnService(
    ISalesReturnRepository returns,
    IBillingRepository billing,
    ReturnSupport support,
    IFileStorageService storage,
    PermissionGuard guard)
{
    private const string ReturnNumberPrefix = "RET-";
    public const long MaxAttachmentBytes = 5 * 1024 * 1024;
    private const int MaxAttachments = 10;

    private BillingSupport Context => support.Billing;

    /// <summary>The invoice's lines with the quantity still returnable on each.</summary>
    public async Task<ReturnableInvoiceResponse> ReturnableAsync(Guid invoiceId, CancellationToken ct)
    {
        await guard.RequireAnyAsync(ct, PermissionCodes.ReturnsCreate, PermissionCodes.ReturnsView);
        var invoice = await support.RequireInvoiceAsync(invoiceId, ct);
        var returned = (await returns.GetReturnedTotalsAsync(invoiceId, null, ct)).ToDictionary(x => x.InvoiceItemId);
        return new ReturnableInvoiceResponse(
            invoice.InvoiceId, invoice.InvoiceNumber, invoice.InvoiceDate, invoice.Status, invoice.CustomerId,
            invoice.CustomerNameSnapshot, invoice.OrderId, invoice.OrderNumberSnapshot, invoice.GrandTotal, invoice.AmountPaid,
            invoice.Items.OrderBy(x => x.LineNumber).Select(x =>
            {
                var already = returned.GetValueOrDefault(x.InvoiceItemId)?.Quantity ?? 0;
                return new ReturnableLineResponse(
                    x.InvoiceItemId, x.LineNumber, x.ProductSkuId, x.ProductNameSnapshot, x.SkuCodeSnapshot, x.UnitNameSnapshot,
                    x.HsnSacCode, x.Quantity, already,
                    invoice.Status == InvoiceStatuses.Issued ? x.Quantity - already : 0,
                    x.UnitPrice, x.GstRate, x.FinalLineAmount);
            }).ToList());
    }

    public async Task<SalesReturnResponse> CreateAsync(CreateSalesReturnRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ReturnsCreate, ct);
        var reason = RequireReason(request.ReasonCode);
        if (request.InvoiceId is null == request.OrderId is null)
            throw new RequestValidationException(nameof(request.InvoiceId), "Select either the invoice or the order the goods were sold on.");
        var invoiceId = request.InvoiceId ?? await InvoiceForOrderAsync(request.OrderId!.Value, ct);
        var shop = await Context.ShopAsync(ct);

        await using var transaction = await billing.BeginTransactionAsync(ct);
        // The invoice lock serialises returns on the same invoice, so two returns cannot both take the last units.
        await billing.LockInvoicesAsync(Context.TenantId, Context.ShopId, [invoiceId], ct);
        var invoice = await support.RequireInvoiceAsync(invoiceId, ct);
        RequireIssued(invoice);
        var returnDate = ValidateDate(request.ReturnDate, invoice, Context.Today(shop), nameof(request.ReturnDate));
        var sequence = await billing.NextSequenceValueAsync(Context.TenantId, Context.ShopId, DocumentSequenceTypes.SalesReturn, "all", 1, ct);
        var salesReturn = new SalesReturn
        {
            TenantId = Context.TenantId,
            ShopId = Context.ShopId,
            ReturnNumber = ReturnNumberPrefix + sequence.ToString("D6", CultureInfo.InvariantCulture),
            CustomerId = invoice.CustomerId,
            InvoiceId = invoice.InvoiceId,
            OrderId = invoice.OrderId,
            InvoiceNumberSnapshot = invoice.InvoiceNumber,
            CustomerNameSnapshot = invoice.CustomerNameSnapshot,
            ReturnDate = returnDate,
            ReasonCode = reason,
            Remarks = BillingSupport.Clean(request.Remarks),
            CreatedByUserId = Context.UserId,
            CreatedAt = Context.Now,
            UpdatedAt = Context.Now,
        };
        var items = await support.BuildItemsAsync(salesReturn, invoice, request.Items, ct);
        ReturnSupport.ApplyTotals(salesReturn, items);
        returns.Add(salesReturn);
        foreach (var item in items) returns.Add(item);
        support.History(salesReturn, "created", null, BillingSupport.Clean(request.Remarks));
        // Lines are accepted only on a draft (database rule), so the return is saved as a draft before it is submitted.
        await returns.SaveChangesAsync(ct);
        if (request.Submit)
        {
            Submit(salesReturn, null);
            await returns.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
        return await support.MapAsync(salesReturn.SalesReturnId, ct);
    }

    /// <summary>Replaces a draft's date, reason, remarks and lines.</summary>
    public async Task<SalesReturnResponse> UpdateAsync(Guid salesReturnId, UpdateSalesReturnRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ReturnsCreate, ct);
        var reason = RequireReason(request.ReasonCode);
        var shop = await Context.ShopAsync(ct);
        await using var transaction = await billing.BeginTransactionAsync(ct);
        var salesReturn = await support.LockAsync(salesReturnId, ct);
        ReturnSupport.RequireStatus(salesReturn, "edited", SalesReturnStatuses.Draft);
        await billing.LockInvoicesAsync(Context.TenantId, Context.ShopId, [salesReturn.InvoiceId], ct);
        var invoice = await support.RequireInvoiceAsync(salesReturn.InvoiceId, ct);
        RequireIssued(invoice);
        salesReturn.ReturnDate = ValidateDate(request.ReturnDate, invoice, Context.Today(shop), nameof(request.ReturnDate));
        salesReturn.ReasonCode = reason;
        salesReturn.Remarks = BillingSupport.Clean(request.Remarks);
        var items = await support.BuildItemsAsync(salesReturn, invoice, request.Items, ct);
        foreach (var existing in salesReturn.Items.ToList()) returns.Remove(existing);
        await returns.SaveChangesAsync(ct);
        foreach (var item in items) returns.Add(item);
        ReturnSupport.ApplyTotals(salesReturn, items);
        support.History(salesReturn, "updated", salesReturn.Status, null);
        await returns.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await support.MapAsync(salesReturnId, ct);
    }

    public async Task<SalesReturnResponse> SubmitAsync(Guid salesReturnId, SalesReturnRemarkRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ReturnsCreate, ct);
        await using var transaction = await billing.BeginTransactionAsync(ct);
        var salesReturn = await support.LockAsync(salesReturnId, ct);
        ReturnSupport.RequireStatus(salesReturn, "submitted", SalesReturnStatuses.Draft);
        var invoice = await support.RequireInvoiceAsync(salesReturn.InvoiceId, ct);
        RequireIssued(invoice);
        Submit(salesReturn, BillingSupport.Clean(request.Remark));
        await returns.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await support.MapAsync(salesReturnId, ct);
    }

    /// <summary>Cancels a return that has not been settled. Its quantities become returnable again.</summary>
    public async Task<SalesReturnResponse> CancelAsync(Guid salesReturnId, SalesReturnReasonRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ReturnsCreate, ct);
        var reason = BillingSupport.Clean(request.Reason)
            ?? throw new RequestValidationException(nameof(request.Reason), "A cancellation reason is required.");
        await using var transaction = await billing.BeginTransactionAsync(ct);
        var salesReturn = await support.LockAsync(salesReturnId, ct);
        ReturnSupport.RequireStatus(salesReturn, "cancelled",
            SalesReturnStatuses.Draft, SalesReturnStatuses.PendingApproval, SalesReturnStatuses.Approved);
        if (salesReturn.Resolutions.Count > 0 || await returns.GetCreditNoteForReturnAsync(salesReturnId, ct) is not null)
            throw new BusinessRuleViolationException(
                "A credit note, refund, credit or replacement has been issued for this return, so it cannot be cancelled.",
                "return_already_settled");
        var previous = salesReturn.Status;
        salesReturn.Status = SalesReturnStatuses.Cancelled;
        salesReturn.CancelledAt = Context.Now;
        salesReturn.CancelledByUserId = Context.UserId;
        salesReturn.CancellationReason = reason;
        support.History(salesReturn, "cancelled", previous, reason);
        await returns.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await support.MapAsync(salesReturnId, ct);
    }

    public async Task<SalesReturnResponse> GetAsync(Guid salesReturnId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.ReturnsView, ct);
        return await support.MapAsync(salesReturnId, ct);
    }

    public async Task<SalesReturnPageResponse> SearchAsync(SalesReturnListRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ReturnsView, ct);
        if (request.FromDate > request.ToDate)
            throw new RequestValidationException(nameof(request.FromDate), "Start date must not be after end date.");
        var (items, total, amount) = await returns.SearchAsync(new SalesReturnSearchCriteria(
            request.Number, request.Customer, request.CustomerId, request.InvoiceId, request.OrderId, request.Status,
            request.FromDate, request.ToDate, request.Page, request.PageSize), ct);
        return new SalesReturnPageResponse(items.Select(ReturnSupport.MapListItem).ToList(), request.Page, request.PageSize, total,
            (int)Math.Ceiling(total / (double)request.PageSize), amount);
    }

    public async Task<IReadOnlyList<SalesReturnListItemResponse>> InvoiceHistoryAsync(Guid invoiceId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.ReturnsView, ct);
        _ = await support.RequireInvoiceAsync(invoiceId, ct);
        return (await returns.GetInvoiceReturnsAsync(invoiceId, ct)).Select(ReturnSupport.MapListItem).ToList();
    }

    public async Task<SalesReturnPageResponse> CustomerHistoryAsync(Guid customerId, int page, int pageSize, CancellationToken ct)
    {
        if (!await billing.CustomerBelongsToShopAsync(customerId, Context.ShopId, ct))
            throw new ResourceNotFoundException("Customer not found in this shop.");
        return await SearchAsync(new SalesReturnListRequest { CustomerId = customerId, Page = page, PageSize = pageSize }, ct);
    }

    /// <summary>Adds a photo or document (PNG, JPEG, WebP or PDF, up to 5 MB, 10 per return), stored privately.</summary>
    public async Task<SalesReturnResponse> AddAttachmentAsync(
        Guid salesReturnId, string fileName, long length, Stream content, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(content);
        await guard.RequireAsync(PermissionCodes.ReturnsCreate, ct);
        var (contentType, extension) = await ValidateAttachmentAsync(fileName, length, content, ct);
        await using var transaction = await billing.BeginTransactionAsync(ct);
        var salesReturn = await support.LockAsync(salesReturnId, ct);
        ReturnSupport.RequireStatus(salesReturn, "given attachments",
            SalesReturnStatuses.Draft, SalesReturnStatuses.PendingApproval, SalesReturnStatuses.Approved);
        if (salesReturn.Attachments.Count >= MaxAttachments)
            throw new BusinessRuleViolationException($"A return can have at most {MaxAttachments} attachments.", "too_many_attachments");
        var attachmentId = Guid.CreateVersion7();
        var key = string.Create(CultureInfo.InvariantCulture,
            $"{IFileStorageService.PrivatePrefix}tenants/{salesReturn.TenantId:D}/shops/{salesReturn.ShopId:D}/returns/{salesReturn.SalesReturnId:D}/{attachmentId:N}{extension}");
        await storage.SaveAsync(key, content, contentType, ct);
        var safeName = Path.GetFileName(fileName ?? string.Empty).Trim();
        returns.Add(new SalesReturnAttachment
        {
            SalesReturnAttachmentId = attachmentId,
            TenantId = salesReturn.TenantId,
            ShopId = salesReturn.ShopId,
            SalesReturnId = salesReturn.SalesReturnId,
            StorageKey = key,
            FileName = safeName.Length == 0 ? "attachment" + extension : safeName[..Math.Min(safeName.Length, 255)],
            ContentType = contentType,
            SizeBytes = length,
            UploadedByUserId = Context.UserId,
            UploadedAt = Context.Now,
        });
        support.History(salesReturn, "attachment_added", salesReturn.Status, safeName);
        await returns.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await support.MapAsync(salesReturnId, ct);
    }

    public sealed record AttachmentFile(Stream Content, string ContentType, string FileName);

    public async Task<AttachmentFile> GetAttachmentAsync(Guid salesReturnId, Guid attachmentId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.ReturnsView, ct);
        var salesReturn = await support.RequireAsync(salesReturnId, ct);
        var attachment = salesReturn.Attachments.SingleOrDefault(x => x.SalesReturnAttachmentId == attachmentId)
            ?? throw new ResourceNotFoundException("Attachment not found.");
        var stream = await storage.OpenReadAsync(attachment.StorageKey, ct)
            ?? throw new ResourceNotFoundException("The attachment file is missing.");
        return new AttachmentFile(stream, attachment.ContentType, attachment.FileName);
    }

    private void Submit(SalesReturn salesReturn, string? remark)
    {
        if (salesReturn.TotalAmount <= 0)
            throw new BusinessRuleViolationException("A return must have a value to be submitted.", "return_without_value");
        var previous = salesReturn.Status;
        salesReturn.Status = SalesReturnStatuses.PendingApproval;
        salesReturn.SubmittedAt = Context.Now;
        support.History(salesReturn, "submitted", previous, remark);
    }

    private async Task<Guid> InvoiceForOrderAsync(Guid orderId, CancellationToken ct)
    {
        var invoices = (await billing.GetOrderInvoicesAsync(orderId, ct)).Where(x => x.Status == InvoiceStatuses.Issued).ToList();
        return invoices.Count switch
        {
            0 => throw new BusinessRuleViolationException(
                "This order has no issued invoice. Goods can be returned only after they are invoiced.", "order_not_invoiced"),
            1 => invoices[0].InvoiceId,
            _ => throw new BusinessRuleViolationException(
                "This order has several invoices. Select the invoice the goods were billed on.", "order_has_multiple_invoices",
                new { invoices = invoices.Select(x => new { x.InvoiceId, x.InvoiceNumber }) }),
        };
    }

    private static void RequireIssued(Invoice invoice)
    {
        if (invoice.Status != InvoiceStatuses.Issued)
            throw new BusinessRuleViolationException($"Invoice {invoice.InvoiceNumber} is cancelled; nothing can be returned against it.",
                "invoice_cancelled");
    }

    private static string RequireReason(string? reasonCode)
    {
        var reason = (reasonCode ?? string.Empty).Trim().ToLowerInvariant();
        if (!SalesReturnReasons.All.Contains(reason))
            throw new RequestValidationException(nameof(reasonCode), "Select a valid return reason.");
        return reason;
    }

    internal static DateOnly ValidateDate(DateOnly? requested, Invoice invoice, DateOnly today, string field)
    {
        var date = requested ?? today;
        if (date > today) throw new RequestValidationException(field, "The date cannot be in the future.");
        if (date < invoice.InvoiceDate) throw new RequestValidationException(field, "The date cannot be before the invoice date.");
        return date;
    }

    private static async Task<(string ContentType, string Extension)> ValidateAttachmentAsync(
        string fileName, long length, Stream content, CancellationToken ct)
    {
        if (length <= 0) throw new RequestValidationException("file", "The file is empty.");
        if (length > MaxAttachmentBytes)
            throw new RequestValidationException("file", $"Attachments must be {MaxAttachmentBytes / 1024 / 1024} MB or smaller.");
        if (!content.CanSeek) throw new InvalidOperationException("Attachment stream must be seekable.");
        var header = new byte[5];
        var read = await content.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
        content.Position = 0;
        if (read == 5 && header.AsSpan().SequenceEqual("%PDF-"u8))
        {
            if (!string.Equals(Path.GetExtension(fileName ?? string.Empty), ".pdf", StringComparison.OrdinalIgnoreCase))
                throw new RequestValidationException("file", "The file extension does not match the document content.");
            return ("application/pdf", ".pdf");
        }
        var image = await ImageUploadValidator.ValidateAsync(fileName ?? string.Empty, length, content, MaxAttachmentBytes, "attachment", ct);
        return (image.ContentType, image.Extension);
    }
}
