using DiscussionBoard.Data;
using DiscussionBoard.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DiscussionBoard.Services
{
    public class DiscussionThreadService
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<DiscussionThreadService> _logger;
        private readonly IHtmlSanitizationService _htmlSanitizationService;


        /// <summary>
        /// Creates a discussion service using default logging
        /// and HTML sanitization.
        /// </summary>
        /// <param name="context">The application database context.</param>
        public DiscussionThreadService(ApplicationDbContext context)
            : this(
                context,
                Microsoft.Extensions.Logging.Abstractions
                    .NullLogger<DiscussionThreadService>.Instance,
                new HtmlSanitizationService())
        {
        }

        /// <summary>
        /// Creates a discussion service with logging.
        /// </summary>
        /// <param name="context">The application database context.</param>
        /// <param name="logger">The service logger.</param>
        public DiscussionThreadService(
            ApplicationDbContext context,
            ILogger<DiscussionThreadService> logger)
            : this(context, logger, new HtmlSanitizationService())
        {
        }

        /// <summary>
        /// Creates a discussion service with logging and sanitization.
        /// </summary>
        /// <param name="context">The application database context.</param>
        /// <param name="logger">The service logger.</param>
        /// <param name="htmlSanitizationService">
        /// The HTML sanitization service.
        /// </param>
        public DiscussionThreadService(
            ApplicationDbContext context,
            ILogger<DiscussionThreadService> logger,
            IHtmlSanitizationService htmlSanitizationService)
        {
            _context = context;
            _logger = logger;
            _htmlSanitizationService = htmlSanitizationService;
        }

        public async Task<DiscussionThread?> GetAsync(int id)
        {
            return await _context.DiscussionThreads
                .AsNoTracking()
                .Include(t => t.ApplicationUser)
                .FirstOrDefaultAsync(t => t.Id == id && !t.IsDeleted);
        }

        public async Task<List<DiscussionThread>> GetForForumAsync(int forumId)
        {
            return await _context.DiscussionThreads
                .AsNoTracking()
                .Include(t => t.ApplicationUser)
                .Where(t => t.ForumId == forumId && !t.IsDeleted)
                .ToListAsync();
        }

        /// <summary>
        /// Creates a discussion after sanitizing rich-text content.
        /// </summary>
        /// <param name="thread">The discussion to create.</param>
        /// <exception cref="RichTextValidationException">
        /// Thrown when rich-text content is invalid.
        /// </exception>
        /// <exception cref="DbUpdateException">
        /// Thrown when the discussion cannot be saved.
        /// </exception>
        public async Task AddAsync(DiscussionThread thread)
        {
            if (thread.IsRichText)
            {
                thread.Content =
                    _htmlSanitizationService.SanitizeAndValidate(
                        thread.Content);
            }

            try
            {
                await _context.DiscussionThreads.AddAsync(thread);
                await _context.SaveChangesAsync();

                _logger.LogInformation(
                    "Discussion thread {ThreadId} created in forum {ForumId}",
                    thread.Id,
                    thread.ForumId);
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to add discussion thread {ThreadId}.",
                    thread.Id);

                throw;
            }
        }

        /// <summary>
/// Updates an existing discussion and sanitizes rich-text content.
/// </summary>
/// <param name="thread">The updated discussion.</param>
/// <exception cref="KeyNotFoundException">
/// Thrown when the discussion does not exist.
/// </exception>
/// <exception cref="RichTextValidationException">
/// Thrown when rich-text content is invalid.
/// </exception>
/// <exception cref="DbUpdateException">
/// Thrown when the changes cannot be saved.
/// </exception>
public async Task UpdateAsync(DiscussionThread thread)
{
    try
    {
        var existingThread = await _context.DiscussionThreads
            .FirstOrDefaultAsync(t =>
                t.Id == thread.Id && !t.IsDeleted);

        if (existingThread == null)
        {
            throw new KeyNotFoundException(
                $"Discussion thread {thread.Id} was not found.");
        }

        var content = thread.IsRichText
            ? _htmlSanitizationService.SanitizeAndValidate(
                thread.Content)
            : thread.Content;

        existingThread.Title = thread.Title;
        existingThread.Content = content;
        existingThread.IsRichText = thread.IsRichText;

        await _context.SaveChangesAsync();

        _logger.LogInformation(
            "Discussion thread {ThreadId} updated.",
            thread.Id);
    }
    catch (DbUpdateException ex)
    {
        _logger.LogError(
            ex,
            "Failed to update discussion thread {ThreadId}.",
            thread.Id);

        throw;
    }
}
    }
}
