using AngleSharp.Html.Parser;
using Ganss.Xss;

namespace DiscussionBoard.Services;

/// <summary>
/// Sanitizes rich-text content and prevents unsafe HTML.
/// </summary>
public class HtmlSanitizationService : IHtmlSanitizationService
{
    private readonly HtmlSanitizer _sanitizer;

    /// <summary>
    /// Configures the permitted HTML elements, attributes
    /// and URL schemes.
    /// </summary>
    public HtmlSanitizationService()
    {
        _sanitizer = new HtmlSanitizer();

        _sanitizer.AllowedTags.Clear();

        foreach (var tag in new[]
                 {
                     "p", "br", "strong", "b", "em", "i",
                     "ul", "ol", "li", "a"
                 })
        {
            _sanitizer.AllowedTags.Add(tag);
        }

        _sanitizer.AllowedAttributes.Clear();
        _sanitizer.AllowedAttributes.Add("href");

        _sanitizer.AllowedSchemes.Clear();
        _sanitizer.AllowedSchemes.Add("http");
        _sanitizer.AllowedSchemes.Add("https");

        _sanitizer.AllowedCssProperties.Clear();
    }

    /// <inheritdoc />
    public string Sanitize(string content)
    {
        return _sanitizer.Sanitize(content ?? string.Empty);
    }

    /// <inheritdoc />
    public bool HasVisibleContent(string content)
    {
        var parser = new HtmlParser();

        var document = parser.ParseDocument(
            Sanitize(content));

        var text = document.Body?.TextContent
                   ?? string.Empty;

        return text.Any(character =>
            !char.IsWhiteSpace(character) &&
            char.GetUnicodeCategory(character) !=
            System.Globalization.UnicodeCategory.Format);
    }

    /// <inheritdoc />
    public string SanitizeAndValidate(string content)
    {
        var sanitized = Sanitize(content);

        if (!HasVisibleContent(sanitized))
        {
            throw new RichTextValidationException(
                "Content cannot be empty.");
        }

        if (sanitized.Length > 10000)
        {
            throw new RichTextValidationException(
                "Content cannot exceed 10,000 characters.");
        }

        return sanitized;
    }

}
