using Vyapar.Api.Modules.Customers;
using Vyapar.Domain.Entities.Customers;
using Vyapar.Domain.Validation;
using Vyapar.Infrastructure.Spreadsheets;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>Pure rules behind customer duplicate detection and export safety (no database).</summary>
public sealed class CustomerRuleTests
{
    [Theory]
    [InlineData("9876543210", "+919876543210")]
    [InlineData("098765 43210", "+919876543210")]
    [InlineData("+91-98765-43210", "+919876543210")]
    [InlineData("91 9876543210", "+919876543210")]
    [InlineData("+44 20 7946 0958", "+442079460958")]
    [InlineData("0044 20 7946 0958", "+442079460958")]
    public void PhoneNumbersNormalizeToE164KeepingCountryCode(string input, string expected) =>
        Assert.Equal(expected, PhoneNumberNormalizer.Normalize(input));

    [Theory]
    [InlineData("12345")]
    [InlineData("5876543210")]
    [InlineData("+0123456789")]
    [InlineData("abc")]
    public void InvalidPhoneNumbersAreRejected(string input) => Assert.Null(PhoneNumberNormalizer.Normalize(input));

    [Fact]
    public void InternationalNumbersCanBeDisallowed() =>
        Assert.Null(PhoneNumberNormalizer.Normalize("+44 20 7946 0958", allowInternational: false));

    [Fact]
    public void DuplicateMatchingNeedsStrongEvidence()
    {
        var existing = Existing();
        DuplicateProbe Probe(string? name = null, string? mobile = null, string? alt = null, string? wa = null, string? gstin = null, string? email = null, string? pin = null, Guid? exclude = null) =>
            new(name, mobile, alt, wa, gstin, email, pin, exclude);

        Assert.Equal(["mobile_number"], Reasons(Probe(mobile: "+919876500002")));               // calls the existing WhatsApp number
        Assert.Equal(["whatsapp_number"], Reasons(Probe(mobile: "+919000000000", wa: "+919876500001")));
        Assert.Equal(["gstin"], Reasons(Probe(gstin: existing.Gstin)));
        Assert.Equal(["name_and_contact"], Reasons(Probe(name: "ramesh kumar", pin: "411001")));
        Assert.Equal(["name_and_contact"], Reasons(Probe(name: "ramesh kumar", email: "RAMESH@EXAMPLE.COM")));
        Assert.Empty(Reasons(Probe(name: "ramesh kumar", pin: "560001")));
        Assert.Empty(Reasons(Probe(mobile: "+919876500001", exclude: existing.CustomerId)));
        Assert.Equal(["mobile_number", "gstin", "name_and_contact"], Reasons(Probe(name: "ramesh kumar", mobile: "+919876500001", gstin: existing.Gstin, pin: "411001")));

        string[] Reasons(DuplicateProbe probe) =>
            CustomerDuplicateDetector.Match(probe, [existing]).SelectMany(m => m.Reasons).ToArray();
    }

    [Theory]
    [InlineData("=SUM(A1)", "'=SUM(A1)")]
    [InlineData("@cmd", "'@cmd")]
    [InlineData("+cmd|' /C calc'!A0", "'+cmd|' /C calc'!A0")]
    [InlineData("-2+3", "'-2+3")]
    [InlineData("+919876543210", "+919876543210")]
    [InlineData("-500", "-500")]
    [InlineData("Plain", "Plain")]
    [InlineData("", "")]
    public void ExportNeutralizesFormulaLikeValues(string input, string expected) =>
        Assert.Equal(expected, TabularFileService.NeutralizeFormula(input));

    [Fact]
    public void ExportNeutralizesControlCharacterPrefixes()
    {
        Assert.Equal("'" + (char)9 + "x", TabularFileService.NeutralizeFormula((char)9 + "x"));
        Assert.Equal("'" + (char)13 + "x", TabularFileService.NeutralizeFormula((char)13 + "x"));
    }

    private static Customer Existing() => new()
    {
        CustomerCode = "CUS-000001",
        CustomerName = "Ramesh Kumar",
        NormalizedName = "ramesh kumar",
        MobileNumber = "+919876500001",
        WhatsAppNumber = "+919876500002",
        Gstin = "27AAPFU0939F1ZV",
        Email = "ramesh@example.com",
        BillingAddressLine1 = "1 Road",
        City = "Pune",
        State = "Maharashtra",
        Country = "India",
        PinCode = "411001",
    };
}
