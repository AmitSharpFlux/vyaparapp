using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Returns.DTOs;
using Vyapar.Application.Common.Exceptions;

namespace Vyapar.Api.Modules.Returns;

[ApiController, Authorize, Route("api/v1")]
public sealed class SalesReturnController(
    SalesReturnService returns,
    SalesReturnApprovalService approvals,
    SalesReturnResolutionService resolutions,
    RefundService refunds,
    CreditNoteService creditNotes) : ControllerBase
{
    private const long AttachmentRequestLimit = SalesReturnService.MaxAttachmentBytes + (256 * 1024);

    /// <summary>The invoice's lines with the quantity still returnable on each.</summary>
    [HttpGet("invoices/{invoiceId:guid}/returnable")]
    public async Task<ActionResult<ReturnableInvoiceResponse>> Returnable(Guid invoiceId, CancellationToken ct) =>
        Ok(await returns.ReturnableAsync(invoiceId, ct));

    [HttpPost("returns")]
    public async Task<ActionResult<SalesReturnResponse>> Create(CreateSalesReturnRequest request, CancellationToken ct)
    {
        var created = await returns.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { salesReturnId = created.SalesReturnId }, created);
    }

    [HttpGet("returns")]
    public async Task<ActionResult<SalesReturnPageResponse>> Search([FromQuery] SalesReturnListRequest request, CancellationToken ct) =>
        Ok(await returns.SearchAsync(request, ct));

    [HttpGet("returns/{salesReturnId:guid}")]
    public async Task<ActionResult<SalesReturnResponse>> Get(Guid salesReturnId, CancellationToken ct) =>
        Ok(await returns.GetAsync(salesReturnId, ct));

    [HttpPut("returns/{salesReturnId:guid}")]
    public async Task<ActionResult<SalesReturnResponse>> Update(Guid salesReturnId, UpdateSalesReturnRequest request, CancellationToken ct) =>
        Ok(await returns.UpdateAsync(salesReturnId, request, ct));

    [HttpPost("returns/{salesReturnId:guid}/submit")]
    public async Task<ActionResult<SalesReturnResponse>> Submit(Guid salesReturnId, SalesReturnRemarkRequest request, CancellationToken ct) =>
        Ok(await returns.SubmitAsync(salesReturnId, request, ct));

    [HttpPost("returns/{salesReturnId:guid}/approve")]
    public async Task<ActionResult<SalesReturnResponse>> Approve(Guid salesReturnId, ApproveSalesReturnRequest request, CancellationToken ct) =>
        Ok(await approvals.ApproveAsync(salesReturnId, request, ct));

    [HttpPost("returns/{salesReturnId:guid}/reject")]
    public async Task<ActionResult<SalesReturnResponse>> Reject(Guid salesReturnId, SalesReturnReasonRequest request, CancellationToken ct) =>
        Ok(await approvals.RejectAsync(salesReturnId, request, ct));

    [HttpPost("returns/{salesReturnId:guid}/cancel")]
    public async Task<ActionResult<SalesReturnResponse>> Cancel(Guid salesReturnId, SalesReturnReasonRequest request, CancellationToken ct) =>
        Ok(await returns.CancelAsync(salesReturnId, request, ct));

    [HttpPost("returns/{salesReturnId:guid}/refunds")]
    public async Task<ActionResult<SalesReturnResponse>> Refund(Guid salesReturnId, ReturnRefundRequest request, CancellationToken ct) =>
        Ok(await refunds.RefundAsync(salesReturnId, request, ct));

    [HttpPost("returns/{salesReturnId:guid}/customer-credit")]
    public async Task<ActionResult<SalesReturnResponse>> IssueCredit(Guid salesReturnId, ReturnCustomerCreditRequest request, CancellationToken ct) =>
        Ok(await resolutions.IssueCreditAsync(salesReturnId, request, ct));

    [HttpPost("returns/{salesReturnId:guid}/replacements")]
    public async Task<ActionResult<SalesReturnResponse>> Replace(Guid salesReturnId, CreateReplacementRequest request, CancellationToken ct) =>
        Ok(await resolutions.CreateReplacementAsync(salesReturnId, request, ct));

    [HttpPost("returns/{salesReturnId:guid}/stock-dispositions")]
    public async Task<ActionResult<SalesReturnResponse>> Dispose(Guid salesReturnId, RecordStockDispositionRequest request, CancellationToken ct) =>
        Ok(await resolutions.RecordDispositionAsync(salesReturnId, request, ct));

    [HttpPost("returns/{salesReturnId:guid}/complete")]
    public async Task<ActionResult<SalesReturnResponse>> Complete(Guid salesReturnId, SalesReturnRemarkRequest request, CancellationToken ct) =>
        Ok(await resolutions.CompleteAsync(salesReturnId, request, ct));

    /// <summary>Uploads a photo or document (PNG, JPEG, WebP or PDF up to 5 MB).</summary>
    [HttpPost("returns/{salesReturnId:guid}/attachments"), RequestSizeLimit(AttachmentRequestLimit),
     RequestFormLimits(MultipartBodyLengthLimit = AttachmentRequestLimit)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<SalesReturnResponse>> Upload(Guid salesReturnId, IFormFile? file, CancellationToken ct)
    {
        if (file is null) throw new RequestValidationException("file", "Select a file to upload.");
        await using var content = new MemoryStream();
        await file.CopyToAsync(content, ct);
        content.Position = 0;
        return Ok(await returns.AddAttachmentAsync(salesReturnId, file.FileName, file.Length, content, ct));
    }

    [HttpGet("returns/{salesReturnId:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> Attachment(Guid salesReturnId, Guid attachmentId, CancellationToken ct)
    {
        var file = await returns.GetAttachmentAsync(salesReturnId, attachmentId, ct);
        Response.Headers.CacheControl = "private, no-store";
        return File(file.Content, file.ContentType, file.FileName);
    }

    /// <summary>Issues the return's credit note explicitly (it is also issued automatically by the first refund, credit or replacement).</summary>
    [HttpPost("returns/{salesReturnId:guid}/credit-note")]
    public async Task<ActionResult<CreditNoteResponse>> IssueCreditNote(Guid salesReturnId, IssueCreditNoteRequest request, CancellationToken ct)
    {
        var note = await creditNotes.IssueAsync(salesReturnId, request, ct);
        return CreatedAtAction(nameof(CreditNote), new { creditNoteId = note.CreditNoteId }, note);
    }

    [HttpGet("returns/{salesReturnId:guid}/credit-note")]
    public async Task<ActionResult<CreditNoteResponse>> ReturnCreditNote(Guid salesReturnId, CancellationToken ct) =>
        Ok(await creditNotes.GetForReturnAsync(salesReturnId, ct));

    [HttpGet("credit-notes/{creditNoteId:guid}")]
    public async Task<ActionResult<CreditNoteResponse>> CreditNote(Guid creditNoteId, CancellationToken ct) =>
        Ok(await creditNotes.GetAsync(creditNoteId, ct));

    /// <summary>The credit note PDF. <c>?inline=true</c> displays it in the browser instead of downloading.</summary>
    [HttpGet("credit-notes/{creditNoteId:guid}/pdf")]
    public async Task<IActionResult> CreditNotePdf(Guid creditNoteId, [FromQuery] bool inline, CancellationToken ct)
    {
        var pdf = await creditNotes.PdfAsync(creditNoteId, ct);
        Response.Headers.CacheControl = "private, no-store";
        if (inline)
        {
            Response.Headers.ContentDisposition = $"inline; filename=\"{pdf.FileName}\"";
            return File(pdf.Content, "application/pdf");
        }
        return File(pdf.Content, "application/pdf", pdf.FileName);
    }

    [HttpGet("invoices/{invoiceId:guid}/returns")]
    public async Task<ActionResult<IReadOnlyList<SalesReturnListItemResponse>>> InvoiceReturns(Guid invoiceId, CancellationToken ct) =>
        Ok(await returns.InvoiceHistoryAsync(invoiceId, ct));

    [HttpGet("invoices/{invoiceId:guid}/credit-notes")]
    public async Task<ActionResult<IReadOnlyList<CreditNoteSummaryResponse>>> InvoiceCreditNotes(Guid invoiceId, CancellationToken ct) =>
        Ok(await creditNotes.ForInvoiceAsync(invoiceId, ct));

    [HttpGet("customers/{customerId:guid}/returns")]
    public async Task<ActionResult<SalesReturnPageResponse>> CustomerReturns(
        Guid customerId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Ok(await returns.CustomerHistoryAsync(customerId, Math.Max(1, page), Math.Clamp(pageSize, 1, 100), ct));
}

[ApiController, Authorize, Route("api/v1/customers/{customerId:guid}/store-credit")]
public sealed class CustomerStoreCreditController(CustomerCreditService credit) : ControllerBase
{
    /// <summary>The customer's credit balance and ledger, newest first.</summary>
    [HttpGet]
    public async Task<ActionResult<CustomerCreditResponse>> Get(Guid customerId, [FromQuery] CustomerCreditHistoryRequest request, CancellationToken ct) =>
        Ok(await credit.GetAsync(customerId, request, ct));

    /// <summary>Uses customer credit to pay an open invoice of the same customer.</summary>
    [HttpPost("apply")]
    public async Task<ActionResult<ApplyCustomerCreditResponse>> Apply(Guid customerId, ApplyCustomerCreditRequest request, CancellationToken ct) =>
        Ok(await credit.ApplyAsync(customerId, request, ct));
}
