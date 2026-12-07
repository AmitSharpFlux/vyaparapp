using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Shops.DTOs;

namespace Vyapar.Api.Modules.Shops;

[ApiController, Authorize, Route("api/v1/shops")]
public sealed class ShopSettingsController(ShopSettingsService settings) : ControllerBase
{
    [HttpGet("current/settings")]
    public async Task<ActionResult<ShopSettingsResponse>> GetCurrent(CancellationToken ct) => Ok(await settings.GetCurrentAsync(ct));

    [HttpGet("{shopId:guid}/settings")]
    public async Task<ActionResult<ShopSettingsResponse>> Get(Guid shopId, CancellationToken ct) => Ok(await settings.GetAsync(shopId, ct));

    /// <summary>Replaces all settings of the shop. Requires <c>shop_settings.manage</c>.</summary>
    [HttpPut("{shopId:guid}/settings")]
    public async Task<ActionResult<ShopSettingsResponse>> Update(Guid shopId, UpdateShopSettingsRequest request, CancellationToken ct) =>
        Ok(await settings.UpdateAsync(shopId, request, ct));
}
