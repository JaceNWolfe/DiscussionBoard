using System.Security.Claims;
using DiscussionBoard.Authorization;
using DiscussionBoard.Data;
using DiscussionBoard.Models;
using Microsoft.EntityFrameworkCore;

namespace DiscussionBoard.Services;

/// <summary>
/// Manages soft deletion and restoration of discussions and posts.
/// </summary>
public sealed class RecycleBinService : IRecycleBinService
{
    private readonly ApplicationDbContext _context;
    private readonly IApplicationAuthorizationService _authorizationService;
    private readonly ILogger<RecycleBinService> _logger;

    /// <summary>
    /// Creates the Recycle Bin service with its required dependencies.
    /// </summary>
    public RecycleBinService(
        ApplicationDbContext context,
        IApplicationAuthorizationService authorizationService,
        ILogger<RecycleBinService> logger)
    {
        _context = context;
        _authorizationService = authorizationService;
        _logger = logger;
    }

    /// <summary>
    /// Soft-deletes an authorized discussion.
    /// </summary>
    public async Task<bool> DeleteThreadAsync(
        int id, ClaimsPrincipal user)
    {
        var thread = await _context.DiscussionThreads
            .FirstOrDefaultAsync(t => t.Id == id);

        return await ChangeDeletionStateAsync(thread, user, true);
    }

    /// <summary>
    /// Soft-deletes an authorized post.
    /// </summary>
    public async Task<bool> DeletePostAsync(
        int id, ClaimsPrincipal user)
    {
        var post = await _context.Posts
            .FirstOrDefaultAsync(p => p.Id == id);

        return await ChangeDeletionStateAsync(post, user, true);
    }

    /// <summary>
    /// Restores an authorized deleted discussion.
    /// </summary>
    public async Task<bool> RestoreThreadAsync(
        int id, ClaimsPrincipal user)
    {
        var thread = await _context.DiscussionThreads
            .FirstOrDefaultAsync(t => t.Id == id);

        return await ChangeDeletionStateAsync(thread, user, false);
    }

    /// <summary>
    /// Restores an authorized deleted post.
    /// </summary>
    public async Task<bool> RestorePostAsync(
        int id, ClaimsPrincipal user)
    {
        var post = await _context.Posts
            .FirstOrDefaultAsync(p => p.Id == id);

        return await ChangeDeletionStateAsync(post, user, false);
    }

    /// <summary>
    /// Retrieves deleted discussions the current user can restore.
    /// </summary>
    public async Task<List<DiscussionThread>> GetDeletedThreadsAsync(
        ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true)
            return new List<DiscussionThread>();

        var threads = await _context.DiscussionThreads
            .AsNoTracking()
            .Include(t => t.ApplicationUser)
            .Include(t => t.Forum)
            .Where(t => t.IsDeleted)
            .ToListAsync();

        var authorized = new List<DiscussionThread>();

        foreach (var thread in threads)
        {
            if (await _authorizationService.CanEditAsync(user, thread))
                authorized.Add(thread);
        }

        return authorized
            .OrderByDescending(t => t.DeletedAt)
            .ToList();
    }

    /// <summary>
    /// Retrieves deleted posts the current user can restore.
    /// </summary>
    public async Task<List<Post>> GetDeletedPostsAsync(
        ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true)
            return new List<Post>();

        var posts = await _context.Posts
            .AsNoTracking()
            .Include(p => p.ApplicationUser)
            .Include(p => p.DiscussionThread)
            .Where(p => p.IsDeleted)
            .ToListAsync();

        var authorized = new List<Post>();

        foreach (var post in posts)
        {
            if (await _authorizationService.CanEditAsync(user, post))
                authorized.Add(post);
        }

        return authorized
            .OrderByDescending(p => p.DeletedAt)
            .ToList();
    }

    // Applies deletion or restoration after checking authorization.
    private async Task<bool> ChangeDeletionStateAsync(
        DiscussionBase? entity,
        ClaimsPrincipal user,
        bool isDeleted)
    {
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);

        if (entity == null ||
            user.Identity?.IsAuthenticated != true ||
            string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        if (!await _authorizationService.CanEditAsync(user, entity))
        {
            _logger.LogWarning(
                "Unauthorized deletion state change for {EntityType} " +
                "{EntityId} by user {UserId}.",
                entity.GetType().Name,
                entity.Id,
                userId);

            return false;
        }

        if (entity.IsDeleted == isDeleted)
            return false;

        entity.IsDeleted = isDeleted;
        entity.DeletedAt = isDeleted
            ? DateTimeOffset.UtcNow
            : null;

        entity.DeletedByUserId = isDeleted
            ? userId
            : null;

        try
        {
            await _context.SaveChangesAsync();

            _logger.LogInformation(
                "{EntityType} {EntityId} {Operation} by user {UserId}.",
                entity.GetType().Name,
                entity.Id,
                isDeleted ? "deleted" : "restored",
                userId);

            return true;
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(
                ex,
                "Failed to change deletion state for " +
                "{EntityType} {EntityId}.",
                entity.GetType().Name,
                entity.Id);

            throw;
        }
    }
}
