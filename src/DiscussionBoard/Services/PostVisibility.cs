using DiscussionBoard.Models;

namespace DiscussionBoard.Services;

/// <summary>
/// Determines whether posts and their ancestors are visible.
/// </summary>
public static class PostVisibility
{
    /// <summary>
    /// Checks whether a post and all its parent posts are active.
    /// </summary>
    public static bool IsVisible(
        Post post,
        IReadOnlyDictionary<int, Post> posts)
    {
        var visited = new HashSet<int>();
        var current = post;

        while (true)
        {
            if (current.IsDeleted)
                return false;

            if (!visited.Add(current.Id))
                return false;

            if (current.ParentPostId == null)
                return true;

            if (!posts.TryGetValue(
                    current.ParentPostId.Value,
                    out var parent))
            {
                return false;
            }

            if (parent.DiscussionThreadId != post.DiscussionThreadId)
                return false;

            current = parent;
        }
    }
}
