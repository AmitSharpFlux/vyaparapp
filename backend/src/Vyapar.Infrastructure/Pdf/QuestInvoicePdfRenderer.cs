using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Vyapar.Application.Billing;

namespace Vyapar.Infrastructure.Pdf;

public sealed class InvoicePdfOptions
{
    public const string SectionName = "InvoicePdf";

    /// <summary>
    /// QuestPDF licence tier: <c>Community</c>, <c>Professional</c> or <c>Enterprise</c>. The Community licence
    /// is free only for organisations under the vendor's annual revenue threshold; confirm eligibility before production.
    /// </summary>
    public string QuestPdfLicense { get; set; } = string.Empty;
}

/// <summary>A4, print-friendly tax invoice. Content flows across pages; table headers repeat on every page.</summary>
public sealed class QuestInvoicePdfRenderer : IInvoicePdfRenderer
{
    private const string Accent = "#1F3A5F";
    private const string Muted = "#5F6B7A";
    private const string Border = "#C9D1DB";
    private const string Shade = "#F2F5F8";
    private static readonly string[] InterStateTaxTitles = ["HSN/SAC", "Rate", "Taxable", "IGST", "Total tax"];
    private static readonly string[] IntraStateTaxTitles = ["HSN/SAC", "Rate", "Taxable", "CGST", "SGST", "Total tax"];
    private static readonly string[] PaymentTitles = ["Date", "Receipt no.", "Method", "Reference", "Amount"];

    public QuestInvoicePdfRenderer(IOptions<InvoicePdfOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        QuestPDF.Settings.License = options.Value.QuestPdfLicense switch
        {
            "Community" => LicenseType.Community,
            "Professional" => LicenseType.Professional,
            "Enterprise" => LicenseType.Enterprise,
            _ => throw new InvalidOperationException(
                "Set InvoicePdf:QuestPdfLicense to Community, Professional or Enterprise to generate invoice PDFs."),
        };
    }

    public byte[] Render(InvoiceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Document.Create(container => container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(28);
            page.PageColor(Colors.White);
            page.DefaultTextStyle(x => x.FontSize(8.5f).FontColor("#1D2733"));

            page.Header().Element(x => Header(x, document));
            page.Content().PaddingVertical(8).Element(x => Body(x, document));
            page.Footer().Element(x => Footer(x, document));
            if (document.IsCancelled)
            {
                page.Foreground().AlignCenter().AlignMiddle()
                    .Text("CANCELLED").FontSize(72).Bold().FontColor("#E5393540");
            }
        })).WithMetadata(new DocumentMetadata
        {
            Title = "Invoice " + document.InvoiceNumber,
            Author = document.Seller.Name,
            Subject = "Tax invoice",
            Creator = "Vyapar",
            CreationDate = document.GeneratedAt,
            ModifiedDate = document.GeneratedAt,
        }).GeneratePdf();
    }

    private static void Header(IContainer container, InvoiceDocument d)
    {
        container.Column(column =>
        {
            // Full seller block on the first page; a compact strip on the following pages.
            column.Item().ShowOnce().Row(row =>
            {
                if (d.Logo is { Length: > 0 } logo)
                {
                    // FitArea keeps the logo's aspect ratio inside a 64 x 64 pt box.
                    row.ConstantItem(70).Height(64).AlignLeft().AlignTop().Image(logo).FitArea();
                }
                row.RelativeItem().Column(seller =>
                {
                    seller.Item().Text(d.Seller.Name).FontSize(15).Bold().FontColor(Accent);
                    if (!string.IsNullOrWhiteSpace(d.Seller.LegalName) && d.Seller.LegalName != d.Seller.Name)
                        seller.Item().Text(d.Seller.LegalName).FontColor(Muted);
                    foreach (var line in d.Seller.AddressLines) seller.Item().Text(line);
                    var contact = Join(" · ", d.Seller.Phone, d.Seller.Email);
                    if (contact.Length > 0) seller.Item().Text(contact);
                    var ids = Join("   ", Label("GSTIN", d.Seller.Gstin), Label("PAN", d.Seller.Pan));
                    if (ids.Length > 0) seller.Item().Text(ids).SemiBold();
                });
                row.ConstantItem(190).Column(meta =>
                {
                    meta.Item().AlignRight().Text(d.CreditNote is not null ? "CREDIT NOTE" : d.Seller.Gstin is null ? "INVOICE" : "TAX INVOICE")
                        .FontSize(16).Bold().FontColor(Accent);
                    meta.Item().PaddingTop(4).Element(x => MetaTable(x, d));
                });
            });
            column.Item().SkipOnce().Row(row =>
            {
                row.RelativeItem().Text(d.Seller.Name).Bold().FontColor(Accent);
                row.RelativeItem().AlignRight().Text($"{(d.CreditNote is null ? "Invoice" : "Credit note")} {d.InvoiceNumber} · {Date(d.InvoiceDate)} (continued)").FontColor(Muted);
            });
            column.Item().PaddingTop(6).LineHorizontal(1.2f).LineColor(Accent);
        });
    }

    private static void MetaTable(IContainer container, InvoiceDocument d)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(c => { c.RelativeColumn(); c.RelativeColumn(1.3f); });
            void Row(string label, string? value)
            {
                if (string.IsNullOrWhiteSpace(value)) return;
                table.Cell().AlignRight().PaddingRight(6).Text(label).FontColor(Muted);
                table.Cell().AlignRight().Text(value).SemiBold();
            }
            if (d.CreditNote is { } note)
            {
                Row("Credit note no.", d.InvoiceNumber);
                Row("Credit note date", Date(d.InvoiceDate));
                Row("Against invoice", note.ReferenceInvoiceNumber);
                Row("Invoice date", Date(note.ReferenceInvoiceDate));
                Row("Return no.", note.ReturnNumber);
                Row("Place of supply", d.PlaceOfSupplyState);
                return;
            }
            Row("Invoice no.", d.InvoiceNumber);
            Row("Invoice date", Date(d.InvoiceDate));
            Row("Due date", Date(d.DueDate));
            Row("Order no.", d.OrderNumber);
            Row("Terms", d.PaymentTerms);
            Row("Place of supply", d.PlaceOfSupplyState);
        });
    }

    private static void Body(IContainer container, InvoiceDocument d)
    {
        container.Column(column =>
        {
            column.Spacing(10);
            if (d.IsCancelled)
            {
                column.Item().Background("#FDECEA").Border(1).BorderColor("#E53935").Padding(6)
                    .Text($"This invoice has been cancelled. Reason: {d.CancellationReason}").FontColor("#B71C1C").SemiBold();
            }
            if (d.CreditNote is { } credit)
            {
                column.Item().Background(Shade).Border(1).BorderColor(Border).Padding(6).Column(c =>
                {
                    c.Item().Text($"Credit issued against invoice {credit.ReferenceInvoiceNumber} dated {Date(credit.ReferenceInvoiceDate)} for goods returned under {credit.ReturnNumber}.");
                    c.Item().Text("Reason: " + credit.Reason);
                    if (!credit.TaxReversed) c.Item().Text("Value-only credit: GST charged on the original invoice is not reduced.").Italic();
                });
            }

            column.Item().Row(row =>
            {
                row.RelativeItem().Element(x => Party(x, "Bill to", d.Buyer));
                row.ConstantItem(12);
                row.RelativeItem().Element(x =>
                {
                    if (d.DeliveryAddress is null) Party(x, "Ship to", d.Buyer);
                    else x.Border(1).BorderColor(Border).Padding(6).Column(c =>
                    {
                        c.Item().Text("Ship to").FontSize(7.5f).Bold().FontColor(Muted);
                        c.Item().Text(d.DeliveryAddress);
                    });
                });
            });

            column.Item().Element(x => Lines(x, d));
            column.Item().Row(row =>
            {
                row.RelativeItem().PaddingRight(12).Column(left =>
                {
                    left.Spacing(8);
                    if (d.TaxSummary.Count > 0) left.Item().Element(x => TaxSummary(x, d));
                    left.Item().Column(words =>
                    {
                        words.Item().Text("Amount in words").FontSize(7.5f).Bold().FontColor(Muted);
                        words.Item().Text(d.AmountInWords).Italic();
                    });
                });
                row.ConstantItem(210).Element(x => Totals(x, d));
            });

            if (d.Payments.Count > 0) column.Item().Element(x => Payments(x, d));

            column.Item().Row(row =>
            {
                row.RelativeItem().Column(info =>
                {
                    info.Spacing(6);
                    Block(info, "Payment details", d.PaymentInstructions);
                    Block(info, "Notes", d.Notes);
                    Block(info, "Terms and conditions", d.TermsAndConditions);
                });
                row.ConstantItem(170).AlignBottom().Column(sign =>
                {
                    sign.Item().AlignRight().Text("For " + d.Seller.Name).SemiBold();
                    sign.Item().Height(36);
                    sign.Item().AlignRight().Text("Authorised signatory").FontColor(Muted);
                });
            });
        });
    }

    private static void Party(IContainer container, string title, InvoicePartyDocument party)
    {
        container.Border(1).BorderColor(Border).Padding(6).Column(c =>
        {
            c.Item().Text(title).FontSize(7.5f).Bold().FontColor(Muted);
            c.Item().Text(party.Name).SemiBold();
            if (!string.IsNullOrWhiteSpace(party.LegalName) && party.LegalName != party.Name) c.Item().Text(party.LegalName);
            foreach (var line in party.AddressLines) c.Item().Text(line);
            var contact = Join(" · ", party.Phone, party.Email);
            if (contact.Length > 0) c.Item().Text(contact);
            var ids = Join("   ", Label("GSTIN", party.Gstin), Label("State", party.State), Label("Code", party.Code));
            if (ids.Length > 0) c.Item().Text(ids);
        });
    }

    private static void Lines(IContainer container, InvoiceDocument d)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.ConstantColumn(18);
                c.RelativeColumn(3.4f);
                c.RelativeColumn(1.1f);
                c.RelativeColumn(1.3f);
                c.RelativeColumn(1.1f);
                c.RelativeColumn(1.3f);
                c.RelativeColumn(0.8f);
                c.RelativeColumn(1.1f);
                c.RelativeColumn(1.4f);
            });
            table.Header(header =>
            {
                foreach (var (text, right) in new[] { ("#", false), ("Item", false), ("Qty", true), ("Rate", true), ("Discount", true),
                             ("Taxable", true), ("GST %", true), ("GST", true), ("Amount", true) })
                {
                    var cell = header.Cell().Background(Accent).PaddingVertical(4).PaddingHorizontal(3);
                    (right ? cell.AlignRight() : cell).Text(text).FontColor(Colors.White).Bold().FontSize(7.5f);
                }
            });
            foreach (var line in d.Lines)
            {
                var background = line.LineNumber % 2 == 0 ? Shade : "#FFFFFF";
                IContainer Cell() => table.Cell().Background(background).BorderBottom(0.5f).BorderColor(Border)
                    .PaddingVertical(3).PaddingHorizontal(3);
                Cell().Text(line.LineNumber.ToString(CultureInfo.InvariantCulture));
                Cell().Column(c =>
                {
                    c.Item().Text(line.Description).SemiBold();
                    var details = Join(" · ", line.Details, Label("HSN/SAC", line.HsnSacCode));
                    if (details.Length > 0) c.Item().Text(details).FontSize(7).FontColor(Muted);
                });
                Cell().AlignRight().Text(Quantity(line.Quantity) + " " + line.Unit);
                Cell().AlignRight().Text(Money(line.UnitPrice));
                Cell().AlignRight().Text(line.DiscountAmount == 0 ? "–" : Money(line.DiscountAmount));
                Cell().AlignRight().Text(Money(line.TaxableAmount));
                Cell().AlignRight().Text(Percent(line.GstRate));
                Cell().AlignRight().Text(Money(line.TaxAmount));
                Cell().AlignRight().Text(Money(line.LineTotal)).SemiBold();
            }
        });
    }

    private static void TaxSummary(IContainer container, InvoiceDocument d)
    {
        var interState = d.IgstAmount > 0;
        container.Column(column =>
        {
            column.Item().PaddingBottom(2).Text("GST summary").FontSize(7.5f).Bold().FontColor(Muted);
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(c =>
                {
                    c.RelativeColumn(1.2f);
                    c.RelativeColumn(0.8f);
                    c.RelativeColumn(1.3f);
                    if (interState) c.RelativeColumn(1.2f);
                    else { c.RelativeColumn(1.2f); c.RelativeColumn(1.2f); }
                    c.RelativeColumn(1.2f);
                });
                table.Header(header =>
                {
                    foreach (var title in interState ? InterStateTaxTitles : IntraStateTaxTitles)
                        header.Cell().Background(Shade).BorderBottom(0.5f).BorderColor(Border).Padding(3).AlignRight()
                            .Text(title).Bold().FontSize(7);
                });
                foreach (var tax in d.TaxSummary)
                {
                    IContainer Cell() => table.Cell().BorderBottom(0.5f).BorderColor(Border).Padding(3).AlignRight();
                    Cell().Text(tax.HsnSacCode ?? "–").FontSize(7.5f);
                    Cell().Text(Percent(tax.GstRate)).FontSize(7.5f);
                    Cell().Text(Money(tax.TaxableAmount)).FontSize(7.5f);
                    if (interState) Cell().Text(Money(tax.IgstAmount)).FontSize(7.5f);
                    else
                    {
                        Cell().Text(Money(tax.CgstAmount)).FontSize(7.5f);
                        Cell().Text(Money(tax.SgstAmount)).FontSize(7.5f);
                    }
                    Cell().Text(Money(tax.TaxAmount)).FontSize(7.5f);
                }
            });
        });
    }

    private static void Totals(IContainer container, InvoiceDocument d)
    {
        container.Border(1).BorderColor(Border).Column(column =>
        {
            void Row(string label, decimal amount, bool emphasise = false, bool always = false)
            {
                if (amount == 0 && !always) return;
                column.Item().Background(emphasise ? Shade : "#FFFFFF").PaddingVertical(3).PaddingHorizontal(6).Row(row =>
                {
                    var labelText = row.RelativeItem().Text(label);
                    var valueText = row.ConstantItem(90).AlignRight().Text(Money(amount, d.CurrencyCode));
                    if (emphasise) { labelText.Bold(); valueText.Bold(); }
                });
            }
            Row("Subtotal", d.Subtotal, always: true);
            Row("Discount", -d.DiscountAmount);
            Row("Taxable value", d.TaxableAmount, always: true);
            Row("CGST", d.CgstAmount);
            Row("SGST", d.SgstAmount);
            Row("IGST", d.IgstAmount);
            foreach (var adjustment in d.Adjustments) Row(adjustment.Description, adjustment.Amount, always: true);
            column.Item().LineHorizontal(1).LineColor(Accent);
            if (d.CreditNote is not null)
            {
                Row("Total credit", d.GrandTotal, emphasise: true, always: true);
                return;
            }
            Row("Grand total", d.GrandTotal, emphasise: true, always: true);
            Row("Amount paid", d.AmountPaid, always: !d.IsCancelled);
            if (!d.IsCancelled) Row("Balance due", d.OutstandingAmount, emphasise: true, always: true);
            column.Item().PaddingVertical(3).PaddingHorizontal(6).AlignRight().Text("Status: " + d.PaymentStatusLabel)
                .FontSize(7.5f).FontColor(Muted);
        });
    }

    private static void Payments(IContainer container, InvoiceDocument d)
    {
        container.Column(column =>
        {
            column.Item().PaddingBottom(2).Text("Payments received").FontSize(7.5f).Bold().FontColor(Muted);
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(c =>
                {
                    c.RelativeColumn();
                    c.RelativeColumn();
                    c.RelativeColumn();
                    c.RelativeColumn(1.5f);
                    c.RelativeColumn();
                });
                table.Header(header =>
                {
                    foreach (var title in PaymentTitles)
                        header.Cell().Background(Shade).Padding(3).Text(title).Bold().FontSize(7);
                });
                foreach (var payment in d.Payments)
                {
                    IContainer Cell() => table.Cell().BorderBottom(0.5f).BorderColor(Border).Padding(3);
                    Cell().Text(Date(payment.PaymentDate));
                    Cell().Text(payment.PaymentNumber);
                    Cell().Text(payment.Method);
                    Cell().Text(payment.Reference ?? "–");
                    Cell().AlignRight().Text(Money(payment.Amount, d.CurrencyCode));
                }
            });
        });
    }

    private static void Block(ColumnDescriptor column, string title, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        column.Item().Column(c =>
        {
            c.Item().Text(title).FontSize(7.5f).Bold().FontColor(Muted);
            c.Item().Text(text);
        });
    }

    private static void Footer(IContainer container, InvoiceDocument d)
    {
        container.Column(column =>
        {
            column.Item().LineHorizontal(0.5f).LineColor(Border);
            column.Item().PaddingTop(3).Row(row =>
            {
                row.RelativeItem().Text(d.FooterText ?? (d.CreditNote is null ? "This is a computer-generated invoice." : "This is a computer-generated credit note.")).FontSize(7).FontColor(Muted);
                row.ConstantItem(90).AlignRight().Text(text =>
                {
                    text.DefaultTextStyle(x => x.FontSize(7).FontColor(Muted));
                    text.Span("Page ");
                    text.CurrentPageNumber();
                    text.Span(" of ");
                    text.TotalPages();
                });
            });
        });
    }

    private static string Date(DateOnly date) => date.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
    private static string Percent(decimal rate) => rate.ToString("0.##", CultureInfo.InvariantCulture) + "%";

    private static string Quantity(decimal quantity) => quantity.ToString("0.####", CultureInfo.InvariantCulture);

    private static string Money(decimal amount, string? currencyCode = null)
    {
        var prefix = currencyCode is null ? string.Empty : currencyCode == "INR" ? "Rs. " : currencyCode + " ";
        return (amount < 0 ? "-" : string.Empty) + prefix + IndianGrouping(Math.Abs(amount));
    }

    /// <summary>Indian digit grouping (12,34,567.89) without relying on the server's culture data.</summary>
    internal static string IndianGrouping(decimal amount)
    {
        var text = decimal.Round(amount, 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture);
        var whole = text[..^3];
        var builder = new StringBuilder();
        if (whole.Length > 3)
        {
            var head = whole[..^3];
            for (var i = 0; i < head.Length; i++)
            {
                if (i > 0 && (head.Length - i) % 2 == 0) builder.Append(',');
                builder.Append(head[i]);
            }
            builder.Append(',').Append(whole[^3..]);
        }
        else builder.Append(whole);
        return builder.Append(text[^3..]).ToString();
    }

    private static string Label(string label, string? value) => string.IsNullOrWhiteSpace(value) ? string.Empty : $"{label}: {value}";

    private static string Join(string separator, params string?[] values) =>
        string.Join(separator, values.Where(x => !string.IsNullOrWhiteSpace(x)));
}
