using Vyapar.Api.Modules.Files;

namespace Vyapar.Api.Modules.Shops;

/// <summary>Shop logo rules: the shared image rules (PNG, JPEG or WebP, checked by content).</summary>
public static class ShopLogoValidator
{
    public static IReadOnlyList<string> AllowedContentTypes => ImageUploadValidator.AllowedContentTypes;

    public static Task<ImageUploadValidator.ValidatedImage> ValidateAsync(string fileName, long length, Stream content, long maxBytes, CancellationToken cancellationToken) =>
        ImageUploadValidator.ValidateAsync(fileName, length, content, maxBytes, "logo", cancellationToken);
}
