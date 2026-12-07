using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using CsvHelper;
using CsvHelper.Configuration;
using Vyapar.Application.Spreadsheets;

namespace Vyapar.Infrastructure.Spreadsheets;

/// <summary>CSV (CsvHelper) and Excel .xlsx (ClosedXML) tables. Cells are always text; formulas are never written.</summary>
public sealed class TabularFileService : ITabularFileService
{
    private static readonly System.Buffers.SearchValues<char> NumberCharacters = System.Buffers.SearchValues.Create("0123456789 ");

    public async Task<TabularData> ReadAsync(Stream content, TabularFileFormat format, int maxRows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        return format == TabularFileFormat.Csv
            ? await ReadCsvAsync(content, maxRows, cancellationToken)
            : ReadXlsx(content, maxRows);
    }

    public async Task WriteAsync(Stream destination, TabularFileFormat format, string sheetName, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string?>> rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(rows);
        if (format == TabularFileFormat.Csv)
        {
            // UTF-8 with BOM so Excel opens Indian-language text correctly.
            await using var writer = new StreamWriter(destination, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), leaveOpen: true);
            await using var csv = new CsvWriter(writer, CultureInfo.InvariantCulture);
            foreach (var header in headers)
            {
                csv.WriteField(header);
            }

            await csv.NextRecordAsync();
            foreach (var row in rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var cell in row)
                {
                    csv.WriteField(NeutralizeFormula(cell));
                }

                await csv.NextRecordAsync();
            }

            return;
        }

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(sheetName);
        for (var c = 0; c < headers.Count; c++)
        {
            sheet.Cell(1, c + 1).SetValue(headers[c]);
            sheet.Cell(1, c + 1).Style.Font.Bold = true;
        }

        var r = 2;
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var c = 0; c < row.Count; c++)
            {
                var cell = sheet.Cell(r, c + 1);
                cell.SetValue(row[c] ?? string.Empty);
                cell.Style.NumberFormat.Format = "@";
            }

            r++;
        }

        sheet.SheetView.FreezeRows(1);
        sheet.Columns(1, headers.Count).AdjustToContents(1, Math.Min(r, 200));
        using var buffer = new MemoryStream();
        workbook.SaveAs(buffer);
        buffer.Position = 0;
        await buffer.CopyToAsync(destination, cancellationToken);
    }

    /// <summary>
    /// Prevents CSV formula injection: values starting with =, @, tab or CR, or with +/- followed by anything other
    /// than a plain number (so phone numbers like +919876543210 stay intact), are prefixed with an apostrophe.
    /// </summary>
    public static string? NeutralizeFormula(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        var first = value[0];
        if (first is '=' or '@' or '\t' or '\r')
        {
            return "'" + value;
        }

        if (first is '+' or '-')
        {
            var rest = value.AsSpan(1);
            var isPlainNumber = rest.Length > 0 && rest.IndexOfAnyExcept(NumberCharacters) < 0;
            return isPlainNumber ? value : "'" + value;
        }

        return value;
    }

    private static async Task<TabularData> ReadCsvAsync(Stream content, int maxRows, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(content, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var configuration = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            DetectDelimiter = true,
            BadDataFound = null,
            MissingFieldFound = null,
            TrimOptions = TrimOptions.Trim,
        };
        using var csv = new CsvReader(reader, configuration);
        if (!await csv.ReadAsync() || !csv.ReadHeader())
        {
            return new TabularData([], []);
        }

        var headers = (csv.HeaderRecord ?? []).Select(h => h.Trim()).ToArray();
        var rows = new List<TabularRow>();
        while (await csv.ReadAsync())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < headers.Length; i++)
            {
                if (headers[i].Length > 0)
                {
                    values[headers[i]] = (csv.GetField(i) ?? string.Empty).Trim();
                }
            }

            if (values.Values.All(v => v.Length == 0))
            {
                continue;
            }

            if (rows.Count >= maxRows)
            {
                throw new InvalidDataException($"The file has more than {maxRows} data rows.");
            }

            rows.Add(new TabularRow(csv.Parser.Row, values));
        }

        return new TabularData(headers, rows);
    }

    private static TabularData ReadXlsx(Stream content, int maxRows)
    {
        using var workbook = new XLWorkbook(content);
        var sheet = workbook.Worksheets.First();
        var used = sheet.RangeUsed();
        if (used is null)
        {
            return new TabularData([], []);
        }

        var lastColumn = used.LastColumn().ColumnNumber();
        var headerRow = used.FirstRow().RowNumber();
        var headers = Enumerable.Range(1, lastColumn).Select(c => sheet.Cell(headerRow, c).GetFormattedString().Trim()).ToArray();
        var rows = new List<TabularRow>();
        for (var r = headerRow + 1; r <= used.LastRow().RowNumber(); r++)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var c = 0; c < headers.Length; c++)
            {
                if (headers[c].Length > 0)
                {
                    values[headers[c]] = sheet.Cell(r, c + 1).GetFormattedString().Trim();
                }
            }

            if (values.Values.All(v => v.Length == 0))
            {
                continue;
            }

            if (rows.Count >= maxRows)
            {
                throw new InvalidDataException($"The file has more than {maxRows} data rows.");
            }

            rows.Add(new TabularRow(r, values));
        }

        return new TabularData(headers, rows);
    }
}
