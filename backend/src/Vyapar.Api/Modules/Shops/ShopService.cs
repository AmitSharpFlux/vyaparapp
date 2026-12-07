using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Vyapar.Api.Configuration;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Shops.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Shops;
using Vyapar.Application.Storage;
using Vyapar.Domain.Entities.Authorization;
using Vyapar.Domain.Entities.Shops;
using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Api.Modules.Shops;

/// <summary>
/// Shop registration and profile management. All operations act on the tenant resolved from the
/// caller's verified membership; a tenant id is never accepted from the request.
/// </summary>
public sealed partial class ShopService(
    IShopRepository shops,
    ITenantContext tenant,
    ITenantContextInitializer tenantInitializer,
    PermissionGuard guard,
    IFileStorageService storage,
    IOptions<ShopDefaultsOptions> defaults)
{
    private readonly ShopDefaultsOptions shopDefaults = defaults.Value;

    public ShopReferenceDataResponse GetReferenceData() => new(
        ShopReferenceData.BusinessTypes,
        ShopReferenceData.Languages,
        ShopReferenceData.DateFormats,
        ShopReferenceData.Currencies,
        ShopReferenceData.GstCalculationModes,
        ShopReferenceData.PriceLockModes,
        ShopLogoValidator.AllowedContentTypes,
        shopDefaults.MaxLogoBytes);

    /// <summary>
    /// First-time registration for a signed-in user who has not selected a business: creates the
    /// business (tenant), the caller's owner membership and role, and the default shop with settings.
    /// </summary>
    public async Task<ShopResponse> RegisterFirstShopAsync(Guid userId, CreateShopRequest request, CancellationToken cancellationToken)
    {
        if (tenant.IsTenantResolved)
        {
            throw new BusinessRuleViolationException("A business is already selected. Add further shops to the current business instead.");
        }

        var profile = ShopProfileValidator.Validate(request);
        var tenantId = Guid.CreateVersion7();
        var shop = new Shop { ShopName = profile.ShopName, TenantId = tenantId, IsDefault = true, IsActive = true };
        Apply(shop, profile);
        shop.Setting = CreateDefaultSettings(shop, null);

        var business = new Tenant
        {
            TenantId = tenantId,
            TenantCode = CreateTenantCode(profile.ShopName),
            BusinessName = profile.LegalBusinessName ?? profile.ShopName,
            LegalBusinessName = profile.LegalBusinessName,
            Email = profile.Email,
            MobileNumber = profile.MobileNumber,
            BusinessAddress = $"{profile.Address}, {profile.City}, {profile.State} {profile.PinCode}, {profile.Country}",
            GstNumber = profile.Gstin,
            DefaultLanguage = shopDefaults.DefaultLanguage,
            CurrencyCode = shopDefaults.CurrencyCode,
            Timezone = shopDefaults.TimeZone,
        };

        // The new business becomes the request's tenant scope so the EF write guard and RLS accept the inserts.
        tenantInitializer.Initialize(tenantId, userId, shop.ShopId);
        shops.AddOwnerOnboarding(
            business,
            new TenantUser { TenantId = tenantId, UserId = userId },
            new UserRole { TenantId = tenantId, UserId = userId, RoleId = SystemRoles.ShopOwnerRoleId },
            shop);
        await shops.SaveChangesAsync(cancellationToken);
        return Map(shop);
    }

    /// <summary>Registers an additional shop in the current business.</summary>
    public async Task<ShopResponse> CreateAsync(CreateShopRequest request, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ShopsManage, cancellationToken);
        var profile = ShopProfileValidator.Validate(request);
        var shop = new Shop { ShopName = profile.ShopName, TenantId = CurrentTenantId, IsDefault = !await shops.AnyAsync(cancellationToken) };
        Apply(shop, profile);
        shops.Add(shop);
        shops.AddSettings(CreateDefaultSettings(shop, await shops.GetCurrentTenantAsync(cancellationToken)));
        await shops.SaveChangesAsync(cancellationToken);
        return Map(shop);
    }

    public async Task<IReadOnlyList<ShopResponse>> ListAsync(bool includeInactive, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ShopsView, cancellationToken);
        var result = await shops.ListAsync(includeInactive, cancellationToken);
        return result.Select(Map).ToList();
    }

    public async Task<ShopResponse> GetCurrentAsync(CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ShopsView, cancellationToken);
        return Map(await FindAsync(tenant.CurrentShopId!.Value, cancellationToken));
    }

    public async Task<ShopResponse> GetAsync(Guid shopId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ShopsView, cancellationToken);
        return Map(await FindAsync(shopId, cancellationToken));
    }

    public async Task<ShopResponse> UpdateAsync(Guid shopId, UpdateShopRequest request, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ShopsManage, cancellationToken);
        var shop = await FindAsync(shopId, cancellationToken);
        Apply(shop, ShopProfileValidator.Validate(request));
        shop.UpdatedAt = DateTimeOffset.UtcNow;
        await shops.SaveChangesAsync(cancellationToken);
        return Map(shop);
    }

    public async Task<ShopResponse> UploadLogoAsync(Guid shopId, string fileName, long length, Stream content, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ShopsManage, cancellationToken);
        var shop = await FindAsync(shopId, cancellationToken);
        var logo = await ShopLogoValidator.ValidateAsync(fileName, length, content, shopDefaults.MaxLogoBytes, cancellationToken);
        if (content.CanSeek)
        {
            content.Position = 0;
        }
        else
        {
            throw new InvalidOperationException("Logo stream must be seekable.");
        }

        var previousKey = shop.LogoStorageKey;
        var key = string.Create(CultureInfo.InvariantCulture, $"tenants/{shop.TenantId:N}/shops/{shop.ShopId:N}/logo-{Guid.CreateVersion7():N}{logo.Extension}");
        await storage.SaveAsync(key, content, logo.ContentType, cancellationToken);
        shop.LogoStorageKey = key;
        shop.UpdatedAt = DateTimeOffset.UtcNow;
        try
        {
            await shops.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await storage.DeleteAsync(key, CancellationToken.None);
            throw;
        }

        if (previousKey is not null)
        {
            await storage.DeleteAsync(previousKey, cancellationToken);
        }

        return Map(shop);
    }

    public async Task<ShopResponse> RemoveLogoAsync(Guid shopId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ShopsManage, cancellationToken);
        var shop = await FindAsync(shopId, cancellationToken);
        var previousKey = shop.LogoStorageKey;
        if (previousKey is null)
        {
            return Map(shop);
        }

        shop.LogoStorageKey = null;
        shop.UpdatedAt = DateTimeOffset.UtcNow;
        await shops.SaveChangesAsync(cancellationToken);
        await storage.DeleteAsync(previousKey, cancellationToken);
        return Map(shop);
    }

    public async Task<ShopResponse> SetActivationAsync(Guid shopId, bool isActive, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ShopsManage, cancellationToken);
        var shop = await FindAsync(shopId, cancellationToken);
        if (!isActive && shop.IsDefault)
        {
            throw new BusinessRuleViolationException("The default shop cannot be deactivated. Make another shop the default first.");
        }

        shop.IsActive = isActive;
        shop.UpdatedAt = DateTimeOffset.UtcNow;
        await shops.SaveChangesAsync(cancellationToken);
        return Map(shop);
    }

    /// <summary>Makes an active shop the business default (used when no shop is explicitly selected).</summary>
    public async Task<ShopResponse> SetDefaultAsync(Guid shopId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ShopsManage, cancellationToken);
        var shop = await FindAsync(shopId, cancellationToken);
        if (!shop.IsActive)
        {
            throw new BusinessRuleViolationException("Only an active shop can be the default shop.");
        }

        if (shop.IsDefault)
        {
            return Map(shop);
        }

        // Two saves keep the one-default-per-tenant unique index valid at every statement.
        var current = await shops.GetDefaultAsync(cancellationToken);
        if (current is not null)
        {
            current.IsDefault = false;
            current.UpdatedAt = DateTimeOffset.UtcNow;
            await shops.SaveChangesAsync(cancellationToken);
        }

        shop.IsDefault = true;
        shop.UpdatedAt = DateTimeOffset.UtcNow;
        await shops.SaveChangesAsync(cancellationToken);
        return Map(shop);
    }

    /// <summary>Confirms the shop exists in the current business and is active before a session is switched to it.</summary>
    public async Task EnsureSelectableAsync(Guid shopId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ShopsView, cancellationToken);
        var shop = await FindAsync(shopId, cancellationToken);
        if (!shop.IsActive)
        {
            throw new BusinessRuleViolationException("An inactive shop cannot be selected.");
        }
    }

    internal ShopSetting CreateDefaultSettings(Shop shop, Tenant? business) => new()
    {
        TenantId = shop.TenantId,
        ShopId = shop.ShopId,
        DefaultLanguage = business?.DefaultLanguage ?? shopDefaults.DefaultLanguage,
        TimeZone = business?.Timezone ?? shopDefaults.TimeZone,
        DateFormat = shopDefaults.DateFormat,
        CurrencyCode = business?.CurrencyCode ?? shopDefaults.CurrencyCode,
        InvoicePrefix = shopDefaults.InvoicePrefix,
        InvoiceSequence = 0,
        ShowLogoOnInvoice = true,
        DefaultPaymentTermsDays = 0,
        GstEnabled = shop.GstNumber is not null,
        DefaultTaxMode = ShopReferenceData.TaxModeExclusive,
        OrderPriceLockMode = ShopReferenceData.PriceLockAtConfirmation,
        RequireOrderConfirmation = true,
        AllowPartialFulfillment = true,
        InventoryEnabled = false,
        AllowNegativeStock = false,
    };

    private Guid CurrentTenantId => tenant.CurrentTenantId ?? throw new PermissionDeniedException("Select a business before performing this action.");

    private async Task<Shop> FindAsync(Guid shopId, CancellationToken cancellationToken) =>
        await shops.GetAsync(shopId, includeSettings: false, cancellationToken)
        ?? throw new ResourceNotFoundException("Shop not found.");

    private static void Apply(Shop shop, ShopProfile profile)
    {
        shop.ShopName = profile.ShopName;
        shop.LegalBusinessName = profile.LegalBusinessName;
        shop.ShopType = profile.BusinessType;
        shop.OwnerName = profile.OwnerName;
        shop.PhoneNumber = profile.MobileNumber;
        shop.Email = profile.Email;
        shop.Address = profile.Address;
        shop.City = profile.City;
        shop.State = profile.State;
        shop.Country = profile.Country;
        shop.Pincode = profile.PinCode;
        shop.GstNumber = profile.Gstin;
        shop.PanNumber = profile.PanNumber;
        shop.Description = profile.Description;
    }

    private ShopResponse Map(Shop shop) => new(
        shop.ShopId,
        shop.TenantId,
        shop.ShopName,
        shop.LegalBusinessName,
        shop.ShopType,
        shop.OwnerName,
        shop.PhoneNumber,
        shop.Email,
        shop.Address,
        shop.City,
        shop.State,
        shop.Country,
        shop.Pincode,
        shop.GstNumber,
        shop.PanNumber,
        shop.LogoStorageKey is null ? null : storage.GetPublicUrl(shop.LogoStorageKey),
        shop.Description,
        shop.ShopCode,
        shop.IsDefault,
        shop.IsActive,
        shop.ShopId == tenant.CurrentShopId,
        shop.CreatedAt,
        shop.UpdatedAt);

    private static string CreateTenantCode(string shopName)
    {
        var slug = NonSlugCharacters().Replace(shopName.ToLowerInvariant(), "-").Trim('-');
        if (slug.Length > 40)
        {
            slug = slug[..40].TrimEnd('-');
        }

        var suffix = Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(3));
        return string.IsNullOrEmpty(slug) ? $"business-{suffix}" : $"{slug}-{suffix}";
    }

    [GeneratedRegex("[^a-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex NonSlugCharacters();
}
