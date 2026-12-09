namespace DiscussionBoard.Services;

/// <summary>
/// Represents invalid rich-text content submitted by a user.
/// </summary>
public class RichTextValidationException : Exception
{
    /// <summary>
    /// Creates a rich-text validation exception.
    /// </summary>
    /// <param name="message">The validation error message.</param>
    public RichTextValidationException(string message)
        : base(message)
    {
    }
}
