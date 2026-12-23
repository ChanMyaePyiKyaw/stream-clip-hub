using StreamClip.Core.Enums;

namespace StreamClip.Core.Entities;

/// <summary>Represents a connected YouTube or Facebook channel for a streamer.</summary>
public class StreamChannel
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StreamerId { get; set; }
    public AppUser? Streamer { get; set; }

    public string ChannelName { get; set; } = string.Empty;
    public StreamPlatform Platform { get; set; }
    public string? ExternalChannelId { get; set; }

    /// <summary>Shared secret key used by the OBS companion or moderator quick-mark page.</summary>
    public string CompanionKey { get; set; } = Guid.NewGuid().ToString("N");
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<StreamSession> Sessions { get; set; } = new List<StreamSession>();
}
