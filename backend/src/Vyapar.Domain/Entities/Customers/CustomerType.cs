namespace Vyapar.Domain.Entities.Customers;

/// <summary>
/// Configurable customer classification. System types have no tenant and are visible to every tenant;
/// a tenant can later add its own types (TenantId set) without code changes.
/// </summary>
public sealed class CustomerType
{
    public static readonly Guid RetailId = Guid.Parse("00000000-0000-0000-0000-000000002001");

    public Guid CustomerTypeId { get; set; } = Guid.CreateVersion7();
    public Guid? TenantId { get; set; }
    public required string TypeCode { get; set; }
    public required string TypeName { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
