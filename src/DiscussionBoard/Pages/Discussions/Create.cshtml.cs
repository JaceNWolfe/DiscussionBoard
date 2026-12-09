
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using DiscussionBoard.Data;
using DiscussionBoard.Models;
using DiscussionBoard.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DiscussionBoard.Pages.Discussions;

/// <summary>
/// Handles creating discussions within existing forums.
/// Checks that the forum exists, validates submitted data,
/// and saves discussions for the signed-in user.
/// </summary>
[Authorize]
public class Create : PageModel
{
    private readonly ApplicationDbContext _context;
    private readonly DiscussionThreadService _threadService;

    // Provides access to the database and discussion service.
    public Create(
        ApplicationDbContext context,
        DiscussionThreadService threadService)
    {
        _context = context;
        _threadService = threadService;
    }

    // Holds the form data submitted by the user.
    [BindProperty]
    public InputModel Input { get; set; } = new();

    // Gets the forum ID from the URL.
    [BindProperty(SupportsGet = true)]
    public int ForumId { get; set; }

    /// <summary>
    /// Holds and validates the information needed to create
    /// a discussion.
    /// </summary>
    public class InputModel
    {
        [Required]
        [MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        [Required]
        [MaxLength(10000)]
        public string Content { get; set; } = string.Empty;

        /// <summary>
        /// Indicates whether the submitted content uses rich-text formatting.
        /// </summary>
        public bool IsRichText { get; set; }
    }

    // Checks that the selected forum exists before showing the form.
    public async Task<IActionResult> OnGetAsync()
    {
        bool forumExists = await _context.Forums
            .AnyAsync(f => f.Id == ForumId && !f.IsDeleted);

        if (!forumExists)
            return NotFound();

        return Page();
    }

    // Validates the submitted data and saves the new discussion.
    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
            return Page();

        // Finds the forum this discussion belongs to.
        var forum = await _context.Forums
            .FirstOrDefaultAsync(f => f.Id == ForumId && !f.IsDeleted);

        if (forum == null)
            return NotFound();

        // Gets the ID of the signed-in user creating the discussion.
        string? userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
            return Challenge();

        // Creates the discussion using the submitted form data.
        var thread = new DiscussionThread
        {
            Title = Input.Title,
            Content = Input.Content,
            IsRichText = Input.IsRichText,
            ForumId = forum.Id,
            ApplicationUserId = userId,
            CreatedAt = DateTimeOffset.UtcNow
        };

        try
        {
            await _threadService.AddAsync(thread);
            return RedirectToPage("/Forums/Details", new { id = forum.Id });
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
                "The discussion could not be saved. Please try again.");

            return Page();
        }
    }
}
