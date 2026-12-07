using System.Globalization;
using Microsoft.Extensions.Options;
using Vyapar.Api.Configuration;
using Vyapar.Api.Modules.Files;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Customers.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Customers;
using Vyapar.Application.Spreadsheets;
using Vyapar.Domain.Entities.Customers;

namespace Vyapar.Api.Modules.Customers;

public enum DuplicateHandling
{
    /// <summary>Rows that match an existing customer or an earlier row are not imported.</summary>
    Skip,

    /// <summary>The user reviewed the reported duplicates and chose to import them anyway.</summary>
    Import,
}

/// <summary>
/// CSV/Excel import and export. Import is two-step: validate (preview report) and commit. A commit is
/// all-or-nothing: it runs only when every row is valid, inside the request transaction.
/// </summary>
public sealed class CustomerImportService(
    ICustomerRepository customers,
    CustomerService customerService,
    CustomerDuplicateDetector duplicates,
    ITabularFileService files,
    PermissionGuard guard,
    IOptions<CustomerOptions> options)
{
    public static class Columns
    {
        public const string CustomerCode = "CustomerCode";
        public const string CustomerName = "CustomerName";
        public const string MobileNumber = "MobileNumber";
        public const string AlternateMobileNumber = "AlternateMobileNumber";
        public const string WhatsAppNumber = "WhatsAppNumber";
        public const string Email = "Email";
        public const string CustomerType = "CustomerType";
        public const string CompanyName = "CompanyName";
        public const string Gstin = "Gstin";
        public const string PanNumber = "PanNumber";
        public const string BillingAddressLine1 = "BillingAddressLine1";
        public const string BillingAddressLine2 = "BillingAddressLine2";
        public const string City = "City";
        public const string State = "State";
        public const string Country = "Country";
        public const string PinCode = "PinCode";
        public const string DeliveryAddressLine1 = "DeliveryAddressLine1";
        public const string DeliveryAddressLine2 = "DeliveryAddressLine2";
        public const string DeliveryCity = "DeliveryCity";
        public const string DeliveryState = "DeliveryState";
        public const string DeliveryPinCode = "DeliveryPinCode";
        public const string Notes = "Notes";
        public const string IsActive = "IsActive";
        public const string CreatedAt = "CreatedAt";
    }

    /// <summary>Import columns in template order. CustomerCode and CreatedAt appear only in exports and are ignored on import.</summary>
    public static readonly IReadOnlyList<string> ImportColumns =
    [
        Columns.CustomerName, Columns.MobileNumber, Columns.AlternateMobileNumber, Columns.WhatsAppNumber, Columns.Email,
        Columns.CustomerType, Columns.CompanyName, Columns.Gstin, Columns.PanNumber, Columns.BillingAddressLine1,
        Columns.BillingAddressLine2, Columns.City, Columns.State, Columns.Country, Columns.PinCode,
        Columns.DeliveryAddressLine1, Columns.DeliveryAddressLine2, Columns.DeliveryCity, Columns.DeliveryState,
        Columns.DeliveryPinCode, Columns.Notes, Columns.IsActive,
    ];

    public static readonly IReadOnlyList<string> RequiredColumns =
        [Columns.CustomerName, Columns.MobileNumber, Columns.CustomerType, Columns.BillingAddressLine1, Columns.City, Columns.State, Columns.PinCode];

    private static readonly IReadOnlyList<string> ExportColumns = [Columns.CustomerCode, .. ImportColumns, Columns.CreatedAt];

    private static readonly Dictionary<string, string> FieldToColumn = new(StringComparer.Ordinal)
    {
        [nameof(ICustomerFields.CustomerName)] = Columns.CustomerName,
        [nameof(ICustomerFields.MobileNumber)] = Columns.MobileNumber,
        [nameof(ICustomerFields.AlternateMobileNumber)] = Columns.AlternateMobileNumber,
        [nameof(ICustomerFields.WhatsAppNumber)] = Columns.WhatsAppNumber,
        [nameof(ICustomerFields.Email)] = Columns.Email,
        [nameof(ICustomerFields.CustomerTypeId)] = Columns.CustomerType,
        [nameof(ICustomerFields.CompanyName)] = Columns.CompanyName,
        [nameof(ICustomerFields.Gstin)] = Columns.Gstin,
        [nameof(ICustomerFields.PanNumber)] = Columns.PanNumber,
        [nameof(ICustomerFields.BillingAddressLine1)] = Columns.BillingAddressLine1,
        [nameof(ICustomerFields.BillingAddressLine2)] = Columns.BillingAddressLine2,
        [nameof(ICustomerFields.City)] = Columns.City,
        [nameof(ICustomerFields.State)] = Columns.State,
        [nameof(ICustomerFields.Country)] = Columns.Country,
        [nameof(ICustomerFields.PinCode)] = Columns.PinCode,
        [nameof(ICustomerFields.Notes)] = Columns.Notes,
        ["Delivery." + nameof(CustomerAddressRequest.AddressLine1)] = Columns.DeliveryAddressLine1,
        ["Delivery." + nameof(CustomerAddressRequest.AddressLine2)] = Columns.DeliveryAddressLine2,
        ["Delivery." + nameof(CustomerAddressRequest.City)] = Columns.DeliveryCity,
        ["Delivery." + nameof(CustomerAddressRequest.State)] = Columns.DeliveryState,
        ["Delivery." + nameof(CustomerAddressRequest.PinCode)] = Columns.DeliveryPinCode,
        ["Delivery." + nameof(CustomerAddressRequest.Country)] = Columns.Country,
    };

    public async Task<(byte[] Content, string ContentType, string FileName)> GetTemplateAsync(TabularFileFormat format, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.CustomersImport, cancellationToken);
        using var stream = new MemoryStream();
        await files.WriteAsync(stream, format, "Customers", ImportColumns, [], cancellationToken);
        return (stream.ToArray(), ContentType(format), $"customer-import-template.{Extension(format)}");
    }

    public async Task<(byte[] Content, string ContentType, string FileName)> ExportAsync(CustomerSearchRequest request, TabularFileFormat format, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.CustomersExport, cancellationToken);
        var criteria = customerService.ToCriteria(request, pageSizeOverride: options.Value.MaxExportRows);
        var rows = new List<IReadOnlyList<string?>>();
        await foreach (var c in customers.StreamAsync(criteria, options.Value.MaxExportRows).WithCancellation(cancellationToken))
        {
            var delivery = c.Addresses.FirstOrDefault(a => a.IsDefault);
            rows.Add(
            [
                c.CustomerCode, c.CustomerName, c.MobileNumber, c.AlternateMobileNumber, c.WhatsAppNumber, c.Email,
                c.CustomerType.TypeName, c.CompanyName, c.Gstin, c.PanNumber, c.BillingAddressLine1, c.BillingAddressLine2,
                c.City, c.State, c.Country, c.PinCode, delivery?.AddressLine1, delivery?.AddressLine2, delivery?.City,
                delivery?.State, delivery?.PinCode, c.Notes, c.IsActive ? "true" : "false",
                c.CreatedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            ]);
        }

        using var stream = new MemoryStream();
        await files.WriteAsync(stream, format, "Customers", ExportColumns, rows, cancellationToken);
        var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture);
        return (stream.ToArray(), ContentType(format), $"customers-{stamp}.{Extension(format)}");
    }

    public async Task<CustomerImportResponse> ImportAsync(string fileName, long length, Stream content, bool commit, DuplicateHandling duplicateHandling, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        await guard.RequireAsync(PermissionCodes.CustomersImport, cancellationToken);
        if (commit)
        {
            await guard.RequireAsync(PermissionCodes.CustomersCreate, cancellationToken);
        }

        var data = await ReadFileAsync(fileName, length, content, cancellationToken);
        var errors = new List<CustomerImportError>();
        var missing = RequiredColumns.Where(c => !data.Headers.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
        if (missing.Count > 0)
        {
            errors.Add(new CustomerImportError(0, null, $"Missing required columns: {string.Join(", ", missing)}. Download the template for the expected format."));
            return new CustomerImportResponse(false, data.Rows.Count, 0, 0, 0, errors, []);
        }

        if (data.Rows.Count == 0)
        {
            errors.Add(new CustomerImportError(0, null, "The file has no customer rows."));
            return new CustomerImportResponse(false, 0, 0, 0, 0, errors, []);
        }

        var types = await customers.ListTypesAsync(activeOnly: true, cancellationToken);
        var typeIds = types.Select(t => t.CustomerTypeId).ToHashSet();
        var parsed = new List<ParsedRow>();
        foreach (var row in data.Rows)
        {
            var parsedRow = ParseRow(row, types, errors);
            if (parsedRow is not null)
            {
                var rowErrors = new Dictionary<string, string[]>();
                var profile = CustomerValidator.Validate(parsedRow.Fields, typeIds, rowErrors, string.Empty);
                var delivery = parsedRow.Delivery is null ? null : CustomerValidator.ValidateAddress(parsedRow.Delivery, rowErrors, "Delivery.");
                foreach (var (field, messages) in rowErrors)
                {
                    errors.Add(new CustomerImportError(row.RowNumber, FieldToColumn.GetValueOrDefault(field, field), messages[0]));
                }

                if (profile is not null && rowErrors.Count == 0)
                {
                    parsed.Add(parsedRow with { Profile = profile, DeliveryValues = delivery });
                }
            }
        }

        var duplicateReport = await FindDuplicatesAsync(parsed, cancellationToken);
        var skip = duplicateHandling == DuplicateHandling.Skip ? duplicateReport.Select(d => d.Row).ToHashSet() : [];
        var toImport = parsed.Where(p => !skip.Contains(p.Row.RowNumber)).ToList();

        if (!commit || errors.Count > 0)
        {
            return new CustomerImportResponse(false, data.Rows.Count, parsed.Count, 0, skip.Count, errors, duplicateReport);
        }

        if (toImport.Count > 0)
        {
            var first = await customers.ReserveCustomerNumbersAsync(toImport.Count, cancellationToken);
            for (var i = 0; i < toImport.Count; i++)
            {
                var item = toImport[i];
                var customer = customerService.NewCustomer(item.Profile!, customerService.FormatCode(first + i));
                customer.IsActive = item.IsActive;
                customers.Add(customer);
                customers.AddShopMapping(new CustomerShopMapping { TenantId = customer.TenantId, CustomerId = customer.CustomerId, ShopId = customerService.CurrentShopId });
                if (item.DeliveryValues is { } d)
                {
                    var address = new CustomerAddress { TenantId = customer.TenantId, CustomerId = customer.CustomerId, AddressLine1 = d.AddressLine1, City = d.City, State = d.State, Country = d.Country, PinCode = d.PinCode, IsDefault = true };
                    address.Apply(d);
                    customers.AddAddress(address);
                }
            }

            await customers.SaveChangesAsync(cancellationToken);
        }

        return new CustomerImportResponse(true, data.Rows.Count, parsed.Count, toImport.Count, skip.Count, errors, duplicateReport);
    }

    private Task<TabularData> ReadFileAsync(string fileName, long length, Stream content, CancellationToken cancellationToken) =>
        TabularUpload.ReadAsync(files, fileName, length, content, options.Value.MaxImportFileBytes, options.Value.MaxImportRows, cancellationToken);

    private static ParsedRow? ParseRow(TabularRow row, IReadOnlyList<CustomerType> types, List<CustomerImportError> errors)
    {
        var typeText = row.Get(Columns.CustomerType);
        var type = typeText is null ? null : types.FirstOrDefault(t =>
            string.Equals(t.TypeCode, typeText, StringComparison.OrdinalIgnoreCase)
            || string.Equals(t.TypeName, typeText, StringComparison.OrdinalIgnoreCase));
        if (type is null)
        {
            var allowed = string.Join(", ", types.Select(t => t.TypeName));
            errors.Add(new CustomerImportError(row.RowNumber, Columns.CustomerType, typeText is null ? "Customer type is required." : $"Unknown customer type '{typeText}'. Use one of: {allowed}."));
            return null;
        }

        var isActive = true;
        var activeText = row.Get(Columns.IsActive);
        if (activeText is not null)
        {
            switch (activeText.ToUpperInvariant())
            {
                case "TRUE" or "YES" or "Y" or "1" or "ACTIVE": isActive = true; break;
                case "FALSE" or "NO" or "N" or "0" or "INACTIVE": isActive = false; break;
                default:
                    errors.Add(new CustomerImportError(row.RowNumber, Columns.IsActive, "Use true or false."));
                    return null;
            }
        }

        var country = row.Get(Columns.Country) ?? "India";
        var fields = new CreateCustomerRequest
        {
            CustomerName = row.Get(Columns.CustomerName) ?? string.Empty,
            MobileNumber = row.Get(Columns.MobileNumber) ?? string.Empty,
            AlternateMobileNumber = row.Get(Columns.AlternateMobileNumber),
            WhatsAppNumber = row.Get(Columns.WhatsAppNumber),
            Email = row.Get(Columns.Email),
            CustomerTypeId = type.CustomerTypeId,
            CompanyName = row.Get(Columns.CompanyName),
            Gstin = row.Get(Columns.Gstin),
            PanNumber = row.Get(Columns.PanNumber),
            BillingAddressLine1 = row.Get(Columns.BillingAddressLine1) ?? string.Empty,
            BillingAddressLine2 = row.Get(Columns.BillingAddressLine2),
            City = row.Get(Columns.City) ?? string.Empty,
            State = row.Get(Columns.State) ?? string.Empty,
            Country = country,
            PinCode = row.Get(Columns.PinCode) ?? string.Empty,
            Notes = row.Get(Columns.Notes),
        };

        // A delivery address is imported when any delivery column is filled; it defaults to the billing city/state.
        var hasDelivery = new[] { Columns.DeliveryAddressLine1, Columns.DeliveryAddressLine2, Columns.DeliveryCity, Columns.DeliveryState, Columns.DeliveryPinCode }
            .Any(c => row.Get(c) is not null);
        var delivery = hasDelivery
            ? new CustomerAddressRequest
            {
                AddressLine1 = row.Get(Columns.DeliveryAddressLine1) ?? string.Empty,
                AddressLine2 = row.Get(Columns.DeliveryAddressLine2),
                City = row.Get(Columns.DeliveryCity) ?? fields.City,
                State = row.Get(Columns.DeliveryState) ?? fields.State,
                Country = country,
                PinCode = row.Get(Columns.DeliveryPinCode) ?? fields.PinCode,
                IsDefault = true,
            }
            : null;
        return new ParsedRow(row, fields, delivery, isActive, null, null);
    }

    private async Task<List<CustomerImportDuplicate>> FindDuplicatesAsync(List<ParsedRow> rows, CancellationToken cancellationToken)
    {
        var probes = rows.Select(r => DuplicateProbe.From(r.Profile!)).ToList();
        var candidates = await duplicates.LoadCandidatesAsync(probes, cancellationToken);
        var report = new List<CustomerImportDuplicate>();
        var seenPhones = new Dictionary<string, int>(StringComparer.Ordinal);
        var seenGstins = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var probe = probes[i];
            var existing = CustomerDuplicateDetector.Match(probe, candidates);

            // Repeats inside the same file: a phone number or GSTIN already used by an earlier row.
            int? earlier = probe.PhoneNumbers.Select(p => seenPhones.TryGetValue(p, out var r) ? r : (int?)null).FirstOrDefault(r => r is not null)
                ?? (probe.Gstin is not null && seenGstins.TryGetValue(probe.Gstin, out var g) ? g : null);
            foreach (var phone in probe.PhoneNumbers)
            {
                seenPhones.TryAdd(phone, row.Row.RowNumber);
            }

            if (probe.Gstin is not null)
            {
                seenGstins.TryAdd(probe.Gstin, row.Row.RowNumber);
            }

            if (existing.Count > 0 || earlier is not null)
            {
                report.Add(new CustomerImportDuplicate(row.Row.RowNumber, row.Profile!.CustomerName, earlier, existing));
            }
        }

        return report;
    }

    private static string ContentType(TabularFileFormat format) => format == TabularFileFormat.Csv
        ? "text/csv"
        : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static string Extension(TabularFileFormat format) => format == TabularFileFormat.Csv ? "csv" : "xlsx";

    private sealed record ParsedRow(TabularRow Row, CreateCustomerRequest Fields, CustomerAddressRequest? Delivery, bool IsActive, CustomerProfile? Profile, AddressValues? DeliveryValues);
}
