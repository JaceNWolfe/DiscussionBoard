using DiscussionBoard.Data;
using DiscussionBoard.Models;
using DiscussionBoard.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DiscussionBoard.Pages.Forums
{
    /// <summary>
    /// Handles displaying a forum and its discussions.
    /// Loads the selected forum and retrieves its active discussions
    /// so they can be displayed on the Details page.
    /// </summary>
    public class DetailsModel : PageModel
    {
        private readonly ApplicationDbContext _context;
        private readonly DiscussionThreadService _threadService;

        // Provides access to the database and discussion service.
        public DetailsModel(
            ApplicationDbContext context,
            DiscussionThreadService threadService)
        {
            _context = context;
            _threadService = threadService;
        }

        // Stores the forum being displayed.
        public Forum? Forum { get; set; }

        // Holds the discussions belonging to this forum.
        public List<DiscussionThread> Threads { get; set; } = new();

        // Loads the selected forum and its discussions.
        public async Task<IActionResult> OnGetAsync(int id)
        {
            Forum = await _context.Forums
                .AsNoTracking()
                .FirstOrDefaultAsync(f => f.Id == id && !f.IsDeleted);

            if (Forum == null)
            {
                return NotFound();
            }

            Threads = await _threadService.GetForForumAsync(id);

            return Page();
        }
    }
}
