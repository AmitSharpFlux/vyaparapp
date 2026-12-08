namespace Vyapar.Domain.Entities.Orders;

public static class OrderStatusCodes
{
    public const string Draft = "draft";
    public const string PendingConfirmation = "pending_confirmation";
    public const string Confirmed = "confirmed";
    public const string Processing = "processing";
    public const string ReadyForCollection = "ready_for_collection";
    public const string Completed = "completed";
    public const string Cancelled = "cancelled";

    public static bool IsKnown(string value) => value is Draft or PendingConfirmation or Confirmed
        or Processing or ReadyForCollection or Completed or Cancelled;
}
