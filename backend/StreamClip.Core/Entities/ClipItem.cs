using StreamClip.Core.Enums;

namespace StreamClip.Core.Entities;

/// <summary>Represents a highlight clip moving from raw OBS capture through editing and review.</summary>
public class ClipItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StreamSessionId { get; set; }
    public StreamSession? StreamSession { get; set; }

    public Guid? AssignedEditorId { get; set; }
    public AppUser? AssignedEditor { get; set; }

    public string Title { get; set; } = string.Empty;
    public TriggerSource Source { get; set; } = TriggerSource.ManualUpload;
    public ClipStatus Status { get; set; } = ClipStatus.New;

    /// <summary>Timestamp offset in seconds within the live broadcast.</summary>
    public int OffsetSeconds { get; set; }

    /// <summary>Storage object key or relative local path for the raw 60s clip.</summary>
    public string? RawClipPath { get; set; }

    /// <summary>Storage object key or relative local path for the edited 9:16 deliverable.</summary>
    public string? EditedClipPath { get; set; }

    public long FileSizeBytes { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<ReviewComment> Comments { get; set; } = new List<ReviewComment>();
}
