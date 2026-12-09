using System.Net;
using System.Text.RegularExpressions;
using DiscussionBoard.Data;
using DiscussionBoard.Models;
using DiscussionBoard.Tests.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DiscussionBoard.Tests.Authorization;

/// <summary>
/// Verifies soft deletion, restoration, visibility and authorization.
/// </summary>
public sealed class SoftDeleteIntegrationTests
{
    private const string OwnerId = "delete-owner";
    private const string OtherId = "delete-other";

    // Creates disposable discussions and nested posts.
    private static async Task<(
        int ForumId,
        int ThreadId,
        int PostId,
        int ReplyId,
        int NestedId,
        int SiblingId)> SeedAsync(
        AuthenticationWebTestFactory factory)
    {
        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        db.Users.AddRange(
            new ApplicationUser
            {
                Id = OwnerId,
                UserName = OwnerId,
                Email = "owner@example.test"
            },
            new ApplicationUser
            {
                Id = OtherId,
                UserName = OtherId,
                Email = "other@example.test"
            });

        var forum = new Forum
        {
            Name = "Soft Delete Test Forum"
        };

        var thread = new DiscussionThread
        {
            Forum = forum,
            ApplicationUserId = OwnerId,
            Title = "Soft Delete Test Discussion",
            Content = "Discussion test content"
        };

        var post = new Post
        {
            DiscussionThread = thread,
            ApplicationUserId = OwnerId,
            Title = "Parent Post",
            Content = "Unique parent content"
        };

        var reply = new Post
        {
            DiscussionThread = thread,
            ParentPost = post,
            ApplicationUserId = OwnerId,
            Title = "Child Reply",
            Content = "Unique child content"
        };

        var nested = new Post
        {
            DiscussionThread = thread,
            ParentPost = reply,
            ApplicationUserId = OwnerId,
            Title = "Nested Reply",
            Content = "Unique nested content"
        };

        var sibling = new Post
        {
            DiscussionThread = thread,
            ApplicationUserId = OwnerId,
            Title = "Sibling Post",
            Content = "Unique sibling content"
        };

        db.Posts.AddRange(post, reply, nested, sibling);

        await db.SaveChangesAsync();

        return (
            forum.Id,
            thread.Id,
            post.Id,
            reply.Id,
            nested.Id,
            sibling.Id);
    }

    // Retrieves a valid antiforgery token.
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

    // Submits a deletion or restoration request.
    private static async Task<HttpResponseMessage> SubmitAsync(
        HttpClient client,
        string path,
        string token)
    {
        return await client.PostAsync(
            path,
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token
                }));
    }

    /// <summary>
    /// Verifies discussion deletion, metadata and direct URL protection.
    /// </summary>
    [Fact]
    public async Task OwnerDeletesDiscussion_RecordsMetadata()
    {
        using var factory =
            new AuthenticationWebTestFactory(enableTestUser: true);

        await factory.InitializeDatabaseAsync();

        var data = await SeedAsync(factory);

        using var client = factory.AuthenticatedClient(OwnerId);

        var path = $"/Discussion/{data.ThreadId}";
        var token = await TokenAsync(client, path);

        using var response = await SubmitAsync(
            client, path + "?handler=DeleteThread", token);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        var thread = await db.DiscussionThreads
            .AsNoTracking()
            .SingleAsync(t => t.Id == data.ThreadId);

        Assert.True(thread.IsDeleted);
        Assert.NotNull(thread.DeletedAt);
        Assert.Equal(OwnerId, thread.DeletedByUserId);
        Assert.Equal("Discussion test content", thread.Content);

        using var hidden = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
    }

    /// <summary>
    /// Verifies that deleting a parent hides all its descendants.
    /// </summary>
    [Fact]
    public async Task DeleteParentPost_HidesDescendants()
    {
        using var factory =
            new AuthenticationWebTestFactory(enableTestUser: true);

        await factory.InitializeDatabaseAsync();

        var data = await SeedAsync(factory);

        using var client = factory.AuthenticatedClient(OwnerId);

        var path = $"/Discussion/{data.ThreadId}";
        var token = await TokenAsync(client, path);

        using var response = await SubmitAsync(
            client,
            path + $"?handler=DeletePost&postId={data.PostId}",
            token);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var html = await client.GetStringAsync(path);

        Assert.DoesNotContain("Unique parent content", html);
        Assert.DoesNotContain("Unique child content", html);
        Assert.DoesNotContain("Unique nested content", html);
        Assert.Contains("Unique sibling content", html);

        using var edit = await client.GetAsync(
            $"{path}/Post/Edit/{data.ReplyId}");

        Assert.Equal(HttpStatusCode.NotFound, edit.StatusCode);

        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        var parent = await db.Posts
            .SingleAsync(p => p.Id == data.PostId);

        var child = await db.Posts
            .SingleAsync(p => p.Id == data.ReplyId);

        Assert.True(parent.IsDeleted);
        Assert.NotNull(parent.DeletedAt);
        Assert.Equal(OwnerId, parent.DeletedByUserId);

        Assert.False(child.IsDeleted);
    }

    /// <summary>
    /// Verifies that restoring a discussion clears deletion metadata.
    /// </summary>
    [Fact]
    public async Task RestoreDiscussion_ClearsMetadata()
    {
        using var factory =
            new AuthenticationWebTestFactory(enableTestUser: true);

        await factory.InitializeDatabaseAsync();

        var data = await SeedAsync(factory);

        using var client = factory.AuthenticatedClient(OwnerId);

        var path = $"/Discussion/{data.ThreadId}";
        var token = await TokenAsync(client, path);

        using var deleted = await SubmitAsync(
            client, path + "?handler=DeleteThread", token);

        Assert.Equal(HttpStatusCode.Redirect, deleted.StatusCode);

        token = await TokenAsync(client, "/RecycleBin");

        using var restored = await SubmitAsync(
            client,
            $"/RecycleBin?handler=RestoreThread&id={data.ThreadId}",
            token);

        Assert.Equal(HttpStatusCode.Redirect, restored.StatusCode);

        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        var thread = await db.DiscussionThreads
            .AsNoTracking()
            .SingleAsync(t => t.Id == data.ThreadId);

        Assert.False(thread.IsDeleted);
        Assert.Null(thread.DeletedAt);
        Assert.Null(thread.DeletedByUserId);

        using var visible = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, visible.StatusCode);
    }

    /// <summary>
    /// Verifies that restoring a discussion preserves independently
    /// deleted posts until they are restored separately.
    /// </summary>
    [Fact]
    public async Task RestoreDiscussion_PreservesDeletedPosts()
    {
        using var factory =
            new AuthenticationWebTestFactory(enableTestUser: true);

        await factory.InitializeDatabaseAsync();

        var data = await SeedAsync(factory);

        using var client = factory.AuthenticatedClient(OwnerId);

        var path = $"/Discussion/{data.ThreadId}";
        var token = await TokenAsync(client, path);

        using var deletedPost = await SubmitAsync(
            client,
            path + $"?handler=DeletePost&postId={data.PostId}",
            token);

        Assert.Equal(HttpStatusCode.Redirect, deletedPost.StatusCode);

        using var deletedThread = await SubmitAsync(
            client, path + "?handler=DeleteThread", token);

        Assert.Equal(HttpStatusCode.Redirect, deletedThread.StatusCode);

        token = await TokenAsync(client, "/RecycleBin");

        using var restoredThread = await SubmitAsync(
            client,
            $"/RecycleBin?handler=RestoreThread&id={data.ThreadId}",
            token);

        Assert.Equal(HttpStatusCode.Redirect, restoredThread.StatusCode);

        var html = await client.GetStringAsync(path);

        Assert.DoesNotContain("Unique parent content", html);
        Assert.DoesNotContain("Unique child content", html);
        Assert.DoesNotContain("Unique nested content", html);
        Assert.Contains("Unique sibling content", html);

        using var restoredPost = await SubmitAsync(
            client,
            $"/RecycleBin?handler=RestorePost&id={data.PostId}",
            token);

        Assert.Equal(HttpStatusCode.Redirect, restoredPost.StatusCode);

        html = await client.GetStringAsync(path);

        Assert.Contains("Unique parent content", html);
        Assert.Contains("Unique child content", html);
        Assert.Contains("Unique nested content", html);

        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        var post = await db.Posts
            .AsNoTracking()
            .SingleAsync(p => p.Id == data.PostId);

        Assert.False(post.IsDeleted);
        Assert.Null(post.DeletedAt);
        Assert.Null(post.DeletedByUserId);
    }

    /// <summary>
    /// Verifies that non-owners cannot delete another user's content.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NonOwner_CannotDeleteContent(bool deletePost)
    {
        using var factory =
            new AuthenticationWebTestFactory(enableTestUser: true);

        await factory.InitializeDatabaseAsync();

        var data = await SeedAsync(factory);

        using var client = factory.AuthenticatedClient(OtherId);

        var path = $"/Discussion/{data.ThreadId}";
        var token = await TokenAsync(client, path);

        var target = deletePost
            ? path + $"?handler=DeletePost&postId={data.PostId}"
            : path + "?handler=DeleteThread";

        using var response = await SubmitAsync(
            client, target, token);

        Assert.True(
            response.StatusCode == HttpStatusCode.Forbidden ||
            response.StatusCode == HttpStatusCode.Redirect);

        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        Assert.False(await db.DiscussionThreads
            .Where(t => t.Id == data.ThreadId)
            .Select(t => t.IsDeleted)
            .SingleAsync());

        Assert.False(await db.Posts
            .Where(p => p.Id == data.PostId)
            .Select(p => p.IsDeleted)
            .SingleAsync());
    }

    /// <summary>
    /// Verifies that another user's deleted content is hidden
    /// and cannot be restored through a forged request.
    /// </summary>
    [Fact]
    public async Task NonOwner_CannotRestoreDiscussion()
    {
        using var factory =
            new AuthenticationWebTestFactory(enableTestUser: true);

        await factory.InitializeDatabaseAsync();

        var data = await SeedAsync(factory);

        using var owner = factory.AuthenticatedClient(OwnerId);
        using var other = factory.AuthenticatedClient(OtherId);

        var path = $"/Discussion/{data.ThreadId}";
        var token = await TokenAsync(owner, path);

        using var deleted = await SubmitAsync(
            owner, path + "?handler=DeleteThread", token);

        Assert.Equal(HttpStatusCode.Redirect, deleted.StatusCode);

        var html = await other.GetStringAsync("/RecycleBin");

        Assert.DoesNotContain("Soft Delete Test Discussion", html);

        token = await TokenAsync(
            other, $"/Thread/Create/{data.ForumId}");

        using var restored = await SubmitAsync(
            other,
            $"/RecycleBin?handler=RestoreThread&id={data.ThreadId}",
            token);

        Assert.Equal(HttpStatusCode.NotFound, restored.StatusCode);

        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        Assert.True(await db.DiscussionThreads
            .Where(t => t.Id == data.ThreadId)
            .Select(t => t.IsDeleted)
            .SingleAsync());
    }

    /// <summary>
    /// Verifies that anonymous users cannot access the Recycle Bin.
    /// </summary>
    [Fact]
    public async Task AnonymousUser_CannotAccessRecycleBin()
    {
        using var factory =
            new AuthenticationWebTestFactory(enableTestUser: true);

        await factory.InitializeDatabaseAsync();

        using var client = factory.Client();

        using var response = await client.GetAsync("/RecycleBin");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        Assert.Contains(
            "/Identity/Account/Login",
            response.Headers.Location?.ToString() ?? "");
    }

    /// <summary>
    /// Verifies that deletion requires a valid antiforgery token.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteWithoutAntiforgeryToken_IsRejected(
        bool deletePost)
    {
        using var factory =
            new AuthenticationWebTestFactory(enableTestUser: true);

        await factory.InitializeDatabaseAsync();

        var data = await SeedAsync(factory);

        using var client = factory.AuthenticatedClient(OwnerId);

        var path = $"/Discussion/{data.ThreadId}";

        var target = deletePost
            ? path + $"?handler=DeletePost&postId={data.PostId}"
            : path + "?handler=DeleteThread";

        using var response = await client.PostAsync(
            target,
            new FormUrlEncodedContent(
                new Dictionary<string, string>()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        Assert.False(await db.DiscussionThreads
            .Where(t => t.Id == data.ThreadId)
            .Select(t => t.IsDeleted)
            .SingleAsync());

        Assert.False(await db.Posts
            .Where(p => p.Id == data.PostId)
            .Select(p => p.IsDeleted)
            .SingleAsync());
    }

    /// <summary>
    /// Verifies that administrators can delete and restore
    /// another user's content.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Administrator_CanDeleteAndRestoreContent(
        bool isPost)
    {
        using var factory =
            new AuthenticationWebTestFactory(enableTestUser: true);

        await factory.InitializeDatabaseAsync();

        var data = await SeedAsync(factory);

        using var client = factory.AuthenticatedClient(OtherId);

        client.DefaultRequestHeaders.Add(
            "X-Integration-Test-Role", "Admin");

        var path = $"/Discussion/{data.ThreadId}";
        var token = await TokenAsync(client, path);

        var target = isPost
            ? path + $"?handler=DeletePost&postId={data.PostId}"
            : path + "?handler=DeleteThread";

        using var deleted = await SubmitAsync(
            client, target, token);

        Assert.Equal(HttpStatusCode.Redirect, deleted.StatusCode);

        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        DiscussionBase entity;

        if (isPost)
        {
            entity = await db.Posts.SingleAsync(
                p => p.Id == data.PostId);
        }
        else
        {
            entity = await db.DiscussionThreads.SingleAsync(
                t => t.Id == data.ThreadId);
        }

        Assert.True(entity.IsDeleted);
        Assert.Equal(OtherId, entity.DeletedByUserId);
        Assert.Equal(OwnerId, entity.ApplicationUserId);

        token = await TokenAsync(client, "/RecycleBin");

        var restorePath = isPost
            ? $"/RecycleBin?handler=RestorePost&id={data.PostId}"
            : $"/RecycleBin?handler=RestoreThread&id={data.ThreadId}";

        using var restored = await SubmitAsync(
            client, restorePath, token);

        Assert.Equal(HttpStatusCode.Redirect, restored.StatusCode);

        await db.Entry(entity).ReloadAsync();

        Assert.False(entity.IsDeleted);
        Assert.Null(entity.DeletedAt);
        Assert.Null(entity.DeletedByUserId);
    }

    /// <summary>
    /// Verifies that users cannot restore another user's deleted post.
    /// </summary>
    [Fact]
    public async Task NonOwner_CannotRestorePost()
    {
        using var factory =
            new AuthenticationWebTestFactory(enableTestUser: true);

        await factory.InitializeDatabaseAsync();

        var data = await SeedAsync(factory);

        using var owner = factory.AuthenticatedClient(OwnerId);
        using var other = factory.AuthenticatedClient(OtherId);

        var path = $"/Discussion/{data.ThreadId}";
        var token = await TokenAsync(owner, path);

        using var deleted = await SubmitAsync(
            owner,
            path + $"?handler=DeletePost&postId={data.PostId}",
            token);

        Assert.Equal(HttpStatusCode.Redirect, deleted.StatusCode);

        var html = await other.GetStringAsync("/RecycleBin");

        Assert.DoesNotContain("Parent Post", html);

        token = await TokenAsync(other, path);

        using var restored = await SubmitAsync(
            other,
            $"/RecycleBin?handler=RestorePost&id={data.PostId}",
            token);

        Assert.Equal(HttpStatusCode.NotFound, restored.StatusCode);

        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        Assert.True(await db.Posts
            .Where(p => p.Id == data.PostId)
            .Select(p => p.IsDeleted)
            .SingleAsync());
    }

    /// <summary>
    /// Verifies that restoration requires a valid antiforgery token.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RestoreWithoutAntiforgeryToken_IsRejected(
        bool isPost)
    {
        using var factory =
            new AuthenticationWebTestFactory(enableTestUser: true);

        await factory.InitializeDatabaseAsync();

        var data = await SeedAsync(factory);

        using var client = factory.AuthenticatedClient(OwnerId);

        var path = $"/Discussion/{data.ThreadId}";
        var token = await TokenAsync(client, path);

        var deletePath = isPost
            ? path + $"?handler=DeletePost&postId={data.PostId}"
            : path + "?handler=DeleteThread";

        using var deleted = await SubmitAsync(
            client, deletePath, token);

        Assert.Equal(HttpStatusCode.Redirect, deleted.StatusCode);

        var restorePath = isPost
            ? $"/RecycleBin?handler=RestorePost&id={data.PostId}"
            : $"/RecycleBin?handler=RestoreThread&id={data.ThreadId}";

        using var restored = await client.PostAsync(
            restorePath,
            new FormUrlEncodedContent(
                new Dictionary<string, string>()));

        Assert.Equal(HttpStatusCode.BadRequest, restored.StatusCode);

        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        if (isPost)
        {
            Assert.True(await db.Posts
                .Where(p => p.Id == data.PostId)
                .Select(p => p.IsDeleted)
                .SingleAsync());
        }
        else
        {
            Assert.True(await db.DiscussionThreads
                .Where(t => t.Id == data.ThreadId)
                .Select(t => t.IsDeleted)
                .SingleAsync());
        }
    }

    /// <summary>
    /// Verifies that forged replies cannot target deleted posts
    /// or descendants of deleted posts.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReplyToHiddenPost_IsRejected(
        bool targetDescendant)
    {
        using var factory =
            new AuthenticationWebTestFactory(enableTestUser: true);

        await factory.InitializeDatabaseAsync();

        var data = await SeedAsync(factory);

        using var client = factory.AuthenticatedClient(OwnerId);

        var path = $"/Discussion/{data.ThreadId}";
        var token = await TokenAsync(client, path);

        using var deleted = await SubmitAsync(
            client,
            path + $"?handler=DeletePost&postId={data.PostId}",
            token);

        Assert.Equal(HttpStatusCode.Redirect, deleted.StatusCode);

        token = await TokenAsync(client, path);

        var parentId = targetDescendant
            ? data.ReplyId
            : data.PostId;

        using var response = await client.PostAsync(
            path + "?handler=Reply",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["Input.Content"] = "Forbidden reply",
                    ["Input.ParentPostId"] = parentId.ToString(),
                    ["Input.IsRichText"] = "false"
                }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        Assert.Equal(4, await db.Posts.CountAsync(
            p => p.DiscussionThreadId == data.ThreadId));

        Assert.False(await db.Posts.AnyAsync(
            p => p.Content == "Forbidden reply"));
    }

}
