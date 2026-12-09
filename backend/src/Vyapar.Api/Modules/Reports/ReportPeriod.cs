using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Reports;

namespace Vyapar.Api.Modules.Reports;

/// <summary>
/// Turns a date preset or custom range into shop-local dates and the matching UTC instants. A local date range
/// [From, To] covers the instants [start of From, start of To + 1 day) in the shop's time zone, so date columns
/// (invoice, payment, return dates) and timestamp columns (order creation, customer joining) agree.
/// </summary>
public static class ReportPeriod
{
    public const string Today = "today";
    public const string Yesterday = "yesterday";
    public const string Last7Days = "last_7_days";
    public const string Last30Days = "last_30_days";
    public const string ThisMonth = "this_month";
    public const string PreviousMonth = "previous_month";
    public const string All = "all";
    public const string Custom = "custom";

    public static readonly IReadOnlyList<string> Presets = [Today, Yesterday, Last7Days, Last30Days, ThisMonth, PreviousMonth, All, Custom];

    public sealed record Range(string Preset, DateOnly? From, DateOnly? To);

    /// <summary>Resolves the range; with no preset and no dates the report's default range applies.</summary>
    public static Range Resolve(string? preset, DateOnly? from, DateOnly? to, DateOnly today, string defaultRange)
    {
        var name = string.IsNullOrWhiteSpace(preset)
            ? from is not null || to is not null ? Custom
                : defaultRange == ReportDefaultRanges.Month ? ThisMonth : All
            : preset.Trim().ToLowerInvariant();
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var range = name switch
        {
            Today => new Range(name, today, today),
            Yesterday => new Range(name, today.AddDays(-1), today.AddDays(-1)),
            Last7Days => new Range(name, today.AddDays(-6), today),
            Last30Days => new Range(name, today.AddDays(-29), today),
            ThisMonth => new Range(name, monthStart, today),
            PreviousMonth => new Range(name, monthStart.AddMonths(-1), monthStart.AddDays(-1)),
            All => new Range(name, null, null),
            Custom => new Range(name, from, to),
            _ => throw new RequestValidationException("preset", "Use one of: " + string.Join(", ", Presets) + "."),
        };
        if (range.From is DateOnly f && range.To is DateOnly t && f > t)
            throw new RequestValidationException("from", "The start date must be on or before the end date.");
        return range;
    }

    public static TimeZoneInfo Zone(string? timeZone)
    {
        try
        {
            return string.IsNullOrWhiteSpace(timeZone) ? TimeZoneInfo.Utc : TimeZoneInfo.FindSystemTimeZoneById(timeZone);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    /// <summary>The instant the local date starts in the zone.</summary>
    public static DateTimeOffset StartOf(DateOnly date, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local)) local = local.AddHours(1);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
    }

    public static DateOnly TodayIn(TimeZoneInfo zone, DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
}
