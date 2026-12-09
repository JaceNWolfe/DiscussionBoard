
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using DiscussionBoard.Authorization;
using DiscussionBoard.Data;
using DiscussionBoard.Models;
using DiscussionBoard.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DiscussionBoard.Pages.Discussions;

/// <summary>
/// Handles displaying a discussion and its posts.
/// Also allows signed-in users to reply to discussions
/// and checks whether the current user can edit the thread.
/// </summary>
public class Details : PageModel
{
    private readonly ApplicationDbContext _context;
    private readonly DiscussionThreadService _threadService;
    private readonly PostService _postService;
    private readonly IApplicationAuthorizationService _authorizationService;
    private readonly IRecycleBinService _recycleBinService;

    /// <summary>
    /// Creates the discussion page model with its required services.
    /// </summary>
    public Details(
        ApplicationDbContext context,
        DiscussionThreadService threadService,
        PostService postService,
        IApplicationAuthorizationService authorizationService,
        IRecycleBinService recycleBinService)
    {
        _context = context;
        _threadService = threadService;
        _postService = postService;
        _authorizationService = authorizationService;
        _recycleBinService = recycleBinService;
    }

    // Controls whether the Edit Discussion button is displayed.
    public bool CanEditThread { get; private set; }

    // Stores the discussion currently being displayed.
    public DiscussionThread? Thread { get; private set; }

    // Holds the posts arranged into their reply hierarchy.
    public List<PostTreeBuilder.Node> RootPosts { get; private set; } = new();

    // Holds the information submitted when a user replies.
    [BindProperty]
    public ReplyInput Input { get; set; } = new();

    /// <summary>
    /// Holds and validates the content of a reply.
    /// Also tracks the post being replied to, if applicable.
    /// </summary>
    public class ReplyInput
    {
        [Required]
        [StringLength(10000)]
        public string Content { get; set; } = string.Empty;

        /// <summary>
        /// Indicates whether the reply uses rich-text formatting.
        /// </summary>
        public bool IsRichText { get; set; }

        public int? ParentPostId { get; set; }
    }

    // Loads the discussion before displaying the page.
    public async Task<IActionResult> OnGetAsync(int threadId)
    {
        if (!await LoadDiscussionAsync(threadId))
            return NotFound();

        return Page();
    }

    // Validates and saves a reply to the discussion.
    public async Task<IActionResult> OnPostReplyAsync(int threadId)
    {
        if (User.Identity?.IsAuthenticated != true)
            return Challenge();

        if (!await LoadDiscussionAsync(threadId))
            return NotFound();

        if (!ModelState.IsValid)
            return Page();

        if (Input.ParentPostId.HasValue)
        {
            var parent = await _postService.GetAsync(
                Input.ParentPostId.Value);

            if (parent == null ||
                parent.DiscussionThreadId != threadId)
            {
                ModelState.AddModelError(
                    nameof(Input.ParentPostId),
                    "The selected post is unavailable or does not belong to this discussion.");

                return Page();
            }
        }

        // Gets the ID of the signed-in user writing the reply.
        string? userId =
            User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(userId))
            return Challenge();

        var post = new Post
        {
            Title = "Reply",
            Content = Input.Content,
            IsRichText = Input.IsRichText,
            DiscussionThreadId = threadId,
            ParentPostId = Input.ParentPostId,
            ApplicationUserId = userId,
            CreatedAt = DateTimeOffset.UtcNow
        };

        try
        {
            await _postService.AddAsync(post);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (RichTextValidationException ex)
        {
            ModelState.AddModelError("Input.Content", ex.Message);
            return Page();
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(
                string.Empty,
                "The reply could not be saved. Please try again.");

            return Page();
        }

        return RedirectToPage(
            "/Discussions/Details",
            new { threadId });
    }

    /// <summary>
    /// Soft-deletes a discussion when the current user is authorized.
    /// </summary>
    public async Task<IActionResult> OnPostDeleteThreadAsync(int threadId)
    {
        if (User.Identity?.IsAuthenticated != true)
            return Challenge();

        var thread = await _threadService.GetAsync(threadId);

        if (thread == null)
            return NotFound();

        if (!await _authorizationService.CanEditAsync(User, thread))
            return Forbid();

        if (!await _recycleBinService.DeleteThreadAsync(threadId, User))
            return NotFound();

        return RedirectToPage(
            "/Forums/Details",
            new { id = thread.ForumId });
    }

    /// <summary>
    /// Soft-deletes a visible post when the current user is authorized.
    /// </summary>
    public async Task<IActionResult> OnPostDeletePostAsync(
        int threadId, int postId)
    {
        if (User.Identity?.IsAuthenticated != true)
            return Challenge();

        var post = await _postService.GetAsync(postId);

        if (post == null || post.DiscussionThreadId != threadId)
            return NotFound();

        if (!await _authorizationService.CanEditAsync(User, post))
            return Forbid();

        if (!await _recycleBinService.DeletePostAsync(postId, User))
            return NotFound();

        return RedirectToPage(
            "/Discussions/Details",
            new { threadId });
    }

    // Loads the discussion, checks edit permissions, and builds the post hierarchy.
    private async Task<bool> LoadDiscussionAsync(int threadId)
    {
        Thread = await _threadService.GetAsync(threadId);

        if (Thread == null)
            return false;

        CanEditThread = await _authorizationService.CanEditAsync(User, Thread);

        var posts = await _postService.GetForThreadAsync(threadId);

        // Uses the provided builder to organize posts and their replies.
        RootPosts = PostTreeBuilder.Build(posts);

        return true;
    }
}
