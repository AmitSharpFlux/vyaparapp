using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Billing.DTOs;

namespace Vyapar.Api.Modules.Billing;

[ApiController, Authorize, Route("api/v1")]
public sealed class InvoiceController(InvoiceService invoices, InvoicePdfService pdfs) : ControllerBase
{
    /// <summary>Invoice a confirmed normal order in full.</summary>
    [HttpPost("orders/{orderId:guid}/invoices")]
    public async Task<ActionResult<InvoiceResponse>> GenerateForOrder(Guid orderId, GenerateInvoiceRequest request, CancellationToken ct)
    {
        var invoice = await invoices.GenerateForOrderAsync(orderId, request, ct);
        return CreatedAtAction(nameof(Get), new { invoiceId = invoice.InvoiceId }, invoice);
    }

    /// <summary>Invoice the recorded, not yet invoiced fulfilled quantities of a bulk order.</summary>
    [HttpPost("bulk-orders/{orderId:guid}/invoices")]
    public async Task<ActionResult<InvoiceResponse>> GenerateForFulfillments(
        Guid orderId, GenerateFulfillmentInvoiceRequest request, CancellationToken ct)
    {
        var invoice = await invoices.GenerateForFulfillmentsAsync(orderId, request, ct);
        return CreatedAtAction(nameof(Get), new { invoiceId = invoice.InvoiceId }, invoice);
    }

    [HttpGet("orders/{orderId:guid}/invoiceable")]
    public async Task<ActionResult<InvoiceableOrderResponse>> Invoiceable(Guid orderId, CancellationToken ct) =>
        Ok(await invoices.GetInvoiceableAsync(orderId, ct));

    [HttpGet("orders/{orderId:guid}/invoices")]
    public async Task<ActionResult<IReadOnlyList<InvoiceListItemResponse>>> OrderInvoices(Guid orderId, CancellationToken ct) =>
        Ok(await invoices.GetOrderInvoicesAsync(orderId, ct));

    [HttpGet("invoices")]
    public async Task<ActionResult<InvoicePageResponse>> Search([FromQuery] InvoiceListRequest request, CancellationToken ct) =>
        Ok(await invoices.SearchAsync(request, ct));

    [HttpGet("invoices/{invoiceId:guid}")]
    public async Task<ActionResult<InvoiceResponse>> Get(Guid invoiceId, CancellationToken ct) =>
        Ok(await invoices.GetAsync(invoiceId, ct));

    /// <summary>The invoice PDF. <c>?inline=true</c> displays it in the browser (preview) instead of downloading.</summary>
    [HttpGet("invoices/{invoiceId:guid}/pdf")]
    public async Task<IActionResult> Pdf(Guid invoiceId, [FromQuery] bool inline, CancellationToken ct)
    {
        var pdf = await pdfs.GetAsync(invoiceId, ct);
        Response.Headers.CacheControl = "private, no-store";
        if (inline)
        {
            Response.Headers.ContentDisposition = $"inline; filename=\"{pdf.FileName}\"";
            return File(pdf.Content, "application/pdf");
        }
        return File(pdf.Content, "application/pdf", pdf.FileName);
    }

    [HttpPost("invoices/{invoiceId:guid}/cancel")]
    public async Task<ActionResult<InvoiceResponse>> Cancel(Guid invoiceId, CancelInvoiceRequest request, CancellationToken ct) =>
        Ok(await invoices.CancelAsync(invoiceId, request, ct));
}

[ApiController, Authorize, Route("api/v1")]
public sealed class PaymentController(PaymentService payments, PaymentMethodService methods) : ControllerBase
{
    [HttpPost("invoices/{invoiceId:guid}/payments")]
    public async Task<ActionResult<PaymentResponse>> RecordForInvoice(Guid invoiceId, InvoicePaymentRequest request, CancellationToken ct)
    {
        var payment = await payments.RecordForInvoiceAsync(invoiceId, request, ct);
        return CreatedAtAction(nameof(Get), new { paymentId = payment.PaymentId }, payment);
    }

    [HttpPost("payments")]
    public async Task<ActionResult<PaymentResponse>> Record(RecordPaymentRequest request, CancellationToken ct)
    {
        var payment = await payments.RecordAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { paymentId = payment.PaymentId }, payment);
    }

    [HttpGet("payments")]
    public async Task<ActionResult<PaymentPageResponse>> Search([FromQuery] PaymentListRequest request, CancellationToken ct) =>
        Ok(await payments.SearchAsync(request, ct));

    [HttpGet("payments/{paymentId:guid}")]
    public async Task<ActionResult<PaymentResponse>> Get(Guid paymentId, CancellationToken ct) =>
        Ok(await payments.GetAsync(paymentId, ct));

    [HttpPost("payments/{paymentId:guid}/allocations")]
    public async Task<ActionResult<PaymentResponse>> Allocate(Guid paymentId, AllocatePaymentRequest request, CancellationToken ct) =>
        Ok(await payments.AllocateAsync(paymentId, request, ct));

    [HttpPost("payments/{paymentId:guid}/allocations/{allocationId:guid}/reverse")]
    public async Task<ActionResult<PaymentResponse>> ReverseAllocation(
        Guid paymentId, Guid allocationId, ReversalRequest request, CancellationToken ct) =>
        Ok(await payments.ReverseAllocationAsync(paymentId, allocationId, request, ct));

    [HttpPost("payments/{paymentId:guid}/reverse")]
    public async Task<ActionResult<PaymentResponse>> Reverse(Guid paymentId, ReversalRequest request, CancellationToken ct) =>
        Ok(await payments.ReversePaymentAsync(paymentId, request, ct));

    [HttpGet("payment-methods")]
    public async Task<ActionResult<IReadOnlyList<PaymentMethodResponse>>> Methods([FromQuery] bool includeInactive, CancellationToken ct) =>
        Ok(await methods.ListAsync(includeInactive, ct));

    [HttpPost("payment-methods")]
    public async Task<ActionResult<PaymentMethodResponse>> CreateMethod(CreatePaymentMethodRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await methods.CreateAsync(request, ct));

    [HttpPut("payment-methods/{paymentMethodId:guid}")]
    public async Task<ActionResult<PaymentMethodResponse>> UpdateMethod(
        Guid paymentMethodId, UpdatePaymentMethodRequest request, CancellationToken ct) =>
        Ok(await methods.UpdateAsync(paymentMethodId, request, ct));
}

[ApiController, Authorize, Route("api/v1")]
public sealed class ReceivablesController(ReceivablesService receivables, InvoiceNumberingService numbering) : ControllerBase
{
    [HttpGet("receivables/outstanding-invoices")]
    public async Task<ActionResult<OutstandingInvoicesResponse>> OutstandingInvoices(
        [FromQuery] OutstandingInvoicesRequest request, CancellationToken ct) =>
        Ok(await receivables.OutstandingInvoicesAsync(request, ct));

    [HttpGet("receivables/customers")]
    public async Task<ActionResult<CustomerBalancePageResponse>> CustomerBalances(
        [FromQuery] CustomerBalanceListRequest request, CancellationToken ct) =>
        Ok(await receivables.CustomerBalancesAsync(request, ct));

    [HttpGet("customers/{customerId:guid}/outstanding")]
    public async Task<ActionResult<CustomerBalanceResponse>> CustomerOutstanding(Guid customerId, CancellationToken ct) =>
        Ok(await receivables.CustomerBalanceAsync(customerId, ct));

    [HttpGet("customers/{customerId:guid}/payment-summary")]
    public async Task<ActionResult<CustomerPaymentSummaryResponse>> CustomerSummary(Guid customerId, CancellationToken ct) =>
        Ok(await receivables.CustomerSummaryAsync(customerId, ct));

    [HttpGet("invoice-numbering")]
    public async Task<ActionResult<InvoiceNumberingResponse>> Numbering(CancellationToken ct) =>
        Ok(await numbering.GetAsync(ct));

    [HttpPut("invoice-numbering")]
    public async Task<ActionResult<InvoiceNumberingResponse>> UpdateNumbering(UpdateInvoiceNumberingRequest request, CancellationToken ct) =>
        Ok(await numbering.UpdateAsync(request, ct));

    [HttpPost("invoice-numbering/reset")]
    public async Task<ActionResult<InvoiceNumberingResponse>> ResetNumbering(ResetInvoiceSequenceRequest request, CancellationToken ct) =>
        Ok(await numbering.ResetAsync(request, ct));
}
