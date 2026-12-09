using DiscussionBoard.Data;
using DiscussionBoard.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DiscussionBoard.Services
{
    public class PostService
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<PostService> _logger;
        private readonly IHtmlSanitizationService _htmlSanitizationService;

        /// <summary>
        /// Creates a post service using default logging and sanitization.
        /// </summary>
        /// <param name="context">The application database context.</param>
        public PostService(ApplicationDbContext context)
            : this(
                context,
                Microsoft.Extensions.Logging.Abstractions
                    .NullLogger<PostService>.Instance,
                new HtmlSanitizationService())
        {
        }

        /// <summary>
        /// Creates a post service with logging.
        /// </summary>
        /// <param name="context">The application database context.</param>
        /// <param name="logger">The service logger.</param>
        public PostService(
            ApplicationDbContext context,
            ILogger<PostService> logger)
            : this(context, logger, new HtmlSanitizationService())
        {
        }

        /// <summary>
        /// Creates a post service with logging and sanitization.
        /// </summary>
        /// <param name="context">The application database context.</param>
        /// <param name="logger">The service logger.</param>
        /// <param name="htmlSanitizationService">
        /// The HTML sanitization service.
        /// </param>
        public PostService(
            ApplicationDbContext context,
            ILogger<PostService> logger,
            IHtmlSanitizationService htmlSanitizationService)
        {
            _context = context;
            _logger = logger;
            _htmlSanitizationService = htmlSanitizationService;
        }

        /// <summary>
        /// Retrieves visible posts from an active discussion.
        /// </summary>
        public async Task<List<Post>> GetForThreadAsync(int threadId)
        {
            var threadExists = await _context.DiscussionThreads
                .AnyAsync(t => t.Id == threadId && !t.IsDeleted);

            if (!threadExists)
                return new List<Post>();

            var posts = await _context.Posts
                .AsNoTracking()
                .Include(p => p.ApplicationUser)
                .Where(p => p.DiscussionThreadId == threadId)
                .ToListAsync();

            var lookup = posts.ToDictionary(p => p.Id);

            return posts
                .Where(p => PostVisibility.IsVisible(p, lookup))
                .ToList();
        }

        /// <summary>
        /// Creates a post after sanitizing rich-text content.
        /// </summary>
        /// <param name="post">The post to create.</param>
        /// <exception cref="RichTextValidationException">
        /// Thrown when rich-text content is invalid.
        /// </exception>
        /// <exception cref="DbUpdateException">
        /// Thrown when the post cannot be saved.
        /// </exception>
        public async Task AddAsync(Post post)
        {
            var threadExists = await _context.DiscussionThreads
                .AnyAsync(t =>
                    t.Id == post.DiscussionThreadId &&
                    !t.IsDeleted);

            if (!threadExists)
            {
                throw new KeyNotFoundException("Discussion not found.");
            }

            if (post.ParentPostId.HasValue)
            {
                var parent = await GetAsync(post.ParentPostId.Value);

                if (parent == null ||
                    parent.DiscussionThreadId != post.DiscussionThreadId)
                {
                    throw new KeyNotFoundException("Parent post not found.");
                }
            }

            if (post.IsRichText)
            {
                post.Content =
                    _htmlSanitizationService.SanitizeAndValidate(
                        post.Content);
            }

            try
            {
                await _context.Posts.AddAsync(post);
                await _context.SaveChangesAsync();

                _logger.LogInformation(
                    "Post {PostId} created in discussion thread {ThreadId}",
                    post.Id,
                    post.DiscussionThreadId);
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to save post for thread {ThreadId}.",
                    post.DiscussionThreadId);

                throw;
            }
        }

        /// <summary>
        /// Retrieves a post only when its discussion and ancestors
        /// are visible.
        /// </summary>
        public async Task<Post?> GetAsync(int id)
        {
            var post = await _context.Posts
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == id && !p.IsDeleted);

            if (post == null)
                return null;

            var visiblePosts = await GetForThreadAsync(
                post.DiscussionThreadId);

            return visiblePosts.FirstOrDefault(p => p.Id == id);
        }

        /// <summary>
        /// Updates an existing post and sanitizes rich-text content.
        /// </summary>
        /// <param name="post">The updated post.</param>
        /// <exception cref="KeyNotFoundException">
        /// Thrown when the post does not exist.
        /// </exception>
        /// <exception cref="RichTextValidationException">
        /// Thrown when rich-text content is invalid.
        /// </exception>
        /// <exception cref="DbUpdateException">
        /// Thrown when the changes cannot be saved.
        /// </exception>
        public async Task UpdateAsync(Post post)
        {
            try
            {
                var visiblePost = await GetAsync(post.Id);

                if (visiblePost == null)
                {
                    throw new KeyNotFoundException("Post not found.");
                }

                var existingPost = await _context.Posts
                    .FirstOrDefaultAsync(p =>
                        p.Id == post.Id && !p.IsDeleted);

                if (existingPost == null)
                {
                    throw new KeyNotFoundException("Post not found.");
                }

                var content = post.IsRichText
                    ? _htmlSanitizationService.SanitizeAndValidate(
                        post.Content)
                    : post.Content;

                existingPost.Title = post.Title;
                existingPost.Content = content;
                existingPost.IsRichText = post.IsRichText;

                await _context.SaveChangesAsync();

                _logger.LogInformation(
                    "Post {PostId} updated.",
                    post.Id);
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to update post {PostId}.",
                    post.Id);

                throw;
            }
        }
    }
}
