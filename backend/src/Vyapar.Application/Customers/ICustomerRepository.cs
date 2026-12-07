using Vyapar.Domain.Entities.Customers;

namespace Vyapar.Application.Customers;

/// <summary>Tenant-scoped customer persistence. Every query is limited to the current tenant.</summary>
public interface ICustomerRepository
{
    Task<(List<Customer> Items, int TotalCount)> SearchAsync(CustomerSearchCriteria criteria, CancellationToken cancellationToken);

    IAsyncEnumerable<Customer> StreamAsync(CustomerSearchCriteria criteria, int maxRows);

    Task<Customer?> GetAsync(Guid customerId, bool includeDetails, CancellationToken cancellationToken);

    /// <summary>Customers sharing any of the phone numbers or the GSTIN, or with the same normalized name.</summary>
    Task<List<Customer>> FindDuplicateCandidatesAsync(DuplicateCandidateQuery query, CancellationToken cancellationToken);

    Task<List<CustomerType>> ListTypesAsync(bool activeOnly, CancellationToken cancellationToken);

    /// <summary>Atomically reserves <paramref name="count"/> consecutive customer numbers and returns the first.</summary>
    Task<long> ReserveCustomerNumbersAsync(int count, CancellationToken cancellationToken);

    Task<bool> IsMappedToShopAsync(Guid customerId, Guid shopId, CancellationToken cancellationToken);

    void Add(Customer customer);

    void AddShopMapping(CustomerShopMapping mapping);

    void AddAddress(CustomerAddress address);

    void RemoveAddress(CustomerAddress address);

    void AddCreditSetting(CustomerCreditSetting setting);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public enum CustomerSortField
{
    Name,
    Code,
    CreatedAt,
    UpdatedAt,
}

/// <param name="ShopId">When set, only customers linked to this shop.</param>
public sealed record CustomerSearchCriteria(
    string? Term,
    Guid? CustomerTypeId,
    bool? IsActive,
    Guid? ShopId,
    CustomerSortField SortBy,
    bool Descending,
    int Page,
    int PageSize);

public sealed record DuplicateCandidateQuery(
    IReadOnlyCollection<string> PhoneNumbers,
    IReadOnlyCollection<string> Gstins,
    IReadOnlyCollection<string> NormalizedNames,
    Guid? ExcludeCustomerId);
