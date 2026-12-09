using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Reports;

/// <summary>
/// A report export too large to build during the request. The API stores the validated query, the worker builds the
/// file under the requesting user's tenant and shop, and only that user can download it.
/// </summary>
public sealed class ReportExport : ITenantOwnedEntity
{
    public Guid ReportExportId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public required string ReportKey { get; set; }
    public required string ReportTitle { get; set; }
    public required string Format { get; set; }

    /// <summary>The resolved <c>ReportQuery</c> as JSON.</summary>
    public required string ParametersJson { get; set; }

    public required string Status { get; set; }
    public Guid RequestedByUserId { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public int? RowCount { get; set; }
    public string? FileName { get; set; }
    public string? StorageKey { get; set; }
    public string? ContentType { get; set; }
    public long? SizeBytes { get; set; }
    public string? Error { get; set; }
}
