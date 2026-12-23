namespace StreamClip.Core.Entities;

/// <summary>Timestamped feedback left by a streamer or editor on a clip.</summary>
public class ReviewComment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClipItemId { get; set; }
    public ClipItem? ClipItem { get; set; }

    public Guid AuthorId { get; set; }
    public AppUser? Author { get; set; }

    public int VideoTimestampSeconds { get; set; }
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
