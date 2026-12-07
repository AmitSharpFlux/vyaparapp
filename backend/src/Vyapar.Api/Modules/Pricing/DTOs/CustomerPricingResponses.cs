namespace Vyapar.Api.Modules.Pricing.DTOs;

/// <param name="StandardPrice">Today's price-list price for this customer (assigned or default list), for comparison.</param>
public sealed record CustomerSkuPriceResponse(
    Guid CustomerSkuPriceId,
    Guid CustomerId,
    SkuSummary Sku,
    decimal SellingPrice,
    string CurrencyCode,
    decimal? MinQuantity,
    decimal? MaxQuantity,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    string Reason,
    bool IsActive,
    bool IsEffectiveToday,
    decimal? StandardPrice,
    string? StandardPriceListCode,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CustomerTypePriceResponse(
    Guid CustomerTypeSkuPriceId,
    Guid CustomerTypeId,
    string CustomerTypeName,
    SkuSummary Sku,
    string RuleType,
    decimal? FixedPrice,
    decimal? DiscountPercent,
    decimal? DiscountAmount,
    string CurrencyCode,
    decimal? MinQuantity,
    decimal? MaxQuantity,
    int Priority,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    string Description,
    bool IsActive,
    bool IsEffectiveToday,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CustomerPriceListAssignmentResponse(
    Guid CustomerPriceListAssignmentId,
    Guid CustomerId,
    Guid PriceListId,
    string PriceListCode,
    string PriceListName,
    string CurrencyCode,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    bool IsActive,
    bool IsCurrent,
    string? Reason,
    DateTimeOffset CreatedAt);

/// <param name="CurrentAssignment">The assignment in effect today; null means the shop default list applies.</param>
public sealed record CustomerPriceListAssignmentsResponse(Guid CustomerId, CustomerPriceListAssignmentResponse? CurrentAssignment, IReadOnlyList<CustomerPriceListAssignmentResponse> Assignments);

public sealed record CustomerPricingHistoryResponse(
    Guid CustomerPricingHistoryId,
    string RuleKind,
    Guid RuleId,
    string Action,
    Guid? CustomerId,
    Guid? CustomerTypeId,
    Guid? ProductSkuId,
    string? SkuCode,
    Guid? PriceListId,
    decimal? PreviousPrice,
    decimal? NewPrice,
    string? PreviousValues,
    string? NewValues,
    string Reason,
    Guid? ChangedByUserId,
    string? ChangedByName,
    DateTimeOffset ChangedAt);
