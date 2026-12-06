using System.ComponentModel.DataAnnotations;

namespace DiscussionBoard.Models;

/// <summary>
/// Represents the information entered when creating a new forum.
/// Contains validation rules for the forum name and description.
/// </summary>
public class ForumInput
{
    /// <summary>
    /// Gets or sets the name of the forum.
    /// The name is required and cannot exceed 100 characters.
    /// </summary>
    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the description of the forum.
    /// The description is required and cannot exceed 1000 characters.
    /// </summary>
    [Required]
    [MaxLength(1000)]
    public string Description { get; set; } = string.Empty;
}
