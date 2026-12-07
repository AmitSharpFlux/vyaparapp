namespace Vyapar.Application.Spreadsheets;

public enum TabularFileFormat
{
    Csv,
    Xlsx,
}

/// <summary>Reads and writes simple header-plus-rows tables as CSV or Excel (.xlsx).</summary>
public interface ITabularFileService
{
    /// <summary>
    /// Reads the first sheet (or the CSV). Header names are trimmed; blank rows are skipped. Each row maps header to
    /// trimmed cell text. Stops with <see cref="InvalidDataException"/> past <paramref name="maxRows"/> data rows.
    /// </summary>
    Task<TabularData> ReadAsync(Stream content, TabularFileFormat format, int maxRows, CancellationToken cancellationToken);

    /// <summary>Writes a table. Values are always written as text, never as formulas.</summary>
    Task WriteAsync(Stream destination, TabularFileFormat format, string sheetName, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string?>> rows, CancellationToken cancellationToken);
}

public sealed record TabularData(IReadOnlyList<string> Headers, IReadOnlyList<TabularRow> Rows);

/// <summary>A data row with its 1-based row number in the source file (header is row 1).</summary>
public sealed record TabularRow(int RowNumber, IReadOnlyDictionary<string, string> Values)
{
    public string? Get(string column) => Values.TryGetValue(column, out var value) && value.Length > 0 ? value : null;
}
