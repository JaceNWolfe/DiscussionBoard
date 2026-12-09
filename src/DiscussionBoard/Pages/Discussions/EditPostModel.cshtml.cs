using DiscussionBoard.Authorization;
using DiscussionBoard.Models;
using DiscussionBoard.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DiscussionBoard.Pages.Discussions;

[Authorize]
public class EditPostModel : PageModel
{
    private readonly PostService _postService;
    private readonly IApplicationAuthorizationService _authorizationService;
    private readonly ILogger<EditPostModel> _logger;

    public EditPostModel(
        PostService postService,
        IApplicationAuthorizationService authorizationService,
        ILogger<EditPostModel> logger)
    {
        _postService = postService;
        _authorizationService = authorizationService;
        _logger = logger;
    }

    [BindProperty]
    public DiscussionEditViewModel Input { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(int threadId, int postId)
    {
        var post = await _postService.GetAsync(postId);

        if (post == null || post.DiscussionThreadId != threadId)
            return NotFound();

        if (!await _authorizationService.CanEditAsync(User, post))
        {
            _logger.LogWarning(
                "Post edit denied for post {PostId} in thread {ThreadId}",
                post.Id,
                post.DiscussionThreadId);

            return Forbid();
        }

        Input = new DiscussionEditViewModel
        {
            Title = post.Title,
            Content = post.Content,
            IsRichText = post.IsRichText
        };

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int threadId, int postId)
    {
        var post = await _postService.GetAsync(postId);

        if (post == null || post.DiscussionThreadId != threadId)
            return NotFound();

        if (!await _authorizationService.CanEditAsync(User, post))
        {
            _logger.LogWarning(
                "Post edit denied for post {PostId} in thread {ThreadId}",
                post.Id,
                post.DiscussionThreadId);

            return Forbid();
        }

        if (!ModelState.IsValid)
            return Page();

        post.Title = Input.Title;
        post.Content = Input.Content;
        post.IsRichText = Input.IsRichText;

        try
        {
            await _postService.UpdateAsync(post);

            return RedirectToPage(
                "/Discussions/Details",
                new { threadId = threadId });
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
                "The post could not be updated. Please try again.");

            return Page();
        }
    }
}
