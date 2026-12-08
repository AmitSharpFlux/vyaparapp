using System.Text;

namespace Vyapar.Application.Billing;

/// <summary>
/// Converts an amount to words using the Indian numbering system (thousand, lakh, crore), e.g.
/// 1,25,050.75 → "Rupees One Lakh Twenty-Five Thousand Fifty and Seventy-Five Paise Only".
/// </summary>
public static class IndianAmountInWords
{
    private static readonly string[] Ones =
    [
        "Zero", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten",
        "Eleven", "Twelve", "Thirteen", "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen",
    ];

    private static readonly string[] Tens =
        ["", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety"];

    public static string Convert(decimal amount, string currencyCode = "INR")
    {
        if (amount < 0) return "Minus " + Convert(-amount, currencyCode);
        var rounded = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        var whole = decimal.Truncate(rounded);
        var fraction = (int)((rounded - whole) * 100);
        var (major, minor) = currencyCode == "INR" ? ("Rupees", "Paise") : (currencyCode, "Cents");

        var text = new StringBuilder(major).Append(' ').Append(Words(whole));
        if (fraction > 0) text.Append(" and ").Append(Words(fraction)).Append(' ').Append(minor);
        return text.Append(" Only").ToString();
    }

    private static string Words(decimal number)
    {
        if (number == 0) return Ones[0];
        var parts = new List<string>();
        var crores = decimal.Truncate(number / 10_000_000);
        var rest = (long)(number - crores * 10_000_000);
        if (crores > 0) parts.Add(Words(crores) + " Crore");
        if (rest >= 100_000) { parts.Add(BelowHundred((int)(rest / 100_000)) + " Lakh"); rest %= 100_000; }
        if (rest >= 1_000) { parts.Add(BelowHundred((int)(rest / 1_000)) + " Thousand"); rest %= 1_000; }
        if (rest >= 100) { parts.Add(Ones[rest / 100] + " Hundred"); rest %= 100; }
        if (rest > 0) parts.Add(BelowHundred((int)rest));
        return string.Join(' ', parts);
    }

    private static string BelowHundred(int number) => number switch
    {
        < 20 => Ones[number],
        _ when number % 10 == 0 => Tens[number / 10],
        _ => Tens[number / 10] + "-" + Ones[number % 10],
    };
}
