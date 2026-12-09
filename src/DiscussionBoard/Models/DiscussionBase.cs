using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace DiscussionBoard.Models
{
    public abstract class DiscussionBase : EntityBase
    {
        [Required]
        [MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        [Required]
        [MaxLength(10000)]
        public string Content { get; set; } = string.Empty;

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

        [Required]
        public string ApplicationUserId { get; set; } = string.Empty;

        public ApplicationUser ApplicationUser { get; set; } = null!;

        /// <summary>
        /// Indicates whether the content contains sanitized HTML
        /// instead of plain text.
        /// </summary>
        public bool IsRichText { get; set; } = false;

        /// <summary>
        /// Records when the discussion or post was soft-deleted.
        /// </summary>
        public DateTimeOffset? DeletedAt { get; set; }

        /// <summary>
        /// Records the ID of the user who deleted the content.
        /// </summary>
        public string? DeletedByUserId { get; set; }
    }
}
