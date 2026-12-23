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
    int OffsetSeconds);

public record UpdateClipStatusRequest(ClipStatus Status);

public record AddCommentRequest(int VideoTimestampSeconds, string Body, string? AuthorName);

public record ReviewCommentDto(
    Guid Id,
    string AuthorName,
    int VideoTimestampSeconds,
    string Body,
    DateTimeOffset CreatedAt);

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
    bool HasRawClip,
    bool HasEditedClip,
    long FileSizeBytes,
    DateTimeOffset CreatedAt,
    IReadOnlyList<ReviewCommentDto> Comments);
