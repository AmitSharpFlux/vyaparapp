namespace Vyapar.Api.Modules.Pricing.DTOs;

public sealed record PriceHistoryResponse(
    Guid SkuPriceHistoryId,
    Guid PriceListId,
    string PriceListCode,
    string PriceListName,
    string CurrencyCode,
    Guid ProductSkuId,
    string SkuCode,
    string ChangeType,
    string ChangeSource,
    decimal? PreviousPrice,
    decimal? NewPrice,
    decimal? PreviousMinSellingQuantity,
    decimal? NewMinSellingQuantity,
    DateOnly EffectiveFrom,
    string Reason,
    Guid? OperationId,
    Guid? ChangedByUserId,
    string? ChangedByName,
    DateTimeOffset ChangedAt);
