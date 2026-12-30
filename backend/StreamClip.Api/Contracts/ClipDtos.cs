using StreamClip.Core.Enums;

namespace StreamClip.Api.Contracts;

public record CreateChannelRequest(string ChannelName, StreamPlatform Platform, string? ExternalChannelId);

public record ChannelDto(
    Guid Id,
    string ChannelName,
    StreamPlatform Platform,
    string? ExternalChannelId,
    string CompanionKey,
    DateTimeOffset CreatedAt,
    bool IsCompanionOnline,
    bool ObsConnected);

public record CompanionStatusDto(
    string CompanionKey,
    bool IsOnline,
    bool ObsConnected,
    int ConnectionCount);

public record CreateSessionRequest(Guid ChannelId, string Title, string? PlatformVideoUrl, bool IsLive);

public record SessionDto(
    Guid Id,
    Guid ChannelId,
    string Title,
    string? PlatformVideoUrl,
    bool IsLive,
    DateTimeOffset StartedAt);

public record MarkHighlightRequest(
    string CompanionKey,
    string? Title,
    TriggerSource Source,
    int OffsetSeconds,
    int DelaySeconds = 0,
    int PreBufferSeconds = 90,
    int PostBufferSeconds = 15);

public record UpdateClipStatusRequest(ClipStatus Status);

public record AddCommentRequest(int VideoTimestampSeconds, string Body, string? AuthorName);

public record ReviewCommentDto(
    Guid Id,
    string AuthorName,
    int VideoTimestampSeconds,
    string Body,
    DateTimeOffset CreatedAt);

public record AiReviewCheckDto(
    string SafeZoneStatus,
    string SafeZoneNote,
    string HookStrength,
    string HookNote,
    string AudioClarity,
    string AudioNote,
    string OverallNote,
    bool IsDemoMode,
    string ModelUsed,
    DateTimeOffset CheckedAt);

public record AnalyzeVodRequest(
    string YouTubeUrl,
    string? CompanionKey = null,
    string? Language = "my",
    int? StartSeconds = null,
    int? EndSeconds = null);

public record AiStatusDto(
    bool GeminiConfigured,
    string PrimaryModel,
    IReadOnlyList<string> FallbackModels,
    bool EnableDemoFallback,
    bool FfmpegAvailable,
    string StorageMode = "local",
    bool PresignedUploadEnabled = false);

public record PresignRawUploadRequest(
    Guid? ClipId,
    Guid? SessionId,
    string FileName,
    string? ContentType = null,
    long? FileSizeBytes = null);

public record PresignEditedUploadRequest(
    string FileName,
    string? ContentType = null,
    long? FileSizeBytes = null);

public record PresignedUploadResponseDto(
    bool PresignedEnabled,
    string StorageMode,
    string? UploadUrl,
    string? StorageKey,
    string ContentType,
    DateTimeOffset? ExpiresAt);

public record CompleteRawUploadRequest(
    Guid? ClipId,
    Guid? SessionId,
    string? Title,
    string StorageKey,
    string FileName,
    long? FileSizeBytes = null);

public record CompleteEditedUploadRequest(
    string StorageKey,
    long? FileSizeBytes = null);

public record VodHighlightSuggestionDto(
    int StartSeconds,
    int EndSeconds,
    string TimestampRange,
    string Title,
    string Reason,
    string ConfidenceLabel);

public record AnalyzeVodResponseDto(
    string YouTubeUrl,
    bool IsDemoMode,
    string ModelUsed,
    string Summary,
    IReadOnlyList<VodHighlightSuggestionDto> Highlights);

public record ClipItemDto(
    Guid Id,
    Guid StreamSessionId,
    string SessionTitle,
    string ChannelName,
    StreamPlatform Platform,
    string Title,
    TriggerSource Source,
    ClipStatus Status,
    int OffsetSeconds,
    int DelaySeconds,
    bool HasRawClip,
    bool HasEditedClip,
    long FileSizeBytes,
    string? AiTitle,
    int? AiTrimStartSeconds,
    int? AiTrimEndSeconds,
    string? AiHookSummary,
    bool HasSubtitles,
    string? AiCutOffWarning,
    AiReviewCheckDto? AiReviewCheck,
    string? AiStatus,
    DateTimeOffset? AiAnalyzedAt,
    DateTimeOffset CreatedAt,
    IReadOnlyList<ReviewCommentDto> Comments);
