namespace Vyapar.Domain.Entities.Shops;

/// <summary>
/// Allowed values for coded shop fields. These are option lists, not business settings:
/// the chosen value per shop is stored in <c>shops</c> / <c>shop_settings</c>.
/// </summary>
public static class ShopReferenceData
{
    public const string TaxModeInclusive = "inclusive";
    public const string TaxModeExclusive = "exclusive";
    public const string PriceLockAtConfirmation = "at_confirmation";
    public const string PriceLockAtFulfillment = "at_fulfillment";

    public static readonly IReadOnlyList<ReferenceOption> BusinessTypes =
    [
        new("grocery_store", "Grocery Store"),
        new("wholesale_grocery", "Wholesale Grocery"),
        new("retail_store", "Retail Store"),
        new("supermarket", "Supermarket"),
        new("general_store", "General Store"),
        new("other", "Other"),
    ];

    public static readonly IReadOnlyList<ReferenceOption> Languages =
    [
        new("en", "English"),
        new("hi", "Hindi"),
        new("mr", "Marathi"),
        new("gu", "Gujarati"),
        new("bn", "Bengali"),
        new("ta", "Tamil"),
        new("te", "Telugu"),
        new("kn", "Kannada"),
        new("ml", "Malayalam"),
        new("pa", "Punjabi"),
    ];

    public static readonly IReadOnlyList<ReferenceOption> DateFormats =
    [
        new("dd/MM/yyyy", "31/12/2026"),
        new("dd-MM-yyyy", "31-12-2026"),
        new("MM/dd/yyyy", "12/31/2026"),
        new("yyyy-MM-dd", "2026-12-31"),
        new("dd MMM yyyy", "31 Dec 2026"),
    ];

    public static readonly IReadOnlyList<ReferenceOption> Currencies =
    [
        new("INR", "Indian Rupee (₹)"),
        new("USD", "US Dollar ($)"),
        new("AED", "UAE Dirham"),
        new("NPR", "Nepalese Rupee"),
        new("BDT", "Bangladeshi Taka"),
        new("LKR", "Sri Lankan Rupee"),
    ];

    public static readonly IReadOnlyList<ReferenceOption> GstCalculationModes =
    [
        new(TaxModeExclusive, "Exclusive (tax added on top of price)"),
        new(TaxModeInclusive, "Inclusive (price already includes tax)"),
    ];

    public static readonly IReadOnlyList<ReferenceOption> PriceLockModes =
    [
        new(PriceLockAtConfirmation, "Price locked at order confirmation"),
        new(PriceLockAtFulfillment, "Price locked at collection/fulfillment"),
    ];

    public static bool IsValid(IReadOnlyList<ReferenceOption> options, string? code) =>
        code is not null && options.Any(option => option.Code == code);
}

public sealed record ReferenceOption(string Code, string Label);
