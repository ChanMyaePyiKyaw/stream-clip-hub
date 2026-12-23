namespace StreamClip.Core.Entities;

/// <summary>Represents a single broadcast session on a channel.</summary>
public class StreamSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ChannelId { get; set; }
    public StreamChannel? Channel { get; set; }

    public string Title { get; set; } = string.Empty;
    public string? PlatformVideoUrl { get; set; }
    public bool IsLive { get; set; }
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? EndedAt { get; set; }

    public ICollection<ClipItem> Clips { get; set; } = new List<ClipItem>();
}
