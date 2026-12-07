using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Customers;
using Vyapar.Domain.Entities.Customers;
using Vyapar.Domain.Validation;

namespace Vyapar.Infrastructure.Persistence.Repositories.Customers;

/// <summary>
/// Customer persistence. Tenant scope comes from the DbContext query filters, the cross-tenant write guard and
/// PostgreSQL RLS; no method accepts a tenant id from the caller.
/// </summary>
public sealed class CustomerRepository(VyaparDbContext db, ITenantContext tenant) : ICustomerRepository
{
    public async Task<(List<Customer> Items, int TotalCount)> SearchAsync(CustomerSearchCriteria criteria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var query = Filter(criteria);
        var total = await query.CountAsync(cancellationToken);
        var items = await Sort(query, criteria)
            .Include(x => x.CustomerType)
            .Skip((criteria.Page - 1) * criteria.PageSize)
            .Take(criteria.PageSize)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public IAsyncEnumerable<Customer> StreamAsync(CustomerSearchCriteria criteria, int maxRows) =>
        Sort(Filter(criteria), criteria)
            .Include(x => x.CustomerType)
            .Include(x => x.Addresses.Where(a => a.IsDefault))
            .Take(maxRows)
            .AsNoTracking()
            .AsAsyncEnumerable();

    public Task<Customer?> GetAsync(Guid customerId, bool includeDetails, CancellationToken cancellationToken)
    {
        var query = db.Customers.Include(x => x.CustomerType).AsQueryable();
        if (includeDetails)
        {
            query = query
                .Include(x => x.Addresses.OrderByDescending(a => a.IsDefault).ThenBy(a => a.CreatedAt))
                .Include(x => x.CreditSetting)
                .Include(x => x.ShopMappings)
                .AsSplitQuery();
        }

        return query.SingleOrDefaultAsync(x => x.CustomerId == customerId, cancellationToken);
    }

    public Task<List<Customer>> FindDuplicateCandidatesAsync(DuplicateCandidateQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var phones = query.PhoneNumbers.ToArray();
        var gstins = query.Gstins.ToArray();
        var names = query.NormalizedNames.ToArray();
        return db.Customers
            .Include(x => x.CustomerType)
            .Where(x => query.ExcludeCustomerId == null || x.CustomerId != query.ExcludeCustomerId)
            .Where(x =>
                phones.Contains(x.MobileNumber)
                || (x.AlternateMobileNumber != null && phones.Contains(x.AlternateMobileNumber))
                || (x.WhatsAppNumber != null && phones.Contains(x.WhatsAppNumber))
                || (x.Gstin != null && gstins.Contains(x.Gstin))
                || names.Contains(x.NormalizedName))
            .OrderBy(x => x.CustomerCode)
            .Take(500)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }

    public Task<List<CustomerType>> ListTypesAsync(bool activeOnly, CancellationToken cancellationToken) =>
        db.CustomerTypes
            .Where(x => !activeOnly || x.IsActive)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.TypeName)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

    public async Task<long> ReserveCustomerNumbersAsync(int count, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        var tenantId = tenant.CurrentTenantId ?? throw new InvalidOperationException("Tenant context required.");

        // Single atomic statement; the row lock serializes concurrent reservations within a tenant.
        var last = await db.Database
            .SqlQuery<long>($"""
                INSERT INTO customer_code_sequences (tenant_id, last_value) VALUES ({tenantId}, {count})
                ON CONFLICT (tenant_id) DO UPDATE SET last_value = customer_code_sequences.last_value + {count}
                RETURNING last_value AS "Value"
                """)
            .ToListAsync(cancellationToken);
        return last[0] - count + 1;
    }

    public Task<bool> IsMappedToShopAsync(Guid customerId, Guid shopId, CancellationToken cancellationToken) =>
        db.CustomerShopMappings.AnyAsync(x => x.CustomerId == customerId && x.ShopId == shopId, cancellationToken);

    public void Add(Customer customer) => db.Customers.Add(customer);

    public void AddShopMapping(CustomerShopMapping mapping) => db.CustomerShopMappings.Add(mapping);

    public void AddAddress(CustomerAddress address) => db.CustomerAddresses.Add(address);

    public void RemoveAddress(CustomerAddress address) => db.CustomerAddresses.Remove(address);

    public void AddCreditSetting(CustomerCreditSetting setting) => db.CustomerCreditSettings.Add(setting);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    private IQueryable<Customer> Filter(CustomerSearchCriteria criteria)
    {
        var query = db.Customers.AsQueryable();
        if (criteria.ShopId is Guid shopId)
        {
            query = query.Where(x => x.ShopMappings.Any(m => m.ShopId == shopId));
        }

        if (criteria.CustomerTypeId is Guid typeId)
        {
            query = query.Where(x => x.CustomerTypeId == typeId);
        }

        if (criteria.IsActive is bool active)
        {
            query = query.Where(x => x.IsActive == active);
        }

        var term = criteria.Term?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            var like = "%" + EscapeLike(term.ToLowerInvariant()) + "%";
            var codePrefix = EscapeLike(term.ToUpperInvariant()) + "%";
            var upperLike = "%" + EscapeLike(term.ToUpperInvariant()) + "%";
            var digits = PhoneNumberNormalizer.Digits(term);
            var phoneLike = digits.Length >= 4 ? "%" + digits + "%" : null;
            query = query.Where(x =>
                EF.Functions.ILike(x.NormalizedName, like, "\\")
                || EF.Functions.ILike(x.CustomerCode, codePrefix, "\\")
                || (x.Gstin != null && EF.Functions.Like(x.Gstin, upperLike, "\\"))
                || (x.CompanyName != null && EF.Functions.ILike(x.CompanyName, like, "\\"))
                || (phoneLike != null && (EF.Functions.Like(x.MobileNumber, phoneLike)
                    || (x.AlternateMobileNumber != null && EF.Functions.Like(x.AlternateMobileNumber, phoneLike))
                    || (x.WhatsAppNumber != null && EF.Functions.Like(x.WhatsAppNumber, phoneLike)))));
        }

        return query;
    }

    private static IQueryable<Customer> Sort(IQueryable<Customer> query, CustomerSearchCriteria criteria) => (criteria.SortBy, criteria.Descending) switch
    {
        (CustomerSortField.Code, false) => query.OrderBy(x => x.CustomerCode),
        (CustomerSortField.Code, true) => query.OrderByDescending(x => x.CustomerCode),
        (CustomerSortField.CreatedAt, false) => query.OrderBy(x => x.CreatedAt).ThenBy(x => x.CustomerCode),
        (CustomerSortField.CreatedAt, true) => query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.CustomerCode),
        (CustomerSortField.UpdatedAt, false) => query.OrderBy(x => x.UpdatedAt).ThenBy(x => x.CustomerCode),
        (CustomerSortField.UpdatedAt, true) => query.OrderByDescending(x => x.UpdatedAt).ThenByDescending(x => x.CustomerCode),
        (_, true) => query.OrderByDescending(x => x.NormalizedName).ThenByDescending(x => x.CustomerCode),
        _ => query.OrderBy(x => x.NormalizedName).ThenBy(x => x.CustomerCode),
    };

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}
