using DiscussionBoard.Data;
using DiscussionBoard.Models;
using Microsoft.EntityFrameworkCore;

namespace DiscussionBoard.Services
{
    // Handles forum database operations.
    public class ForumService
    {
        private readonly ApplicationDbContext _context;

        public ForumService(ApplicationDbContext context)
        {
            _context = context;
        }

        // Gets all forums that haven't been deleted.
        public async Task<List<Forum>> GetAllAsync()
        {
            return await _context.Forums
                .Where(f => !f.IsDeleted)
                .ToListAsync();
        }

        // Saves a new forum to the database.
        public async Task AddAsync(Forum forum)
        {
            await _context.Forums.AddAsync(forum);
            await _context.SaveChangesAsync();
        }
    }
}
