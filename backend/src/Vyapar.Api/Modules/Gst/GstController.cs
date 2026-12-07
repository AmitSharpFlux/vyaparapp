using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Gst.DTOs;

namespace Vyapar.Api.Modules.Gst;

[ApiController, Authorize, Route("api/v1/shops/{shopId:guid}/gst")]
public sealed class GstController(GstCalculationService gst) : ControllerBase
{
    [HttpGet("rates")]
    public async Task<ActionResult<IReadOnlyList<GstTaxRateResponse>>> GetRates(Guid shopId, CancellationToken ct) =>
        Ok(await gst.GetRatesAsync(shopId, ct));

    [HttpGet("rates/{rateId:guid}")]
    public async Task<ActionResult<GstTaxRateResponse>> GetRate(Guid shopId, Guid rateId, CancellationToken ct) =>
        Ok(await gst.GetRateAsync(shopId, rateId, ct));

    [HttpPost("rates")]
    public async Task<ActionResult<GstTaxRateResponse>> CreateRate(Guid shopId, GstTaxRateRequest request, CancellationToken ct)
    {
        var response = await gst.CreateRateAsync(shopId, request, ct);
        return CreatedAtAction(nameof(GetRate), new { shopId, rateId = response.GstTaxRateId }, response);
    }

    [HttpPut("rates/{rateId:guid}")]
    public async Task<ActionResult<GstTaxRateResponse>> UpdateRate(
        Guid shopId, Guid rateId, UpdateGstTaxRateRequest request, CancellationToken ct) =>
        Ok(await gst.UpdateRateAsync(shopId, rateId, request, ct));

    [HttpGet("products/{productId:guid}/configurations")]
    public async Task<ActionResult<IReadOnlyList<ProductTaxConfigurationResponse>>> GetConfigurations(
        Guid shopId, Guid productId, CancellationToken ct) =>
        Ok(await gst.GetConfigurationsAsync(shopId, productId, ct));

    [HttpGet("products/{productId:guid}/applicable")]
    public async Task<ActionResult<ProductTaxConfigurationResponse>> GetApplicableConfiguration(
        Guid shopId, Guid productId, [FromQuery] Guid productSkuId, [FromQuery] DateOnly? asOfDate, CancellationToken ct) =>
        Ok(await gst.GetApplicableConfigurationAsync(shopId, productId, productSkuId, asOfDate, ct));

    [HttpPut("products/{productId:guid}/configurations")]
    public async Task<ActionResult<ProductTaxConfigurationResponse>> SaveConfiguration(
        Guid shopId, Guid productId, ProductTaxConfigurationRequest request, CancellationToken ct) =>
        Ok(await gst.SaveConfigurationAsync(shopId, productId, request, ct));

    [HttpPost("calculations")]
    public async Task<ActionResult<GstCalculationResponse>> Calculate(
        Guid shopId, GstCalculationRequest request, CancellationToken ct) =>
        Ok(await gst.CalculateAsync(shopId, request, ct));
}
