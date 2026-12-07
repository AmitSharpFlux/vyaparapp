using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Customers.DTOs;

public sealed class UpdateCustomerCreditRequest
{
    public bool CreditAllowed { get; init; }

    /// <summary>Maximum outstanding amount in the shop currency. Must be zero or more; greater than zero when credit is allowed.</summary>
    public decimal CreditLimit { get; init; }

    [Range(0, 365)] public int PaymentDueDays { get; init; }
    [MaxLength(1000)] public string? CreditNotes { get; init; }
}
