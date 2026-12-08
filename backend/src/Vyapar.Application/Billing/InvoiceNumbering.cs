using System.Globalization;
using Vyapar.Domain.Entities.Billing;

namespace Vyapar.Application.Billing;

/// <summary>A financial year, e.g. 1 April 2026 to 31 March 2027 (label <c>2026-27</c>).</summary>
public readonly record struct FinancialYear(int StartYear, int StartMonth)
{
    public DateOnly StartDate => new(StartYear, StartMonth, 1);
    public DateOnly EndDate => StartDate.AddYears(1).AddDays(-1);

    /// <summary><c>2026-27</c> for a year starting in 2026 that crosses into 2027; <c>2026</c> for a calendar year.</summary>
    public string Label => StartMonth == 1
        ? StartYear.ToString(CultureInfo.InvariantCulture)
        : $"{StartYear}-{(StartYear + 1) % 100:00}";

    public static FinancialYear For(DateOnly date, int startMonth)
    {
        if (startMonth is < 1 or > 12)
            throw new ArgumentOutOfRangeException(nameof(startMonth), "The financial year must start in a month from 1 to 12.");
        return new FinancialYear(date.Month >= startMonth ? date.Year : date.Year - 1, startMonth);
    }
}

/// <summary>Pure invoice-number formatting shared by generation and the settings preview.</summary>
public static class InvoiceNumberFormatter
{
    public const string AllPeriodsKey = "all";

    /// <summary>Sequence period: the financial-year label when numbers restart every year, otherwise one shared period.</summary>
    public static string PeriodKey(InvoiceNumberSetting settings, FinancialYear year)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.ResetEveryFinancialYear ? year.Label : AllPeriodsKey;
    }

    public static string Suffix(InvoiceNumberSetting settings, FinancialYear year)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.SuffixMode switch
        {
            InvoiceNumberSuffixModes.FinancialYearStart => (year.StartYear % 100).ToString("00", CultureInfo.InvariantCulture),
            InvoiceNumberSuffixModes.FinancialYearEnd => ((year.StartMonth == 1 ? year.StartYear : year.StartYear + 1) % 100)
                .ToString("00", CultureInfo.InvariantCulture),
            InvoiceNumberSuffixModes.FinancialYearFull => year.Label,
            InvoiceNumberSuffixModes.Custom => settings.CustomSuffix ?? string.Empty,
            _ => string.Empty,
        };
    }

    /// <summary>Example: prefix <c>INV-</c>, number 1000, separator <c>-</c>, FY 2026-27 start-year suffix gives <c>INV-1000-26</c>.</summary>
    public static string Format(InvoiceNumberSetting settings, FinancialYear year, long number)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (number < 1) throw new ArgumentOutOfRangeException(nameof(number), "Invoice numbers start at 1.");
        var digits = number.ToString(CultureInfo.InvariantCulture);
        if (settings.MinimumDigits > digits.Length) digits = digits.PadLeft(settings.MinimumDigits, '0');
        var suffix = Suffix(settings, year);
        return suffix.Length == 0
            ? settings.Prefix + digits
            : settings.Prefix + digits + settings.SuffixSeparator + suffix;
    }
}
