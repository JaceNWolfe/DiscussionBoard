using System.ComponentModel.DataAnnotations;
using System.Collections.Generic;

namespace DiscussionBoard.Models
{
    /// <summary>
    /// Holds the data submitted when an admin creates a new forum.
    /// The validation attributes make sure the required fields are provided
    /// and stay within the allowed character limits.
    /// </summary>
    public class Forum : EntityBase
    {
        [Required]
        [MaxLength(100)]
        public string Name { get; set; } = string.Empty;

        [Required]
        [MaxLength(1000)]
        public string Description { get; set; } = string.Empty;

        public ICollection<DiscussionThread> DiscussionThreads { get; set; }
            = new List<DiscussionThread>();
    }
}
