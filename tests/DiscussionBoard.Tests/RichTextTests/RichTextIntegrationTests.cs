using System.Net;
using System.Text.RegularExpressions;
using DiscussionBoard.Data;
using DiscussionBoard.Models;
using DiscussionBoard.Tests.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DiscussionBoard.Tests.Authorization;

/// <summary>
/// Verifies rich-text storage, rendering and server-side security.
/// </summary>
public sealed class RichTextIntegrationTests
{
    private const string UserId = "rich-text-user";

    private const string MaliciousContent =
        "<p><strong>Safe formatting</strong></p>" +
        "<script>alert('XSS')</script>" +
        "<p onclick=\"alert(1)\">Safe paragraph</p>" +
        "<a href=\"javascript:alert(1)\">Unsafe link</a>";

    // Creates disposable test data.
    private static async Task<(int ForumId, int ThreadId, int PostId)>
        SeedAsync(AuthenticationWebTestFactory factory)
    {
        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        db.Users.Add(new ApplicationUser
        {
            Id = UserId,
            UserName = UserId,
            Email = "richtext@example.test"
        });

        var forum = new Forum
        {
            Name = "Rich Text Test Forum"
        };

        var thread = new DiscussionThread
        {
            Forum = forum,
            ApplicationUserId = UserId,
            Title = "Original Discussion",
            Content = "Original content"
        };

        var post = new Post
        {
            DiscussionThread = thread,
            ApplicationUserId = UserId,
            Title = "Original Post",
            Content = "Original post content"
        };

        db.Posts.Add(post);
        await db.SaveChangesAsync();

        return (forum.Id, thread.Id, post.Id);
    }

    // Retrieves a valid antiforgery token from the page.
    private static async Task<string> TokenAsync(
        HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var html = await response.Content.ReadAsStringAsync();

        var match = Regex.Match(html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
            RegexOptions.IgnoreCase);

        if (!match.Success)
        {
            match = Regex.Match(html,
                "value=\"([^\"]+)\"[^>]*name=\"__RequestVerificationToken\"",
                RegexOptions.IgnoreCase);
        }

        Assert.True(match.Success);

        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    // Submits rich-text content directly to the server.
    private static async Task<HttpResponseMessage> SubmitAsync(
        HttpClient client,
        string path,
        string token,
        string content)
    {
        return await client.PostAsync(path,
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["Input.Title"] = "Rich Text Test",
                    ["Input.Content"] = content,
                    ["Input.IsRichText"] = "true"
                }));
    }

    // Checks that safe formatting remains and unsafe HTML is removed.
    private static void AssertSanitized(string content)
    {
        Assert.Contains("<strong>Safe formatting</strong>", content);
        Assert.DoesNotContain("<script", content);
        Assert.DoesNotContain("onclick", content);
        Assert.DoesNotContain("javascript:", content);
    }

    /// <summary>
    /// Verifies that malicious discussion content is sanitized
    /// before storage and rendered safely.
    /// </summary>
    [Fact]
    public async Task CreateDiscussion_SanitizesStoredContent()
    {
        using var factory =
            new AuthenticationWebTestFactory(enableTestUser: true);

        await factory.InitializeDatabaseAsync();

        var data = await SeedAsync(factory);

        using var client = factory.AuthenticatedClient(UserId);

        var path = $"/Thread/Create/{data.ForumId}";
        var token = await TokenAsync(client, path);

        using var response = await SubmitAsync(
            client, path, token, MaliciousContent);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        var saved = await db.DiscussionThreads
            .AsNoTracking()
            .SingleAsync(x =>
                x.ForumId == data.ForumId &&
                x.Title == "Rich Text Test");

        Assert.True(saved.IsRichText);
        AssertSanitized(saved.Content);

        var html = await client.GetStringAsync(
            $"/Discussion/{saved.Id}");

        Assert.Contains("<strong>Safe formatting</strong>", html);
        Assert.DoesNotContain("<script>alert('XSS')</script>", html);
        Assert.DoesNotContain("onclick=\"alert(1)\"", html);
        Assert.DoesNotContain("javascript:alert(1)", html);
    }

    /// <summary>
    /// Verifies that malicious replies are sanitized before storage.
    /// </summary>
    [Fact]
    public async Task CreateReply_SanitizesStoredContent()
    {
        using var factory =
            new AuthenticationWebTestFactory(enableTestUser: true);

        await factory.InitializeDatabaseAsync();

        var data = await SeedAsync(factory);

        using var client = factory.AuthenticatedClient(UserId);

        var path = $"/Discussion/{data.ThreadId}";
        var token = await TokenAsync(client, path);

        using var response = await SubmitAsync(
            client, path + "?handler=Reply",
            token, MaliciousContent);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        var saved = await db.Posts
            .AsNoTracking()
            .SingleAsync(x =>
                x.DiscussionThreadId == data.ThreadId &&
                x.Id != data.PostId);

        Assert.True(saved.IsRichText);
        AssertSanitized(saved.Content);

        var html = await client.GetStringAsync(path);

        Assert.Contains("<strong>Safe formatting</strong>", html);
        Assert.DoesNotContain("<script>alert('XSS')</script>", html);
        Assert.DoesNotContain("onclick=\"alert(1)\"", html);
        Assert.DoesNotContain("javascript:alert(1)", html);
    }

    /// <summary>
    /// Verifies that edited discussions and posts are sanitized.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EditContent_SanitizesStoredContent(bool editPost)
    {
        using var factory =
            new AuthenticationWebTestFactory(enableTestUser: true);

        await factory.InitializeDatabaseAsync();

        var data = await SeedAsync(factory);

        using var client = factory.AuthenticatedClient(UserId);

        var path = editPost
            ? $"/Discussion/{data.ThreadId}/Post/Edit/{data.PostId}"
            : $"/Thread/Edit/{data.ThreadId}";

        var token = await TokenAsync(client, path);

        using var response = await SubmitAsync(
            client, path, token, MaliciousContent);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        if (editPost)
        {
            var saved = await db.Posts
                .AsNoTracking()
                .SingleAsync(x => x.Id == data.PostId);

            Assert.True(saved.IsRichText);
            AssertSanitized(saved.Content);
        }
        else
        {
            var saved = await db.DiscussionThreads
                .AsNoTracking()
                .SingleAsync(x => x.Id == data.ThreadId);

            Assert.True(saved.IsRichText);
            AssertSanitized(saved.Content);
        }
    }

    /// <summary>
    /// Verifies that visually empty rich-text submissions
    /// are rejected without creating database records.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateContent_RejectsVisuallyEmptyContent(
        bool reply)
    {
        using var factory =
            new AuthenticationWebTestFactory(enableTestUser: true);

        await factory.InitializeDatabaseAsync();

        var data = await SeedAsync(factory);

        using var client = factory.AuthenticatedClient(UserId);

        var path = reply
            ? $"/Discussion/{data.ThreadId}"
            : $"/Thread/Create/{data.ForumId}";

        var token = await TokenAsync(client, path);

        using var response = await SubmitAsync(
            client,
            reply ? path + "?handler=Reply" : path,
            token,
            "<p><br></p>");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var html = await response.Content.ReadAsStringAsync();

        Assert.Contains("Content cannot be empty", html);

        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        Assert.Equal(1, await db.DiscussionThreads.CountAsync(
            x => x.ForumId == data.ForumId));

        Assert.Equal(1, await db.Posts.CountAsync(
            x => x.DiscussionThreadId == data.ThreadId));
    }

    /// <summary>
    /// Verifies that legacy plain-text content remains HTML encoded.
    /// </summary>
    [Fact]
    public async Task LegacyContent_RemainsEncoded()
    {
        using var factory =
            new AuthenticationWebTestFactory(enableTestUser: true);

        await factory.InitializeDatabaseAsync();

        var data = await SeedAsync(factory);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

            var thread = await db.DiscussionThreads
                .SingleAsync(x => x.Id == data.ThreadId);

            var post = await db.Posts
                .SingleAsync(x => x.Id == data.PostId);

            thread.Content = "<strong>Legacy discussion</strong>";
            thread.IsRichText = false;

            post.Content = "<strong>Legacy post</strong>";
            post.IsRichText = false;

            await db.SaveChangesAsync();
        }

        using var client = factory.AuthenticatedClient(UserId);

        var html = await client.GetStringAsync(
            $"/Discussion/{data.ThreadId}");

        Assert.Contains(
            "&lt;strong&gt;Legacy discussion&lt;/strong&gt;", html);

        Assert.Contains(
            "&lt;strong&gt;Legacy post&lt;/strong&gt;", html);

        Assert.DoesNotContain(
            "<strong>Legacy discussion</strong>", html);

        Assert.DoesNotContain(
            "<strong>Legacy post</strong>", html);
    }
}
