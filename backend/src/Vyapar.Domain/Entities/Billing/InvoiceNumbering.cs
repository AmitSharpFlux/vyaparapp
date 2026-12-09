using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Billing;

public static class InvoiceNumberSuffixModes
{
    public const string None = "none";

    /// <summary>Two-digit start year of the financial year: FY 2026-27 gives <c>26</c>.</summary>
    public const string FinancialYearStart = "fy_start_yy";

    /// <summary>Two-digit end year of the financial year: FY 2026-27 gives <c>27</c>.</summary>
    public const string FinancialYearEnd = "fy_end_yy";

    /// <summary>Full label: <c>2026-27</c>.</summary>
    public const string FinancialYearFull = "fy_full";

    /// <summary>A fixed text set by an authorized user.</summary>
    public const string Custom = "custom";

    public static bool IsKnown(string value) =>
        value is None or FinancialYearStart or FinancialYearEnd or FinancialYearFull or Custom;
}

/// <summary>Per-shop invoice numbering configuration, e.g. prefix <c>INV-</c>, number 1000, suffix <c>-26</c>.</summary>
public sealed class InvoiceNumberSetting : ITenantOwnedEntity
{
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public string Prefix { get; set; } = "INV-";

    /// <summary>Minimum digits; shorter numbers are zero-padded. 0 means no padding.</summary>
    public int MinimumDigits { get; set; }

    public string SuffixMode { get; set; } = InvoiceNumberSuffixModes.FinancialYearStart;
    public string? CustomSuffix { get; set; }
    public string SuffixSeparator { get; set; } = "-";

    /// <summary>First month of the financial year (India: 4 = April).</summary>
    public int FinancialYearStartMonth { get; set; } = 4;

    /// <summary>When true each financial year has its own sequence that restarts at <see cref="StartingNumber"/>.</summary>
    public bool ResetEveryFinancialYear { get; set; } = true;

    public long StartingNumber { get; set; } = 1;
    public Guid? UpdatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public static class DocumentSequenceTypes
{
    public const string Invoice = "invoice";
    public const string Payment = "payment";
    public const string SalesReturn = "sales_return";
    public const string CreditNote = "credit_note";
    public const string Refund = "refund";
    public const string InventoryAdjustment = "inventory_adjustment";
    public const string WarehouseTransfer = "warehouse_transfer";
}

/// <summary>
/// Last number issued per shop, document type and period. Incremented with an atomic upsert under a row
/// lock inside the issuing transaction, never with <c>MAX(number) + 1</c>.
/// </summary>
public sealed class DocumentNumberSequence : ITenantOwnedEntity
{
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public required string DocumentType { get; set; }
    public required string PeriodKey { get; set; }
    public long LastValue { get; set; }
}

public static class InvoiceNumberingActions
{
    public const string SettingsUpdated = "settings_updated";
    public const string SequenceReset = "sequence_reset";
}

/// <summary>Append-only audit of numbering configuration changes and manual sequence resets.</summary>
public sealed class InvoiceNumberingAudit : ITenantOwnedEntity
{
    public Guid InvoiceNumberingAuditId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public required string Action { get; set; }
    public string? PeriodKey { get; set; }
    public string? PreviousValuesJson { get; set; }
    public required string NewValuesJson { get; set; }
    public required string Reason { get; set; }
    public Guid ChangedByUserId { get; set; }
    public DateTimeOffset ChangedAt { get; set; } = DateTimeOffset.UtcNow;
}
