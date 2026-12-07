namespace Vyapar.Api.Modules.Pricing.DTOs;

public sealed record BulkPriceChange(SkuSummary Sku, decimal? OldPrice, decimal NewPrice, decimal? Difference, decimal? PercentChange, decimal? OldMinSellingQuantity, decimal? NewMinSellingQuantity);

public sealed record BulkPriceError(Guid? ProductSkuId, string? SkuCode, string Message);

/// <param name="PreviewToken">Pass back to apply exactly these changes.</param>
/// <param name="SkippedUnpricedCount">SKUs in scope without a current price (adjusting modes leave them alone).</param>
public sealed record BulkPricePreviewResponse(
    Guid PriceListId,
    string CurrencyCode,
    DateOnly EffectiveFrom,
    int ChangeCount,
    int UnchangedCount,
    int SkippedUnpricedCount,
    IReadOnlyList<BulkPriceChange> Changes,
    IReadOnlyList<BulkPriceError> Errors,
    string PreviewToken);

public sealed record BulkPriceApplyResponse(Guid OperationId, int AppliedCount, DateOnly EffectiveFrom);

public sealed record PriceImportError(int Row, string? Column, string Message);

/// <param name="Changes">Rows that change a price (first 500 shown).</param>
public sealed record PriceImportResponse(
    bool Committed,
    int TotalRows,
    int ValidRows,
    int ChangeCount,
    int UnchangedCount,
    IReadOnlyList<PriceImportError> Errors,
    IReadOnlyList<BulkPriceChange> Changes,
    Guid? OperationId);
