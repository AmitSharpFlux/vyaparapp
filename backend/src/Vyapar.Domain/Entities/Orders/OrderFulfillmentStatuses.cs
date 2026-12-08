namespace Vyapar.Domain.Entities.Orders;

public static class OrderFulfillmentStatuses
{
    public const string Pending = "pending";
    public const string Scheduled = "scheduled";
    public const string InProgress = "in_progress";
    public const string PartiallyCompleted = "partially_completed";
    public const string Completed = "completed";
    public const string Cancelled = "cancelled";

    public static bool IsKnown(string value) =>
        value is Pending or Scheduled or InProgress or PartiallyCompleted or Completed or Cancelled;
}
