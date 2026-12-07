using System.Globalization;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Files;
using Vyapar.Api.Modules.Pricing.DTOs;
using Vyapar.Api.Modules.Products;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Pricing;
using Vyapar.Application.Spreadsheets;
using Vyapar.Domain.Entities.Pricing;

namespace Vyapar.Api.Modules.Pricing;

/// <summary>
/// Price import and export for one price list. Imports are validated row by row and previewed (old → new); a
/// commit saves every change with history, or nothing if any row has an error. Exports use the import's column
/// names, so an exported list can be edited and imported again.
/// </summary>
public sealed class PriceImportService(IPricingRepository pricing, PricingContext context, ITabularFileService files, PermissionGuard guard)
{
    public const int MaxRows = 5000;
    public const long MaxFileBytes = 5 * 1024 * 1024;
    public const int MaxExportRows = 50_000;
    private const int MaxPreviewChanges = 500;

    public static class Columns
    {
        public const string SkuCode = "SkuCode";
        public const string SellingPrice = "SellingPrice";
        public const string MinSellingQuantity = "MinSellingQuantity";
        public const string EffectiveFrom = "EffectiveFrom";
        public const string ProductName = "ProductName";
        public const string VariantName = "VariantName";
        public const string PackagingName = "PackagingName";
        public const string EffectiveTo = "EffectiveTo";
        public const string CurrencyCode = "CurrencyCode";
    }

    private static readonly string[] ImportColumns = [Columns.SkuCode, Columns.SellingPrice, Columns.MinSellingQuantity, Columns.EffectiveFrom];
    private static readonly string[] RequiredColumns = [Columns.SkuCode, Columns.SellingPrice];
    private static readonly string[] ExportColumns = [Columns.SkuCode, Columns.ProductName, Columns.VariantName, Columns.PackagingName, Columns.SellingPrice, Columns.MinSellingQuantity, Columns.EffectiveFrom, Columns.EffectiveTo, Columns.CurrencyCode];
    private static readonly string[] DateFormats = ["yyyy-MM-dd", "dd-MM-yyyy", "dd/MM/yyyy", "d/M/yyyy", "d-M-yyyy"];

    public async Task<(byte[] Content, string ContentType, string FileName)> TemplateAsync(TabularFileFormat format, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.PricingImport, cancellationToken);
        using var stream = new MemoryStream();
        await files.WriteAsync(stream, format, "Prices", ImportColumns, [["RICE-BASMATI-1KG", "120.00", "", "2026-12-31"]], cancellationToken);
        return (stream.ToArray(), TabularUpload.ContentType(format), $"price-import-template.{TabularUpload.Extension(format)}");
    }

    /// <summary>Prices as of a date (today by default); with <paramref name="includeUnpriced"/>, also SKUs without a price.</summary>
    public async Task<(byte[] Content, string ContentType, string FileName)> ExportAsync(Guid priceListId, TabularFileFormat format, bool includeUnpriced, DateOnly? asOf, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.PricingExport, cancellationToken);
        var list = await context.FindListAsync(priceListId, cancellationToken);
        var date = asOf ?? await context.TodayAsync(cancellationToken);
        var (skus, items, _) = await pricing.SearchSkuPricesAsync(
            new SkuPriceSearchCriteria(priceListId, date, null, null, null, includeUnpriced ? PriceFilter.All : PriceFilter.Priced, false, 1, MaxExportRows), cancellationToken);
        var rows = skus.Select(sku =>
        {
            var current = items.FirstOrDefault(i => i.ProductSkuId == sku.ProductSkuId && i.IsEffectiveOn(date));
            return (IReadOnlyList<string?>)
            [
                sku.SkuCode, sku.Product.ProductName, sku.Variant?.VariantName, sku.PackagingOption.PackagingName,
                current?.SellingPrice.ToString("0.00", CultureInfo.InvariantCulture),
                current?.MinSellingQuantity?.ToString("0.####", CultureInfo.InvariantCulture),
                current?.EffectiveFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                current?.EffectiveTo?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                list.CurrencyCode,
            ];
        }).ToList();
        using var stream = new MemoryStream();
        await files.WriteAsync(stream, format, "Prices", ExportColumns, rows, cancellationToken);
        return (stream.ToArray(), TabularUpload.ContentType(format), $"prices-{list.PriceListCode.ToLowerInvariant()}-{date:yyyyMMdd}.{TabularUpload.Extension(format)}");
    }

    public async Task<PriceImportResponse> ImportAsync(Guid priceListId, string fileName, long length, Stream content, bool commit, string? reason, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.PricingImport, cancellationToken);
        var list = await context.FindListAsync(priceListId, cancellationToken);
        var cleanReason = CatalogueText.Clean(reason);
        if (commit && cleanReason is null)
        {
            throw new RequestValidationException("reason", "Give a reason for the price import.");
        }

        var data = await TabularUpload.ReadAsync(files, fileName, length, content, MaxFileBytes, MaxRows, cancellationToken);
        var errors = new List<PriceImportError>();
        var missing = RequiredColumns.Where(c => !data.Headers.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
        if (missing.Count > 0)
        {
            errors.Add(new PriceImportError(0, null, $"Missing required columns: {string.Join(", ", missing)}. Download the template for the expected format."));
            return new PriceImportResponse(false, data.Rows.Count, 0, 0, 0, errors, [], null);
        }

        if (data.Rows.Count == 0)
        {
            errors.Add(new PriceImportError(0, null, "The file has no price rows."));
            return new PriceImportResponse(false, 0, 0, 0, 0, errors, [], null);
        }

        if (commit)
        {
            await pricing.LockPriceListAsync(priceListId, cancellationToken);
        }

        var today = await context.TodayAsync(cancellationToken);
        var defaultFrom = PricingRules.DefaultEffectiveFrom(today, list);
        var codes = data.Rows.Select(r => r.Get(Columns.SkuCode)?.Trim().ToUpperInvariant()).OfType<string>().Where(c => c.Length > 0).Distinct().ToList();
        var skus = (await pricing.FindSkusByCodesAsync(codes, cancellationToken)).ToDictionary(s => s.SkuCode, StringComparer.Ordinal);
        var parsed = new List<(int Row, Domain.Entities.Products.ProductSku Sku, decimal Price, decimal? Min, DateOnly From)>();
        var seen = new Dictionary<(Guid, DateOnly), int>();
        foreach (var row in data.Rows)
        {
            var before = errors.Count;
            void Fail(string column, string message) => errors.Add(new PriceImportError(row.RowNumber, column, message));

            var code = row.Get(Columns.SkuCode)?.Trim().ToUpperInvariant();
            Domain.Entities.Products.ProductSku? sku = null;
            if (string.IsNullOrEmpty(code))
            {
                Fail(Columns.SkuCode, "SkuCode is required.");
            }
            else if (!skus.TryGetValue(code, out sku))
            {
                Fail(Columns.SkuCode, $"No SKU has the code {code}.");
            }
            else if (!sku.IsActive)
            {
                Fail(Columns.SkuCode, $"{code} is inactive.");
            }

            var price = ParseDecimal(row.Get(Columns.SellingPrice));
            if (price is null)
            {
                Fail(Columns.SellingPrice, "Enter the price as a number, e.g. 120.50.");
            }
            else if (PricingRules.PriceProblem(price.Value) is { } priceProblem)
            {
                Fail(Columns.SellingPrice, priceProblem);
            }

            decimal? min = null;
            var minText = row.Get(Columns.MinSellingQuantity);
            if (!string.IsNullOrWhiteSpace(minText))
            {
                min = ParseDecimal(minText);
                if (min is null)
                {
                    Fail(Columns.MinSellingQuantity, "Enter the minimum quantity as a number.");
                }
                else if (sku is not null && PricingRules.MinQuantityProblem(min, sku) is { } minProblem)
                {
                    Fail(Columns.MinSellingQuantity, minProblem);
                }
            }

            var from = defaultFrom;
            var fromText = row.Get(Columns.EffectiveFrom);
            if (!string.IsNullOrWhiteSpace(fromText))
            {
                if (DateOnly.TryParseExact(fromText.Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate))
                {
                    from = parsedDate;
                }
                else
                {
                    Fail(Columns.EffectiveFrom, "Use a date like 2026-12-31 (or 31-12-2026).");
                }
            }

            if (PricingRules.DateProblem(from, today, list) is { } dateProblem)
            {
                Fail(Columns.EffectiveFrom, dateProblem);
            }

            if (sku is not null && errors.Count == before)
            {
                if (seen.TryGetValue((sku.ProductSkuId, from), out var firstRow))
                {
                    Fail(Columns.SkuCode, $"{sku.SkuCode} already appears in row {firstRow} for the same date.");
                }
                else
                {
                    seen[(sku.ProductSkuId, from)] = row.RowNumber;
                    parsed.Add((row.RowNumber, sku, price!.Value, min, from));
                }
            }
        }

        var items = await pricing.ListActiveItemsAsync(priceListId, parsed.Select(p => p.Sku.ProductSkuId).Distinct().ToList(), cancellationToken);
        var changes = new PriceChangeSet(pricing, list, items, context.UserId, PriceChangeSources.Import, cleanReason ?? "Price import", Guid.CreateVersion7());
        var preview = new List<BulkPriceChange>();
        var unchanged = 0;
        foreach (var p in parsed.OrderBy(p => p.From).ThenBy(p => p.Row))
        {
            var current = changes.Current(p.Sku.ProductSkuId, p.From);
            if (current is not null && current.SellingPrice == p.Price && current.MinSellingQuantity == p.Min)
            {
                unchanged++;
                continue;
            }

            preview.Add(BulkPriceUpdateService.Change(p.Sku, current, p.Price, p.Min));
            if (commit && errors.Count == 0)
            {
                changes.Set(p.Sku.ProductSkuId, p.Price, p.Min, p.From);
            }
        }

        var committed = commit && errors.Count == 0 && changes.ChangeCount > 0;
        if (committed)
        {
            await pricing.SaveChangesAsync(cancellationToken);
        }

        return new PriceImportResponse(committed, data.Rows.Count, parsed.Count, preview.Count, unchanged, errors, preview.Take(MaxPreviewChanges).ToList(), committed ? HistoryOperation(changes) : null);
    }

    private static Guid? HistoryOperation(PriceChangeSet changes) => changes.OperationId;

    /// <summary>Accepts "120", "120.50", "1,200.50" and "₹120"; rejects anything else.</summary>
    private static decimal? ParseDecimal(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var cleaned = text.Trim().Replace("₹", string.Empty, StringComparison.Ordinal).Replace("Rs.", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
        return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;
    }
}
