using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Pricing.DTOs;
using Vyapar.Application.Common.Models;

namespace Vyapar.Api.Modules.Pricing;

/// <summary>Customer-specific prices, customer-type rules, customer price-list assignments, history and final price resolution.</summary>
[ApiController, Authorize, Route("api/v1")]
public sealed class CustomerPricingController(
    CustomerPricingService customerPrices,
    CustomerTypePricingService typePrices,
    CustomerPriceListAssignmentService assignments,
    CustomerPricingHistoryService history,
    PricingEngineService engine) : ControllerBase
{
    /// <summary>The customer's special prices in the active shop, with today's standard price for comparison.</summary>
    [HttpGet("customers/{customerId:guid}/sku-prices")]
    public async Task<ActionResult<IReadOnlyList<CustomerSkuPriceResponse>>> CustomerPrices(Guid customerId, [FromQuery] bool includeInactive = false, CancellationToken ct = default) =>
        Ok(await customerPrices.ListAsync(customerId, includeInactive, ct));

    [HttpPost("customers/{customerId:guid}/sku-prices")]
    public async Task<ActionResult<CustomerSkuPriceResponse>> CreateCustomerPrice(Guid customerId, CreateCustomerPriceRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await customerPrices.CreateAsync(customerId, request, ct));

    [HttpPut("customer-sku-prices/{customerSkuPriceId:guid}")]
    public async Task<ActionResult<CustomerSkuPriceResponse>> UpdateCustomerPrice(Guid customerSkuPriceId, UpdateCustomerPriceRequest request, CancellationToken ct) =>
        Ok(await customerPrices.UpdateAsync(customerSkuPriceId, request, ct));

    [HttpPut("customer-sku-prices/{customerSkuPriceId:guid}/activation")]
    public async Task<ActionResult<CustomerSkuPriceResponse>> SetCustomerPriceActivation(Guid customerSkuPriceId, SetRuleActivationRequest request, CancellationToken ct) =>
        Ok(await customerPrices.SetActivationAsync(customerSkuPriceId, request, ct));

    [HttpGet("customer-type-prices")]
    public async Task<ActionResult<IReadOnlyList<CustomerTypePriceResponse>>> TypePrices([FromQuery] CustomerTypePriceQuery query, CancellationToken ct) => Ok(await typePrices.ListAsync(query, ct));

    [HttpPost("customer-type-prices")]
    public async Task<ActionResult<CustomerTypePriceResponse>> CreateTypePrice(CreateCustomerTypePriceRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await typePrices.CreateAsync(request, ct));

    [HttpPut("customer-type-prices/{customerTypeSkuPriceId:guid}")]
    public async Task<ActionResult<CustomerTypePriceResponse>> UpdateTypePrice(Guid customerTypeSkuPriceId, UpdateCustomerTypePriceRequest request, CancellationToken ct) =>
        Ok(await typePrices.UpdateAsync(customerTypeSkuPriceId, request, ct));

    [HttpPut("customer-type-prices/{customerTypeSkuPriceId:guid}/activation")]
    public async Task<ActionResult<CustomerTypePriceResponse>> SetTypePriceActivation(Guid customerTypeSkuPriceId, SetRuleActivationRequest request, CancellationToken ct) =>
        Ok(await typePrices.SetActivationAsync(customerTypeSkuPriceId, request, ct));

    [HttpGet("customers/{customerId:guid}/price-list-assignments")]
    public async Task<ActionResult<CustomerPriceListAssignmentsResponse>> Assignments(Guid customerId, CancellationToken ct) => Ok(await assignments.ListAsync(customerId, ct));

    /// <summary>Assigns or changes the customer's price list from a date; the current assignment ends the day before.</summary>
    [HttpPost("customers/{customerId:guid}/price-list-assignments")]
    public async Task<ActionResult<CustomerPriceListAssignmentsResponse>> Assign(Guid customerId, AssignCustomerPriceListRequest request, CancellationToken ct) =>
        Ok(await assignments.AssignAsync(customerId, request, ct));

    [HttpPost("customers/{customerId:guid}/price-list-assignments/remove")]
    public async Task<ActionResult<CustomerPriceListAssignmentsResponse>> RemoveAssignment(Guid customerId, RemoveCustomerPriceListRequest request, CancellationToken ct) =>
        Ok(await assignments.RemoveAsync(customerId, request, ct));

    [HttpGet("customer-pricing/history")]
    public async Task<ActionResult<PagedResult<CustomerPricingHistoryResponse>>> History([FromQuery] CustomerPricingHistoryQuery query, CancellationToken ct) => Ok(await history.SearchAsync(query, ct));

    /// <summary>
    /// Final prices for lines (SKU + quantity), optionally for a customer, by priority: override › customer-specific ›
    /// customer type › customer price list › shop default list. Conflicts and missing prices are reported, never guessed.
    /// </summary>
    [HttpPost("pricing/resolve-customer-price")]
    public async Task<ActionResult<IReadOnlyList<ResolvedPriceResponse>>> Resolve(ResolveCustomerSkuPriceRequest request, CancellationToken ct) =>
        Ok(await engine.ResolveCustomerPricesAsync(request, ct));
}
