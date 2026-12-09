using DiscussionBoard.Services;
using Xunit;

namespace DiscussionBoard.Tests.Starter;

/// <summary>
/// Tests rich-text sanitization and content validation.
/// </summary>
public sealed class HtmlSanitizationServiceTests
{
    private readonly HtmlSanitizationService _service = new();

    /// <summary>
    /// Verifies that supported formatting is preserved.
    /// </summary>
    [Theory]
    [InlineData("<p>Hello</p>")]
    [InlineData("<strong>Bold</strong>")]
    [InlineData("<em>Italic</em>")]
    [InlineData("<ul><li>Bullet</li></ul>")]
    [InlineData("<ol><li>Number</li></ol>")]
    [InlineData("<a href=\"https://example.com\">Link</a>")]
    public void Sanitize_PreservesAllowedFormatting(string html)
    {
        var result = _service.Sanitize(html);

        Assert.Equal(html, result);
    }

    /// <summary>
    /// Verifies that malicious script elements are removed.
    /// </summary>
    [Fact]
    public void Sanitize_RemovesScriptElements()
    {
        var html = "<p>Hello</p><script>alert('XSS')</script>";

        var result = _service.Sanitize(html);

        Assert.DoesNotContain("<script", result);
        Assert.Contains("<p>Hello</p>", result);
    }

    /// <summary>
    /// Verifies that unsafe event handlers are removed.
    /// </summary>
    [Fact]
    public void Sanitize_RemovesEventHandlers()
    {
        var html = "<p onclick=\"alert('XSS')\">Hello</p>";

        var result = _service.Sanitize(html);

        Assert.DoesNotContain("onclick", result);
        Assert.Contains("<p>Hello</p>", result);
    }

    /// <summary>
    /// Verifies that dangerous hyperlink protocols are removed.
    /// </summary>
    [Fact]
    public void Sanitize_RemovesUnsafeLinks()
    {
        var html = "<a href=\"javascript:alert(1)\">Link</a>";

        var result = _service.Sanitize(html);

        Assert.DoesNotContain("javascript:", result);
        Assert.Contains("Link", result);
    }

    /// <summary>
    /// Verifies that unsupported HTML elements are removed.
    /// </summary>
    [Fact]
    public void Sanitize_RemovesUnsupportedElements()
    {
        var html = "<p>Hello</p><iframe src=\"https://example.com\"></iframe>";

        var result = _service.Sanitize(html);

        Assert.DoesNotContain("<iframe", result);
        Assert.Contains("<p>Hello</p>", result);
    }

    /// <summary>
    /// Verifies that visually empty content is rejected.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<p><br></p>")]
    [InlineData("<p>&nbsp;</p>")]
    [InlineData("<strong></strong>")]
    [InlineData("<p>&#8203;</p>")]
    public void SanitizeAndValidate_RejectsEmptyContent(string html)
    {
        Assert.Throws<RichTextValidationException>(
            () => _service.SanitizeAndValidate(html));
    }

    /// <summary>
    /// Verifies that valid formatted content is accepted.
    /// </summary>
    [Fact]
    public void SanitizeAndValidate_AcceptsValidContent()
    {
        var html = "<p><strong>Hello</strong></p>";

        var result = _service.SanitizeAndValidate(html);

        Assert.Equal(html, result);
    }

    /// <summary>
    /// Verifies that oversized content is rejected.
    /// </summary>
    [Fact]
    public void SanitizeAndValidate_RejectsOversizedContent()
    {
        var html = new string('a', 10001);

        Assert.Throws<RichTextValidationException>(
            () => _service.SanitizeAndValidate(html));
    }
}
