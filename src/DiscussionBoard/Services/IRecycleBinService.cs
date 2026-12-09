using System.Security.Claims;
using DiscussionBoard.Models;

namespace DiscussionBoard.Services;

/// <summary>
/// Provides soft deletion and restoration of discussions and posts.
/// </summary>
public interface IRecycleBinService
{
    /// <summary>
    /// Soft-deletes a discussion when the user is authorized.
    /// </summary>
    Task<bool> DeleteThreadAsync(int id, ClaimsPrincipal user);

    /// <summary>
    /// Soft-deletes a post when the user is authorized.
    /// </summary>
    Task<bool> DeletePostAsync(int id, ClaimsPrincipal user);

    /// <summary>
    /// Restores a deleted discussion when the user is authorized.
    /// </summary>
    Task<bool> RestoreThreadAsync(int id, ClaimsPrincipal user);

    /// <summary>
    /// Restores a deleted post when the user is authorized.
    /// </summary>
    Task<bool> RestorePostAsync(int id, ClaimsPrincipal user);

    /// <summary>
    /// Retrieves deleted discussions the user is authorized to restore.
    /// </summary>
    Task<List<DiscussionThread>> GetDeletedThreadsAsync(
        ClaimsPrincipal user);

    /// <summary>
    /// Retrieves deleted posts the user is authorized to restore.
    /// </summary>
    Task<List<Post>> GetDeletedPostsAsync(
        ClaimsPrincipal user);
}
