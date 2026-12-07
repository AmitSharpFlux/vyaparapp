using Vyapar.Api.Modules.Shops;
using Vyapar.Api.Modules.Shops.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Domain.Validation;

namespace Vyapar.Infrastructure.IntegrationTests;

public sealed class ShopValidationTests
{
    [Theory]
    [InlineData("27AAPFU0939F1ZV", true)]   // published sample GSTIN with a valid check character
    [InlineData("27AAPFU0939F1ZA", false)]  // wrong check character
    [InlineData("27aapfu0939f1zv", false)]  // must be upper case (normalized before validation)
    [InlineData("00AAPFU0939F1ZV", false)]  // invalid state code
    [InlineData("27AAPFU0939F1Y5", false)]  // 14th character must be 'Z'
    [InlineData("27AAPFU0939F1Z", false)]
    public void GstinFormatAndChecksumAreValidated(string gstin, bool expected) =>
        Assert.Equal(expected, TaxIdentifierValidator.IsValidGstin(gstin));

    [Theory]
    [InlineData("AAPFU0939F", true)]
    [InlineData("AAPF0939F1", false)]
    [InlineData("aapfu0939f", false)]
    [InlineData("AAPFU0939", false)]
    public void PanFormatIsValidated(string pan, bool expected) => Assert.Equal(expected, TaxIdentifierValidator.IsValidPan(pan));

    [Fact]
    public void ProfileIsNormalizedAndOptionalTaxIdsMayBeOmitted()
    {
        var profile = ShopProfileValidator.Validate(ShopTestData.Create(gstin: null, pan: null, mobile: "098765 43210"));
        Assert.Equal("+919876543210", profile.MobileNumber);
        Assert.Null(profile.Gstin);
        Assert.Null(profile.PanNumber);
        Assert.Equal("owner@sharma.example", profile.Email);
    }

    [Fact]
    public void TaxIdsAreUpperCasedAndPanMustMatchGstin()
    {
        var ok = ShopProfileValidator.Validate(ShopTestData.Create(gstin: "27aapfu0939f1zv", pan: "aapfu0939f"));
        Assert.Equal("27AAPFU0939F1ZV", ok.Gstin);
        Assert.Equal("AAPFU0939F", ok.PanNumber);

        var mismatch = Assert.Throws<RequestValidationException>(() => ShopProfileValidator.Validate(ShopTestData.Create(gstin: "27AAPFU0939F1ZV", pan: "ABCDE1234F")));
        Assert.Contains(nameof(CreateShopRequest.PanNumber), mismatch.Errors.Keys);
    }

    [Fact]
    public void InvalidFieldsAreReportedTogether()
    {
        var error = Assert.Throws<RequestValidationException>(() => ShopProfileValidator.Validate(
            ShopTestData.Create(businessType: "casino", mobile: "12345", pinCode: "012345", gstin: "BADGSTIN", pan: "BAD")));
        Assert.Equal(
            ["BusinessType", "Gstin", "MobileNumber", "PanNumber", "PinCode"],
            error.Errors.Keys.Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void NonIndianShopsUseInternationalFormats()
    {
        var profile = ShopProfileValidator.Validate(ShopTestData.Create(country: "United Arab Emirates", mobile: "+971501234567", pinCode: "00000"));
        Assert.Equal("+971501234567", profile.MobileNumber);
    }

    [Fact]
    public async Task LogoValidatorAcceptsRasterImagesOnly()
    {
        const long max = 2 * 1024 * 1024;
        var png = await ShopLogoValidator.ValidateAsync("logo.PNG", ShopTestData.Png.Length, new MemoryStream(ShopTestData.Png), max, default);
        Assert.Equal("image/png", png.ContentType);

        var jpeg = await ShopLogoValidator.ValidateAsync("logo.jpeg", 16, new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0, .. new byte[12]]), max, default);
        Assert.Equal(".jpg", jpeg.Extension);

        byte[] webpBytes = [.. "RIFF"u8, 0, 0, 0, 0, .. "WEBP"u8, .. new byte[8]];
        Assert.Equal("image/webp", (await ShopLogoValidator.ValidateAsync("logo.webp", webpBytes.Length, new MemoryStream(webpBytes), max, default)).ContentType);

        byte[] exe = [0x4D, 0x5A, 0x90, 0x00, .. new byte[60]];
        await Assert.ThrowsAsync<RequestValidationException>(() => ShopLogoValidator.ValidateAsync("logo.png", exe.Length, new MemoryStream(exe), max, default));
        var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>"u8.ToArray();
        await Assert.ThrowsAsync<RequestValidationException>(() => ShopLogoValidator.ValidateAsync("logo.svg", svg.Length, new MemoryStream(svg), max, default));
        await Assert.ThrowsAsync<RequestValidationException>(() => ShopLogoValidator.ValidateAsync("logo.jpg", ShopTestData.Png.Length, new MemoryStream(ShopTestData.Png), max, default));
        await Assert.ThrowsAsync<RequestValidationException>(() => ShopLogoValidator.ValidateAsync("logo.png", max + 1, new MemoryStream(ShopTestData.Png), max, default));
        await Assert.ThrowsAsync<RequestValidationException>(() => ShopLogoValidator.ValidateAsync("logo.png", 0, new MemoryStream(), max, default));
    }
}

internal static class ShopTestData
{
    /// <summary>A 1x1 transparent PNG.</summary>
    public static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=");

    public static CreateShopRequest Create(
        string shopName = "Sharma Kirana",
        string businessType = "grocery_store",
        string mobile = "9876543210",
        string pinCode = "411001",
        string country = "India",
        string? gstin = "27AAPFU0939F1ZV",
        string? pan = "AAPFU0939F") => new()
    {
        ShopName = shopName,
        LegalBusinessName = "Sharma Traders Pvt Ltd",
        BusinessType = businessType,
        OwnerName = "Ravi Sharma",
        MobileNumber = mobile,
        Email = "Owner@Sharma.example",
        Address = "12 MG Road",
        City = "Pune",
        State = "Maharashtra",
        Country = country,
        PinCode = pinCode,
        Gstin = gstin,
        PanNumber = pan,
        Description = "Neighbourhood grocery",
    };
}
