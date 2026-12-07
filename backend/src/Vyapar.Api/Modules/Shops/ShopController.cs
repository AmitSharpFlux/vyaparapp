using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Authentication;
using Vyapar.Api.Modules.Authentication.DTOs;
using Vyapar.Api.Modules.Shops.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Interfaces;

namespace Vyapar.Api.Modules.Shops;

[ApiController, Authorize, Route("api/v1/shops")]
public sealed class ShopController(ShopService shops, AuthenticationService authentication, ITenantContext tenant) : ControllerBase
{
    private const long LogoRequestLimit = 3 * 1024 * 1024;

    /// <summary>Option lists for shop forms: business types, languages, date formats, currencies, modes and logo limits.</summary>
    [HttpGet("reference-data")]
    public ActionResult<ShopReferenceDataResponse> GetReferenceData() => Ok(shops.GetReferenceData());

    /// <summary>First-time registration: creates the business, owner membership and default shop, and returns a session scoped to it.</summary>
    [HttpPost("register")]
    public async Task<ActionResult<ShopRegistrationResponse>> RegisterFirstShop(CreateShopRequest request, CancellationToken ct)
    {
        var shop = await shops.RegisterFirstShopAsync(UserId(), request, ct);
        var session = await authentication.SelectTenantAsync(UserId(), shop.TenantId, ct);
        RefreshTokenCookie.Append(Response, session.Refresh);
        return CreatedAtAction(nameof(GetById), new { shopId = shop.ShopId }, new ShopRegistrationResponse(shop with { IsCurrent = true }, session.Response));
    }

    /// <summary>Registers an additional shop in the current business. Requires <c>shops.manage</c>.</summary>
    [HttpPost]
    public async Task<ActionResult<ShopResponse>> Create(CreateShopRequest request, CancellationToken ct)
    {
        var shop = await shops.CreateAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { shopId = shop.ShopId }, shop);
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ShopResponse>>> List([FromQuery] bool includeInactive, CancellationToken ct) =>
        Ok(await shops.ListAsync(includeInactive, ct));

    [HttpGet("current")]
    public async Task<ActionResult<ShopResponse>> GetCurrent(CancellationToken ct) => Ok(await shops.GetCurrentAsync(ct));

    [HttpGet("{shopId:guid}")]
    public async Task<ActionResult<ShopResponse>> GetById(Guid shopId, CancellationToken ct) => Ok(await shops.GetAsync(shopId, ct));

    [HttpPut("{shopId:guid}")]
    public async Task<ActionResult<ShopResponse>> Update(Guid shopId, UpdateShopRequest request, CancellationToken ct) =>
        Ok(await shops.UpdateAsync(shopId, request, ct));

    /// <summary>Uploads or replaces the shop logo (PNG, JPEG or WebP).</summary>
    [HttpPost("{shopId:guid}/logo"), RequestSizeLimit(LogoRequestLimit), RequestFormLimits(MultipartBodyLengthLimit = LogoRequestLimit)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<ShopResponse>> UploadLogo(Guid shopId, IFormFile? file, CancellationToken ct)
    {
        if (file is null)
        {
            throw new RequestValidationException("file", "Select a logo image to upload.");
        }

        await using var content = file.OpenReadStream();
        return Ok(await shops.UploadLogoAsync(shopId, file.FileName, file.Length, content, ct));
    }

    [HttpDelete("{shopId:guid}/logo")]
    public async Task<ActionResult<ShopResponse>> RemoveLogo(Guid shopId, CancellationToken ct) => Ok(await shops.RemoveLogoAsync(shopId, ct));

    [HttpPut("{shopId:guid}/activation")]
    public async Task<ActionResult<ShopResponse>> SetActivation(Guid shopId, SetShopActivationRequest request, CancellationToken ct) =>
        Ok(await shops.SetActivationAsync(shopId, request.IsActive, ct));

    [HttpPut("{shopId:guid}/default")]
    public async Task<ActionResult<ShopResponse>> SetDefault(Guid shopId, CancellationToken ct) => Ok(await shops.SetDefaultAsync(shopId, ct));

    /// <summary>Switches the session's active shop. Returns a new access token whose <c>shop_id</c> claim scopes later requests.</summary>
    [HttpPost("{shopId:guid}/select")]
    public async Task<ActionResult<AuthResponse>> Select(Guid shopId, CancellationToken ct)
    {
        await shops.EnsureSelectableAsync(shopId, ct);
        var session = await authentication.SelectShopAsync(UserId(), tenant.CurrentTenantId!.Value, shopId, ct);
        RefreshTokenCookie.Append(Response, session.Refresh);
        return Ok(session.Response);
    }

    private Guid UserId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
