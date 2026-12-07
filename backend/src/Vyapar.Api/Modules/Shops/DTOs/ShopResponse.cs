namespace Vyapar.Api.Modules.Shops.DTOs;

public sealed record ShopResponse(
    Guid ShopId,
    Guid TenantId,
    string ShopName,
    string? LegalBusinessName,
    string? BusinessType,
    string? OwnerName,
    string? MobileNumber,
    string? Email,
    string? Address,
    string? City,
    string? State,
    string? Country,
    string? PinCode,
    string? Gstin,
    string? PanNumber,
    string? LogoUrl,
    string? Description,
    string? ShopCode,
    bool IsDefault,
    bool IsActive,
    bool IsCurrent,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>Result of first-time registration: the new shop plus a session already scoped to the new business.</summary>
public sealed record ShopRegistrationResponse(ShopResponse Shop, Authentication.DTOs.AuthResponse Session);

public sealed record SetShopActivationRequest(bool IsActive);

public sealed record ShopReferenceDataResponse(
    IReadOnlyList<Domain.Entities.Shops.ReferenceOption> BusinessTypes,
    IReadOnlyList<Domain.Entities.Shops.ReferenceOption> Languages,
    IReadOnlyList<Domain.Entities.Shops.ReferenceOption> DateFormats,
    IReadOnlyList<Domain.Entities.Shops.ReferenceOption> Currencies,
    IReadOnlyList<Domain.Entities.Shops.ReferenceOption> GstCalculationModes,
    IReadOnlyList<Domain.Entities.Shops.ReferenceOption> PriceLockModes,
    IReadOnlyList<string> AllowedLogoContentTypes,
    long MaxLogoBytes);
