namespace StreamClip.Core.Enums;

/// <summary>Roles supported across the StreamClip platform.</summary>
public enum UserRole
{
    Streamer = 1,
    Editor = 2,
    Moderator = 3,
    Admin = 4
}

/// <summary>Supported live-streaming platforms.</summary>
public enum StreamPlatform
{
    YouTube = 1,
    Facebook = 2
}

/// <summary>How a highlight clip was captured or submitted.</summary>
public enum TriggerSource
{
    ManualUpload = 1,
    Hotkey = 2,
    ModButton = 3,
    VoiceKeyword = 4,
    ChatSpike = 5,
    AudioPeak = 6
}

/// <summary>Lifecycle status of a clip from raw capture to streamer approval.</summary>
public enum ClipStatus
{
    New = 1,
    Claimed = 2,
    Editing = 3,
    PendingReview = 4,
    ChangesRequested = 5,
    Approved = 6,
    Skipped = 7
}
