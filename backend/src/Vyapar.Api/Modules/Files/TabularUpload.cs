using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Spreadsheets;

namespace Vyapar.Api.Modules.Files;

/// <summary>Reads an uploaded CSV/XLSX file after checking its size, extension and content (shared by imports).</summary>
public static class TabularUpload
{
    public static TabularFileFormat ParseFormat(string format) => format.ToUpperInvariant() switch
    {
        "CSV" => TabularFileFormat.Csv,
        "XLSX" => TabularFileFormat.Xlsx,
        _ => throw new RequestValidationException("format", "Use csv or xlsx."),
    };

    public static string ContentType(TabularFileFormat format) => format == TabularFileFormat.Csv
        ? "text/csv"
        : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static string Extension(TabularFileFormat format) => format == TabularFileFormat.Csv ? "csv" : "xlsx";

    public static async Task<TabularData> ReadAsync(ITabularFileService files, string fileName, long length, Stream content, long maxBytes, int maxRows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(content);
        const string field = "file";
        if (length <= 0)
        {
            throw new RequestValidationException(field, "The file is empty.");
        }

        if (length > maxBytes)
        {
            throw new RequestValidationException(field, $"The file must be {maxBytes / 1024 / 1024} MB or smaller.");
        }

        var format = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant() switch
        {
            ".csv" => TabularFileFormat.Csv,
            ".xlsx" => TabularFileFormat.Xlsx,
            _ => throw new RequestValidationException(field, "Upload a .csv or .xlsx file."),
        };

        // Content must match the extension: .xlsx is a ZIP package; CSV is text without NUL bytes.
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        var bytes = buffer.GetBuffer().AsSpan(0, (int)buffer.Length);
        var looksValid = format == TabularFileFormat.Xlsx
            ? bytes.StartsWith("PK\u0003\u0004"u8)
            : !bytes.Contains((byte)0);
        if (!looksValid)
        {
            throw new RequestValidationException(field, "The file content does not match its extension.");
        }

        buffer.Position = 0;
        try
        {
            return await files.ReadAsync(buffer, format, maxRows, cancellationToken);
        }
        catch (InvalidDataException ex)
        {
            throw new RequestValidationException(field, ex.Message);
        }
#pragma warning disable CA1031 // Any parser failure means the upload is not a readable spreadsheet.
        catch (Exception)
        {
            throw new RequestValidationException(field, "The file could not be read. Save it as CSV (UTF-8) or Excel .xlsx and try again.");
        }
#pragma warning restore CA1031
    }
}
