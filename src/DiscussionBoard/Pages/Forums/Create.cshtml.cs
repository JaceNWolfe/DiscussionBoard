using DiscussionBoard.Authorization;
using DiscussionBoard.Models;
using DiscussionBoard.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DiscussionBoard.Pages.Forums;

/// <summary>
/// Handles creating new forums.
/// Only users with the Admin role can access this page.
/// Validates the submitted information and saves the new forum.
/// </summary>
[Authorize(Roles = ApplicationRoles.Admin)]
public class CreateModel : PageModel
{
    private readonly ForumService _forumService;

    // Provides access to the forum service for saving new forums.
    public CreateModel(ForumService forumService)
    {
        _forumService = forumService;
    }

    // Holds the information entered into the Create Forum form.
    [BindProperty]
    public ForumInput Input { get; set; } = new();

    // Validates the form and saves the new forum.
    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
            return Page();

        // Creates a forum using only the values from the input model.
        var forum = new Forum
        {
            Name = Input.Name,
            Description = Input.Description
        };

        try
        {
            await _forumService.AddAsync(forum);

            return RedirectToPage("/Forums/Details", new { id = forum.Id });
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(
                string.Empty,
                "The forum could not be created. Please try again.");

            return Page();
        }
    }
}
