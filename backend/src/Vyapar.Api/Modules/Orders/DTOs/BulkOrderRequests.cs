using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Orders.DTOs;

public sealed class ScheduleOrderFulfillmentRequest
{
    public DateOnly? ScheduledDate { get; init; }
    [Required, RegularExpression("^(collection|delivery)$")]
    public string FulfillmentType { get; init; } = "collection";
    [MaxLength(2000)] public string? Notes { get; init; }
    [Required, MinLength(1), MaxLength(100)]
    public IReadOnlyList<FulfillmentPlanItemRequest> Items { get; init; } = [];
}

public sealed class FulfillmentPlanItemRequest
{
    [Required] public Guid OrderItemId { get; init; }
    [Range(typeof(decimal), "0.0001", "999999999999")]
    public decimal PlannedQuantity { get; init; }
}

public sealed class UpdateOrderFulfillmentRequest
{
    public DateOnly? ScheduledDate { get; init; }
    [MaxLength(2000)] public string? Notes { get; init; }
    [MaxLength(100)] public IReadOnlyList<FulfillmentPlanItemRequest>? Items { get; init; }
}

public sealed class RecordOrderFulfillmentRequest
{
    public DateOnly FulfilledDate { get; init; }
    [MaxLength(2000)] public string? Notes { get; init; }
    [Required, MinLength(1), MaxLength(100)]
    public IReadOnlyList<FulfillmentRecordItemRequest> Items { get; init; } = [];
}

public sealed class FulfillmentRecordItemRequest
{
    [Required] public Guid OrderItemId { get; init; }
    [Range(typeof(decimal), "0", "999999999999")]
    public decimal FulfilledQuantity { get; init; }
}

public sealed class CancelOrderFulfillmentRequest
{
    [Required, MaxLength(1000)] public string Reason { get; init; } = string.Empty;
}

public sealed class CloseBulkOrderRemainderRequest
{
    [Required, MaxLength(1000)] public string Reason { get; init; } = string.Empty;
}

public sealed class RequestBulkOrderAmendmentRequest
{
    [Required, MaxLength(1000)] public string Reason { get; init; } = string.Empty;
    [Required, MinLength(1), MaxLength(100)]
    public IReadOnlyList<BulkOrderAmendmentItemRequest> Items { get; init; } = [];
}

public sealed class BulkOrderAmendmentItemRequest
{
    [Required] public Guid OrderItemId { get; init; }
    [Range(typeof(decimal), "0.0001", "999999999999")]
    public decimal? RequestedQuantity { get; init; }
    [Range(typeof(decimal), "0", "999999999999")]
    public decimal? RequestedUnitPrice { get; init; }
}

public sealed class ReviewBulkOrderAmendmentRequest
{
    [MaxLength(1000)] public string? Remark { get; init; }
}

public sealed class RejectBulkOrderAmendmentRequest
{
    [Required, MaxLength(1000)] public string Reason { get; init; } = string.Empty;
}
