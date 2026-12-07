namespace Vyapar.Api.Modules.Customers.DTOs;

public sealed record CustomerTypeResponse(Guid CustomerTypeId, string TypeCode, string TypeName, bool IsSystemType);

public sealed record CustomerListItemResponse(
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    string MobileNumber,
    string? WhatsAppNumber,
    string? CompanyName,
    string? Gstin,
    string City,
    CustomerTypeResponse CustomerType,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CustomerResponse(
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    string MobileNumber,
    string? AlternateMobileNumber,
    string? WhatsAppNumber,
    string? Email,
    CustomerTypeResponse CustomerType,
    string? CompanyName,
    string? Gstin,
    string? PanNumber,
    string BillingAddressLine1,
    string? BillingAddressLine2,
    string City,
    string State,
    string Country,
    string PinCode,
    string? Notes,
    bool IsActive,
    bool IsInCurrentShop,
    int ShopCount,
    IReadOnlyList<CustomerAddressResponse> DeliveryAddresses,
    CustomerCreditResponse Credit,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CustomerAddressResponse(
    Guid CustomerAddressId,
    string? Label,
    string? ContactName,
    string? ContactPhone,
    string AddressLine1,
    string? AddressLine2,
    string? Landmark,
    string City,
    string State,
    string Country,
    string PinCode,
    bool IsDefault,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <param name="CreditNotes">Returned only to users with <c>customers.credit.manage</c>; null otherwise.</param>
/// <param name="IsConfigured">False when credit has never been set up (credit is then not allowed).</param>
public sealed record CustomerCreditResponse(
    bool CreditAllowed,
    decimal CreditLimit,
    int PaymentDueDays,
    string? CreditNotes,
    bool IsConfigured,
    DateTimeOffset? UpdatedAt);

/// <param name="Reasons">One or more of <c>mobile_number</c>, <c>whatsapp_number</c>, <c>gstin</c>, <c>name_and_contact</c>.</param>
public sealed record PossibleDuplicateResponse(
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    string MobileNumber,
    string? Gstin,
    string City,
    bool IsActive,
    IReadOnlyList<string> Reasons);

public sealed record SetCustomerActivationRequest(bool IsActive);

public sealed record CustomerImportResponse(
    bool Committed,
    int TotalRows,
    int ValidRows,
    int ImportedCount,
    int SkippedDuplicateCount,
    IReadOnlyList<CustomerImportError> Errors,
    IReadOnlyList<CustomerImportDuplicate> Duplicates);

/// <param name="Row">Row number in the file (the header is row 1); 0 for file-level errors.</param>
public sealed record CustomerImportError(int Row, string? Column, string Message);

/// <param name="DuplicateOfRow">Set when the row repeats an earlier row of the same file.</param>
public sealed record CustomerImportDuplicate(int Row, string CustomerName, int? DuplicateOfRow, IReadOnlyList<PossibleDuplicateResponse> ExistingCustomers);
