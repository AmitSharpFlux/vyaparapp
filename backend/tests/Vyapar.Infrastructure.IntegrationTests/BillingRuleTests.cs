using Microsoft.Extensions.Options;
using Vyapar.Api.Modules.Billing;
using Vyapar.Application.Billing;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Orders;
using Vyapar.Infrastructure.Pdf;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>Pure billing rules: numbering, money, statuses, amount in words and PDF rendering. No database.</summary>
public sealed class BillingRuleTests
{
    [Theory]
    [InlineData("2026-12-07", 4, 2026, "2026-27")]
    [InlineData("2027-03-31", 4, 2026, "2026-27")]
    [InlineData("2027-04-01", 4, 2027, "2027-28")]
    [InlineData("2026-12-07", 1, 2026, "2026")]
    [InlineData("2099-01-15", 4, 2098, "2098-99")]
    public void FinancialYearFollowsTheConfiguredStartMonth(string date, int startMonth, int startYear, string label)
    {
        var year = FinancialYear.For(DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture), startMonth);
        Assert.Equal(startYear, year.StartYear);
        Assert.Equal(label, year.Label);
        Assert.Equal(new DateOnly(startYear, startMonth, 1), year.StartDate);
        Assert.Equal(year.StartDate.AddYears(1).AddDays(-1), year.EndDate);
    }

    [Fact]
    public void InvoiceNumbersFollowPrefixSequenceAndFinancialYearSuffix()
    {
        var year = new FinancialYear(2026, 4);
        var settings = new InvoiceNumberSetting { Prefix = "INV-", SuffixMode = InvoiceNumberSuffixModes.FinancialYearStart, SuffixSeparator = "-" };
        Assert.Equal("INV-1000-26", InvoiceNumberFormatter.Format(settings, year, 1000));
        Assert.Equal("2026-27", InvoiceNumberFormatter.PeriodKey(settings, year));

        settings.SuffixMode = InvoiceNumberSuffixModes.FinancialYearEnd;
        Assert.Equal("INV-7-27", InvoiceNumberFormatter.Format(settings, year, 7));
        settings.SuffixMode = InvoiceNumberSuffixModes.FinancialYearFull;
        settings.SuffixSeparator = "/";
        settings.MinimumDigits = 5;
        Assert.Equal("INV-00042/2026-27", InvoiceNumberFormatter.Format(settings, year, 42));
        settings.SuffixMode = InvoiceNumberSuffixModes.Custom;
        settings.CustomSuffix = "A";
        Assert.Equal("INV-00042/A", InvoiceNumberFormatter.Format(settings, year, 42));
        settings.SuffixMode = InvoiceNumberSuffixModes.None;
        settings.ResetEveryFinancialYear = false;
        Assert.Equal("INV-123456", InvoiceNumberFormatter.Format(settings, year, 123456));
        Assert.Equal("all", InvoiceNumberFormatter.PeriodKey(settings, year));
        Assert.Throws<ArgumentOutOfRangeException>(() => InvoiceNumberFormatter.Format(settings, year, 0));
    }

    [Theory]
    [InlineData("0", "Rupees Zero Only")]
    [InlineData("1", "Rupees One Only")]
    [InlineData("118", "Rupees One Hundred Eighteen Only")]
    [InlineData("1000.50", "Rupees One Thousand and Fifty Paise Only")]
    [InlineData("125050.75", "Rupees One Lakh Twenty-Five Thousand Fifty and Seventy-Five Paise Only")]
    [InlineData("10000000", "Rupees One Crore Only")]
    [InlineData("2345678901.01", "Rupees Two Hundred Thirty-Four Crore Fifty-Six Lakh Seventy-Eight Thousand Nine Hundred One and One Paise Only")]
    public void AmountsAreWrittenInTheIndianSystem(string amount, string words) =>
        Assert.Equal(words, IndianAmountInWords.Convert(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void PaymentStatusFollowsTotalsAndDueDates()
    {
        var today = new DateOnly(2026, 12, 7);
        Assert.Equal("unpaid", InvoiceMath.StoredPaymentStatus(InvoiceStatuses.Issued, 100, 0));
        Assert.Equal("partially_paid", InvoiceMath.StoredPaymentStatus(InvoiceStatuses.Issued, 100, 0.01m));
        Assert.Equal("paid", InvoiceMath.StoredPaymentStatus(InvoiceStatuses.Issued, 100, 100));
        Assert.Equal("paid", InvoiceMath.StoredPaymentStatus(InvoiceStatuses.Issued, 0, 0));
        Assert.Equal("cancelled", InvoiceMath.StoredPaymentStatus(InvoiceStatuses.Cancelled, 100, 0));

        Assert.Equal("unpaid", InvoiceMath.EffectivePaymentStatus("unpaid", today, today));
        Assert.Equal("overdue", InvoiceMath.EffectivePaymentStatus("unpaid", today.AddDays(-1), today));
        Assert.Equal("overdue", InvoiceMath.EffectivePaymentStatus("partially_paid", today.AddDays(-45), today));
        Assert.Equal("paid", InvoiceMath.EffectivePaymentStatus("paid", today.AddDays(-45), today));
        Assert.Equal("cancelled", InvoiceMath.EffectivePaymentStatus("cancelled", today.AddDays(-45), today));
        Assert.Equal(45, InvoiceMath.DaysOverdue("overdue", today.AddDays(-45), today));
        Assert.Equal(0, InvoiceMath.DaysOverdue("unpaid", today.AddDays(3), today));

        Assert.Equal("current", InvoiceMath.AgeingBucket(0));
        Assert.Equal("1_30", InvoiceMath.AgeingBucket(30));
        Assert.Equal("31_60", InvoiceMath.AgeingBucket(31));
        Assert.Equal("61_90", InvoiceMath.AgeingBucket(90));
        Assert.Equal("over_90", InvoiceMath.AgeingBucket(91));

        Assert.Equal(0.48m, InvoiceMath.RoundOffToRupee(235.52m));
        Assert.Equal(-0.49m, InvoiceMath.RoundOffToRupee(235.49m));
        Assert.Equal(0m, InvoiceMath.RoundOffToRupee(236m));
    }

    [Fact]
    public void OrderBecomesPaidOnlyWhenEverythingBillableIsInvoicedAndSettled()
    {
        var item = new OrderItem { ProductNameSnapshot = "Rice", SkuCodeSnapshot = "R", UnitNameSnapshot = "kg", Quantity = 10 };
        var order = new Order { OrderNumber = "ORD-1", FulfillmentType = "collection", IsBulkOrder = true };
        order.Items.Add(item);
        var paidInvoice = new Invoice
        {
            InvoiceNumber = "INV-1", SequenceKey = "2026-27", FinancialYear = "2026-27", InvoiceType = InvoiceTypes.Fulfillment,
            CurrencyCode = "INR", OrderNumberSnapshot = "ORD-1", CustomerNameSnapshot = "C", ShopSnapshotJson = "{}",
            CustomerSnapshotJson = "{}", GrandTotal = 400, AmountPaid = 400, OutstandingAmount = 0,
        };
        List<InvoicedQuantity> fourInvoiced = [new(item.OrderItemId, Guid.NewGuid(), 4)];

        Assert.Equal("unpaid", BillingSupport.OrderPaymentStatus(order, [], []));
        Assert.Equal("partially_paid", BillingSupport.OrderPaymentStatus(order, [paidInvoice], fourInvoiced));
        List<InvoicedQuantity> allInvoiced = [new(item.OrderItemId, Guid.NewGuid(), 10)];
        Assert.Equal("paid", BillingSupport.OrderPaymentStatus(order, [paidInvoice], allInvoiced));

        // A closed remainder makes only the fulfilled quantity billable.
        var fulfillment = new OrderFulfillment { FulfillmentType = "collection", Status = OrderFulfillmentStatuses.Completed };
        fulfillment.Items.Add(new OrderFulfillmentItem { OrderItemId = item.OrderItemId, PlannedQuantity = 4, FulfilledQuantity = 4 });
        order.Fulfillments.Add(fulfillment);
        order.RemainingClosedAt = DateTimeOffset.UtcNow;
        Assert.Equal("paid", BillingSupport.OrderPaymentStatus(order, [paidInvoice], fourInvoiced));
    }

    [Fact]
    public void PdfRendersMultiplePagesWithLogoAndCancellationMark()
    {
        var renderer = new QuestInvoicePdfRenderer(Options.Create(new InvoicePdfOptions { QuestPdfLicense = "Community" }));
        var lines = Enumerable.Range(1, 80).Select(i => new InvoiceLineDocument(
            i, $"Basmati Rice Premium {i}", "RICE-1KG · 1 kg packet", "100630", 2, "packet", 118, i % 3 == 0 ? 10 : 0,
            200, 18, 36, 236)).ToList();
        var party = new InvoicePartyDocument("Sharma Kirana", "Sharma Traders Pvt Ltd", ["12 MG Road", "Pune, Maharashtra, 411001"],
            "27AAPFU0939F1ZV", "AAPFU0939F", "+919876543210", "owner@example.com", "Maharashtra", null);
        var document = new InvoiceDocument(
            "INV-1000-26", new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 22), "Net 15 days", "ORD-000001", "INR", "Maharashtra",
            false, null, party, party with { Name = "Asha Traders", Code = "CUS-000001" }, null, ShopTestData.Png, lines,
            [new InvoiceTaxSummaryDocument("100630", 18, 16000, 1440, 1440, 0, 2880)],
            [new InvoiceAdjustmentDocument("Delivery charge", 50), new InvoiceAdjustmentDocument("Round off", -0.4m)],
            18880, 0, 16000, 1440, 1440, 0, 2880, 18929.60m, 5000, 13929.60m, "Partially paid",
            IndianAmountInWords.Convert(18929.60m), [new InvoicePaymentDocument(new DateOnly(2026, 12, 7), "PAY-000001", "UPI", "UTR123", 5000)],
            "UPI: sharma@upi", "Thank you", "Goods once sold are not taken back.", "Visit again", DateTimeOffset.UtcNow);

        var pdf = renderer.Render(document);
        Assert.True(pdf.Length > 2000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.True(PageCount(pdf) >= 2, "80 lines must flow onto more than one page.");

        var cancelled = renderer.Render(document with { IsCancelled = true, CancellationReason = "Wrong customer", Logo = null });
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(cancelled, 0, 4));
        Assert.NotEqual(pdf.Length, cancelled.Length);
    }

    [Fact]
    public void PdfRendererRequiresAnExplicitLicenceChoice() =>
        Assert.Throws<InvalidOperationException>(() =>
            new QuestInvoicePdfRenderer(Options.Create(new InvoicePdfOptions { QuestPdfLicense = "" })));

    internal static int PageCount(byte[] pdf)
    {
        var text = System.Text.Encoding.Latin1.GetString(pdf);
        return System.Text.RegularExpressions.Regex.Count(text, @"/Type\s*/Page[^s]");
    }
}
