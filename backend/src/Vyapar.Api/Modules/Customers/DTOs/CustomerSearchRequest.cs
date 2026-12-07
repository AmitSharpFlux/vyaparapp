using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Customers.DTOs;

/// <summary>Query string for listing, searching and exporting customers.</summary>
public sealed class CustomerSearchRequest
{
    /// <summary>Matches name, company, customer code, GSTIN prefix, or any part (4+ digits) of a phone number.</summary>
    [MaxLength(100)] public string? Search { get; init; }

    public Guid? CustomerTypeId { get; init; }
    public bool? IsActive { get; init; }

    /// <summary><c>shop</c> (default): customers of the active shop. <c>all</c>: every customer of the business.</summary>
    [RegularExpression("^(shop|all)$")] public string Scope { get; init; } = "shop";

    /// <summary><c>name</c> (default), <c>code</c>, <c>createdAt</c> or <c>updatedAt</c>.</summary>
    [RegularExpression("^(name|code|createdAt|updatedAt)$")] public string SortBy { get; init; } = "name";

    [RegularExpression("^(asc|desc)$")] public string SortDirection { get; init; } = "asc";
    [Range(1, int.MaxValue)] public int Page { get; init; } = 1;
    [Range(1, 100)] public int PageSize { get; init; } = 20;
}
