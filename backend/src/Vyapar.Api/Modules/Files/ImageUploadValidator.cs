using Vyapar.Application.Common.Exceptions;

namespace Vyapar.Api.Modules.Files;

/// <summary>
/// Validates image uploads (shop logos, product and category images) by inspecting file content (magic bytes),
/// not the client-supplied content type. Only PNG, JPEG and WebP raster images are accepted; SVG is rejected
/// because it can carry script.
/// </summary>
public static class ImageUploadValidator
{
    public static readonly IReadOnlyList<string> AllowedContentTypes = ["image/png", "image/jpeg", "image/webp"];

    private static readonly Dictionary<string, string[]> AllowedExtensions = new(StringComparer.Ordinal)
    {
        ["image/png"] = [".png"],
        ["image/jpeg"] = [".jpg", ".jpeg"],
        ["image/webp"] = [".webp"],
    };

    public sealed record ValidatedImage(string ContentType, string Extension);

    /// <param name="label">How the file is described in messages, e.g. "logo" or "image".</param>
    public static async Task<ValidatedImage> ValidateAsync(string fileName, long length, Stream content, long maxBytes, string label, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        const string field = "file";
        if (length <= 0)
        {
            throw new RequestValidationException(field, $"The {label} file is empty.");
        }

        if (length > maxBytes)
        {
            throw new RequestValidationException(field, $"The {label} must be {maxBytes / 1024 / 1024} MB or smaller.");
        }

        var header = new byte[12];
        var read = await content.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
        var contentType = Detect(header.AsSpan(0, read))
            ?? throw new RequestValidationException(field, "Only PNG, JPEG or WebP images are allowed.");

        var extension = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        if (!AllowedExtensions[contentType].Contains(extension))
        {
            throw new RequestValidationException(field, "The file extension does not match the image content.");
        }

        if (!content.CanSeek)
        {
            throw new InvalidOperationException("Image stream must be seekable.");
        }

        content.Position = 0;
        return new ValidatedImage(contentType, AllowedExtensions[contentType][0]);
    }

    private static string? Detect(ReadOnlySpan<byte> header)
    {
        if (header.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return "image/png";
        }

        if (header.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return "image/jpeg";
        }

        if (header.Length >= 12 && header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8))
        {
            return "image/webp";
        }

        return null;
    }
}
