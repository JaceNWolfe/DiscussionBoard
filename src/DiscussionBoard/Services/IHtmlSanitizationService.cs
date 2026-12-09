namespace DiscussionBoard.Services;

/// <summary>
/// Provides HTML sanitization and rich-text content validation.
/// </summary>
public interface IHtmlSanitizationService
{
    /// <summary>
    /// Removes unsafe HTML while preserving permitted formatting.
    /// </summary>
    /// <param name="content">The submitted HTML content.</param>
    /// <returns>The sanitized HTML content.</returns>
    string Sanitize(string content);

    /// <summary>
    /// Determines whether HTML contains visible text.
    /// </summary>
    /// <param name="content">The HTML content to validate.</param>
    /// <returns>True if visible text is present.</returns>
    bool HasVisibleContent(string content);

    /// <summary>
    /// Sanitizes and validates rich-text content before storage.
    /// </summary>
    /// <param name="content">The submitted HTML content.</param>
    /// <returns>The validated and sanitized HTML.</returns>
    /// <exception cref="RichTextValidationException">
    /// Thrown when the content is empty or exceeds the permitted length.
    /// </exception>
    string SanitizeAndValidate(string content);
}
