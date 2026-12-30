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

    /// <summary>Post-trigger capture delay in seconds before saving replay buffer so ending reactions aren't cut off.</summary>
    public int DelaySeconds { get; set; }

    /// <summary>Storage object key or relative local path for the raw clip.</summary>
    public string? RawClipPath { get; set; }

    /// <summary>Storage object key or relative local path for the edited 9:16 deliverable.</summary>
    public string? EditedClipPath { get; set; }

    public long FileSizeBytes { get; set; }

    /// <summary>Cached Gemini AI metadata for the raw highlight and edited 9:16 pre-review check.</summary>
    public string? AiTitle { get; set; }
    public int? AiTrimStartSeconds { get; set; }
    public int? AiTrimEndSeconds { get; set; }
    public string? AiHookSummary { get; set; }
    public string? AiSubtitlesSrt { get; set; }
    public string? AiCutOffWarning { get; set; }
    public string? AiReviewCheckJson { get; set; }
    public string? AiStatus { get; set; }
    public DateTimeOffset? AiAnalyzedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<ReviewComment> Comments { get; set; } = new List<ReviewComment>();
}
