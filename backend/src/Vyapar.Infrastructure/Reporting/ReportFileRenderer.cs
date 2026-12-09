using System.Globalization;
using Microsoft.Extensions.Options;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Vyapar.Application.Reports;
using Vyapar.Application.Spreadsheets;
using Vyapar.Infrastructure.Pdf;

namespace Vyapar.Infrastructure.Reporting;

/// <summary>
/// Writes a report table as CSV, Excel (text cells, never formulas) or an A4 landscape PDF. Every format carries the
/// same rows and the same totals; money is written with two decimals and quantities as stored.
/// </summary>
public sealed class ReportFileRenderer(ITabularFileService tabular, IOptions<InvoicePdfOptions> pdfOptions) : IReportFileRenderer
{
    /// <summary>PDF is meant for printing and sharing: larger exports must use CSV or Excel.</summary>
    public const int MaxPdfRows = 10_000;

    private const string Accent = "#1F3A5F";
    private const string Border = "#C9D1DB";
    private const string Shade = "#F2F5F8";

    public string ContentType(string format) => format switch
    {
        ReportFormats.Csv => "text/csv",
        ReportFormats.Xlsx => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ReportFormats.Pdf => "application/pdf",
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    public async Task RenderAsync(ReportTable table, string format, string? subtitle, Stream destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(destination);
        if (format == ReportFormats.Pdf)
        {
            var bytes = RenderPdf(table, subtitle);
            await destination.WriteAsync(bytes, cancellationToken);
            return;
        }

        var headers = table.Columns.Select(x => x.Label).ToList();
        var rows = table.Rows.Select(r => (IReadOnlyList<string?>)table.Columns.Select(c => Format(c, r.GetValueOrDefault(c.Key), false)).ToList());
        if (table.Totals.Count > 0) rows = rows.Append(TotalsRow(table, false));
        var sheet = table.Title.Length > 31 ? table.Title[..31] : table.Title;
        await tabular.WriteAsync(destination, format == ReportFormats.Csv ? TabularFileFormat.Csv : TabularFileFormat.Xlsx,
            sheet, headers, rows, cancellationToken);
    }

    /// <summary>Text of one cell. <paramref name="display"/> turns status codes into words (PDF only).</summary>
    public static string? Format(ReportColumn column, object? value, bool display)
    {
        ArgumentNullException.ThrowIfNull(column);
        return value switch
        {
            null => null,
            decimal d when column.Type == ReportColumnTypes.Money => d.ToString("0.00", CultureInfo.InvariantCulture),
            decimal d => d.ToString("0.####", CultureInfo.InvariantCulture),
            DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateTimeOffset d => d.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture),
            bool b => b ? "Yes" : "No",
            string s when display && column.Type == ReportColumnTypes.Status => Humanize(s),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString(),
        };
    }

    private static string Humanize(string code) =>
        code.Length == 0 ? code : char.ToUpperInvariant(code[0]) + code[1..].Replace('_', ' ');

    private static List<string?> TotalsRow(ReportTable table, bool display) =>
        table.Columns.Select((c, i) => table.Totals.TryGetValue(c.Key, out var v) ? Format(c, v, display) : i == 0 ? "Total" : null).ToList();

    private byte[] RenderPdf(ReportTable table, string? subtitle)
    {
        EnsureLicense();
        var numeric = table.Columns.Select(c => c.Type is ReportColumnTypes.Money or ReportColumnTypes.Quantity or ReportColumnTypes.Count).ToArray();
        return Document.Create(container => container.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(24);
            page.DefaultTextStyle(x => x.FontSize(7.5f).FontColor("#1D2733"));
            page.Header().PaddingBottom(6).Column(column =>
            {
                column.Item().Text(table.Title).FontSize(13).Bold().FontColor(Accent);
                if (!string.IsNullOrWhiteSpace(subtitle)) column.Item().Text(subtitle).FontColor("#5F6B7A");
                if (!string.IsNullOrWhiteSpace(table.Note)) column.Item().Text(table.Note).Italic().FontColor("#5F6B7A");
            });
            page.Content().Table(t =>
            {
                t.ColumnsDefinition(columns =>
                {
                    foreach (var _ in table.Columns) columns.RelativeColumn();
                });
                t.Header(header =>
                {
                    for (var i = 0; i < table.Columns.Count; i++)
                    {
                        var cell = header.Cell().Background(Accent).Padding(3);
                        (numeric[i] ? cell.AlignRight() : cell).Text(table.Columns[i].Label).FontColor(Colors.White).Bold();
                    }
                });
                var index = 0;
                foreach (var row in table.Rows)
                {
                    var background = index++ % 2 == 1 ? Shade : "#FFFFFF";
                    for (var i = 0; i < table.Columns.Count; i++)
                    {
                        var cell = t.Cell().Background(background).BorderBottom(0.5f).BorderColor(Border).Padding(3);
                        (numeric[i] ? cell.AlignRight() : cell).Text(Format(table.Columns[i], row.GetValueOrDefault(table.Columns[i].Key), true) ?? string.Empty);
                    }
                }
                if (table.Totals.Count > 0)
                {
                    var totals = TotalsRow(table, true);
                    for (var i = 0; i < table.Columns.Count; i++)
                    {
                        var cell = t.Cell().BorderTop(1).BorderColor(Accent).Padding(3);
                        (numeric[i] ? cell.AlignRight() : cell).Text(totals[i] ?? string.Empty).Bold();
                    }
                }
            });
            page.Footer().AlignRight().Text(x =>
            {
                x.Span("Page ");
                x.CurrentPageNumber();
                x.Span(" of ");
                x.TotalPages();
            });
        })).WithMetadata(new DocumentMetadata { Title = table.Title, Creator = "Vyapar" }).GeneratePdf();
    }

    private void EnsureLicense()
    {
        QuestPDF.Settings.License = pdfOptions.Value.QuestPdfLicense switch
        {
            "Community" => LicenseType.Community,
            "Professional" => LicenseType.Professional,
            "Enterprise" => LicenseType.Enterprise,
            _ => throw new InvalidOperationException("Set InvoicePdf:QuestPdfLicense to generate PDF reports."),
        };
    }
}
