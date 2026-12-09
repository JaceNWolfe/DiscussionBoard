using DiscussionBoard.Models;
using DiscussionBoard.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DiscussionBoard.Pages;

/// <summary>
/// Displays deleted content and handles authorized restoration.
/// </summary>
[Authorize]
public class RecycleBinModel : PageModel
{
    private readonly IRecycleBinService _recycleBinService;

    /// <summary>
    /// Creates the Recycle Bin page model.
    /// </summary>
    public RecycleBinModel(IRecycleBinService recycleBinService)
    {
        _recycleBinService = recycleBinService;
    }

    /// <summary>
    /// Deleted discussions available to the current user.
    /// </summary>
    public List<DiscussionThread> DeletedThreads { get; private set; }
        = new();

    /// <summary>
    /// Deleted posts available to the current user.
    /// </summary>
    public List<Post> DeletedPosts { get; private set; }
        = new();

    /// <summary>
    /// Loads deleted content the current user can restore.
    /// </summary>
    public async Task OnGetAsync()
    {
        DeletedThreads = await _recycleBinService
            .GetDeletedThreadsAsync(User);

        DeletedPosts = await _recycleBinService
            .GetDeletedPostsAsync(User);
    }

    /// <summary>
    /// Restores an authorized discussion.
    /// </summary>
    public async Task<IActionResult> OnPostRestoreThreadAsync(int id)
    {
        if (!await _recycleBinService.RestoreThreadAsync(id, User))
            return NotFound();

        TempData["SuccessMessage"] = "Discussion restored successfully.";

        return RedirectToPage();
    }

    /// <summary>
    /// Restores an authorized post.
    /// </summary>
    public async Task<IActionResult> OnPostRestorePostAsync(int id)
    {
        if (!await _recycleBinService.RestorePostAsync(id, User))
            return NotFound();

        TempData["SuccessMessage"] = "Post restored successfully.";

        return RedirectToPage();
    }
}
