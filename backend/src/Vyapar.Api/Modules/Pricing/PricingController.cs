using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Pricing.DTOs;
using Vyapar.Application.Common.Models;

namespace Vyapar.Api.Modules.Pricing;

/// <summary>Price resolution and price history.</summary>
[ApiController, Authorize, Route("api/v1/pricing")]
public sealed class PricingController(PricingEngineService engine, PriceHistoryService history) : ControllerBase
{
    /// <summary>
    /// The base selling price of one or more SKUs in the active shop, from the selected or default price list. A SKU
    /// without an applicable price comes back with a status such as <c>missing_price</c> and no price, never zero.
    /// </summary>
    [HttpPost("resolve")]
    public async Task<ActionResult<IReadOnlyList<SkuPriceResolution>>> Resolve(ResolveSkuPriceRequest request, CancellationToken ct) => Ok(await engine.ResolveAsync(request, ct));

    /// <summary>Price changes, newest first, for a SKU (across the shop's lists) and/or a price list.</summary>
    [HttpGet("history")]
    public async Task<ActionResult<PagedResult<PriceHistoryResponse>>> History([FromQuery] PriceHistoryQuery query, CancellationToken ct) => Ok(await history.SearchAsync(query, ct));
}
