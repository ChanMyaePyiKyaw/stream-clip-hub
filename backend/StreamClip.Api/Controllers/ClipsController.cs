using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using System.Text;
using StreamClip.Api.Contracts;
using StreamClip.Api.Hubs;
using StreamClip.Api.Services;
using StreamClip.Core.Entities;
using StreamClip.Core.Enums;
using StreamClip.Core.Interfaces;
using StreamClip.Infrastructure.Data;

namespace StreamClip.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ClipsController(
    StreamClipDbContext db,
    IMediaStorageService storage,
    IHubContext<StreamTriggerHub> hub,
    GeminiClipAnalyzerService aiAnalyzer,
    ILogger<ClipsController> logger) : ControllerBase
{
    private static readonly HashSet<string> AllowedExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mov", ".mkv", ".webm" };

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ClipItemDto>>> GetClips(
        [FromQuery] ClipStatus? status,
        CancellationToken cancellationToken)
    {
        var query = db.Clips
            .AsNoTracking()
            .Include(c => c.StreamSession)
            .ThenInclude(s => s!.Channel)
            .Include(c => c.Comments)
            .ThenInclude(r => r.Author)
            .AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(c => c.Status == status.Value);
        }

        var entities = await query
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(cancellationToken);

        return Ok(entities.Select(ToDto).ToList());
    }

    /// <summary>
    /// Triggered by Moderator button, hotkey, or voice wake-word to mark a highlight timestamp
    /// and notify the streamer's OBS companion via SignalR.
    /// </summary>
    [HttpPost("mark")]
    public async Task<ActionResult<ClipItemDto>> MarkHighlight(
        [FromBody] MarkHighlightRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.CompanionKey))
        {
            return BadRequest(new { error = "CompanionKey is required." });
        }

        var channel = await db.Channels
            .FirstOrDefaultAsync(c => c.CompanionKey == request.CompanionKey.Trim(), cancellationToken);

        if (channel is null)
        {
            return NotFound(new { error = "Invalid companion key." });
        }

        var session = await db.Sessions
            .Where(s => s.ChannelId == channel.Id)
            .OrderByDescending(s => s.StartedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (session is null)
        {
            session = new StreamSession
            {
                ChannelId = channel.Id,
                Title = $"{channel.ChannelName} Live Session",
                IsLive = true
            };
            db.Sessions.Add(session);
        }

        var delaySeconds = Math.Clamp(request.DelaySeconds, 0, 60);
        var preBufferSeconds = Math.Clamp(request.PreBufferSeconds <= 0 ? 90 : request.PreBufferSeconds, 15, 300);
        var postBufferSeconds = Math.Clamp(request.PostBufferSeconds < 0 ? 15 : request.PostBufferSeconds, 0, 60);

        var clip = new ClipItem
        {
            StreamSessionId = session.Id,
            Title = string.IsNullOrWhiteSpace(request.Title)
                ? $"Highlight @ {TimeSpan.FromSeconds(Math.Max(0, request.OffsetSeconds)):hh\\:mm\\:ss}"
                : request.Title.Trim(),
            Source = request.Source,
            OffsetSeconds = Math.Max(0, request.OffsetSeconds),
            DelaySeconds = delaySeconds,
            Status = ClipStatus.New
        };

        db.Clips.Add(clip);
        await db.SaveChangesAsync(cancellationToken);

        await hub.Clients.Group(StreamTriggerHub.ChannelGroup(channel.CompanionKey))
            .SendAsync("TriggerClip", new
            {
                clipId = clip.Id,
                sessionId = session.Id,
                companionKey = channel.CompanionKey,
                clip.Title,
                clip.OffsetSeconds,
                clip.DelaySeconds,
                preBufferSeconds,
                postBufferSeconds,
                source = clip.Source.ToString()
            }, cancellationToken);

        await NotifyClipsChangedAsync(channel.CompanionKey, clip.Id, "marked", cancellationToken);

        var loaded = await LoadClipDtoAsync(clip.Id, cancellationToken);
        return Ok(loaded);
    }

    /// <summary>
    /// Uploads a 60s raw OBS clip (Phase 0 drag-drop or Phase 1 Companion).
    /// Provide clipId to attach the video to an existing marked highlight, or sessionId to create a new clip.
    /// </summary>
    [HttpPost("upload-raw")]
    [RequestSizeLimit(200 * 1024 * 1024)]
    public async Task<ActionResult<ClipItemDto>> UploadRawClip(
        [FromForm] Guid? clipId,
        [FromForm] Guid? sessionId,
        [FromForm] string? title,
        [FromForm] IFormFile file,
        CancellationToken cancellationToken)
    {
        var validationError = ValidateVideoFile(file);
        if (validationError is not null)
        {
            return BadRequest(new { error = validationError });
        }

        if (!clipId.HasValue && !sessionId.HasValue)
        {
            return BadRequest(new { error = "Either clipId or sessionId is required." });
        }

        ClipItem clip;
        string? companionKey;

        if (clipId.HasValue)
        {
            var existing = await db.Clips
                .Include(c => c.StreamSession)
                .ThenInclude(s => s!.Channel)
                .FirstOrDefaultAsync(c => c.Id == clipId.Value, cancellationToken);

            if (existing is null)
            {
                return NotFound(new { error = "Clip not found." });
            }

            await using var stream = file.OpenReadStream();
            var storageKey = await storage.SaveClipAsync(stream, file.FileName, cancellationToken);

            existing.RawClipPath = storageKey;
            existing.FileSizeBytes = file.Length;
            existing.UpdatedAt = DateTimeOffset.UtcNow;
            if (!string.IsNullOrWhiteSpace(title))
            {
                existing.Title = title.Trim();
            }

            await db.SaveChangesAsync(cancellationToken);
            clip = existing;
            companionKey = existing.StreamSession?.Channel?.CompanionKey;
        }
        else
        {
            var session = await db.Sessions
                .Include(s => s.Channel)
                .FirstOrDefaultAsync(s => s.Id == sessionId!.Value, cancellationToken);

            if (session is null)
            {
                return NotFound(new { error = "Stream session not found." });
            }

            await using var stream = file.OpenReadStream();
            var storageKey = await storage.SaveClipAsync(stream, file.FileName, cancellationToken);

            clip = new ClipItem
            {
                StreamSessionId = session.Id,
                Title = string.IsNullOrWhiteSpace(title)
                    ? Path.GetFileNameWithoutExtension(file.FileName)
                    : title.Trim(),
                Source = TriggerSource.ManualUpload,
                Status = ClipStatus.New,
                RawClipPath = storageKey,
                FileSizeBytes = file.Length
            };

            db.Clips.Add(clip);
            await db.SaveChangesAsync(cancellationToken);
            companionKey = session.Channel?.CompanionKey;
        }

        try
        {
            await aiAnalyzer.AnalyzeRawClipAsync(clip.Id, force: false, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Auto Gemini raw analysis skipped for Clip {ClipId}.", clip.Id);
        }

        if (!string.IsNullOrWhiteSpace(companionKey))
        {
            await hub.Clients.Group(StreamTriggerHub.ChannelGroup(companionKey))
                .SendAsync("ClipUploaded", new { clipId = clip.Id, clip.Title }, cancellationToken);
        }

        await NotifyClipsChangedAsync(companionKey, clip.Id, "raw-uploaded", cancellationToken);

        var loaded = await LoadClipDtoAsync(clip.Id, cancellationToken);
        return Ok(loaded);
    }

    /// <summary>Uploads an edited 9:16 vertical reel/short for streamer review.</summary>
    [HttpPost("{clipId:guid}/upload-edited")]
    [RequestSizeLimit(200 * 1024 * 1024)]
    public async Task<ActionResult<ClipItemDto>> UploadEditedClip(
        Guid clipId,
        [FromForm] IFormFile file,
        CancellationToken cancellationToken)
    {
        var validationError = ValidateVideoFile(file);
        if (validationError is not null)
        {
            return BadRequest(new { error = validationError });
        }

        var clip = await db.Clips
            .Include(c => c.StreamSession)
            .ThenInclude(s => s!.Channel)
            .FirstOrDefaultAsync(c => c.Id == clipId, cancellationToken);
        if (clip is null)
        {
            return NotFound(new { error = "Clip not found." });
        }

        await using var stream = file.OpenReadStream();
        var storageKey = await storage.SaveClipAsync(stream, file.FileName, cancellationToken);

        clip.EditedClipPath = storageKey;
        clip.Status = ClipStatus.PendingReview;
        clip.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            await aiAnalyzer.AnalyzeEditedClipAsync(clip.Id, force: true, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Auto Gemini 9:16 pre-check skipped for Clip {ClipId}.", clip.Id);
        }

        await NotifyClipsChangedAsync(clip.StreamSession?.Channel?.CompanionKey, clip.Id, "edited-uploaded", cancellationToken);

        var loaded = await LoadClipDtoAsync(clip.Id, cancellationToken);
        return Ok(loaded);
    }

    /// <summary>Triggers or returns cached Gemini AI analysis for a raw clip.</summary>
    [HttpPost("{clipId:guid}/analyze-raw")]
    public async Task<ActionResult<ClipItemDto>> AnalyzeRawClip(
        Guid clipId,
        [FromQuery] bool force = false,
        CancellationToken cancellationToken = default)
    {
        var analyzed = await aiAnalyzer.AnalyzeRawClipAsync(clipId, force, cancellationToken);
        if (analyzed is null)
        {
            return NotFound(new { error = "Clip not found." });
        }

        var loaded = await LoadClipDtoAsync(clipId, cancellationToken);
        var companionKey = await db.Clips
            .AsNoTracking()
            .Where(c => c.Id == clipId)
            .Select(c => c.StreamSession!.Channel!.CompanionKey)
            .FirstOrDefaultAsync(cancellationToken);

        await NotifyClipsChangedAsync(companionKey, clipId, "ai-raw-analyzed", cancellationToken);
        return Ok(loaded);
    }

    /// <summary>Runs or returns cached Gemini AI 9:16 Safe-Zone / Hook / Audio pre-review check.</summary>
    [HttpPost("{clipId:guid}/analyze-edited")]
    public async Task<ActionResult<ClipItemDto>> AnalyzeEditedClip(
        Guid clipId,
        [FromQuery] bool force = false,
        CancellationToken cancellationToken = default)
    {
        var check = await aiAnalyzer.AnalyzeEditedClipAsync(clipId, force, cancellationToken);
        if (check is null)
        {
            return NotFound(new { error = "Clip not found." });
        }

        var loaded = await LoadClipDtoAsync(clipId, cancellationToken);
        var companionKey = await db.Clips
            .AsNoTracking()
            .Where(c => c.Id == clipId)
            .Select(c => c.StreamSession!.Channel!.CompanionKey)
            .FirstOrDefaultAsync(cancellationToken);

        await NotifyClipsChangedAsync(companionKey, clipId, "ai-edited-checked", cancellationToken);
        return Ok(loaded);
    }

    /// <summary>Downloads AI-generated Burmese/English .srt subtitles for a clip.</summary>
    [HttpGet("{clipId:guid}/subtitles.srt")]
    public async Task<IActionResult> DownloadSubtitles(
        Guid clipId,
        CancellationToken cancellationToken)
    {
        var clip = await db.Clips.FirstOrDefaultAsync(c => c.Id == clipId, cancellationToken);
        if (clip is null)
        {
            return NotFound(new { error = "Clip not found." });
        }

        if (string.IsNullOrWhiteSpace(clip.AiSubtitlesSrt))
        {
            await aiAnalyzer.AnalyzeRawClipAsync(clipId, force: false, cancellationToken);
            clip = await db.Clips.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clipId, cancellationToken);
        }

        if (clip is null || string.IsNullOrWhiteSpace(clip.AiSubtitlesSrt))
        {
            return NotFound(new { error = "Subtitles not available yet." });
        }

        var bytes = Encoding.UTF8.GetBytes(clip.AiSubtitlesSrt);
        return File(bytes, "application/x-subrip; charset=utf-8", $"streamclip-{clipId:N}.srt");
    }

    /// <summary>Returns whether Gemini API key and FFmpeg are configured on the server (never exposes secrets).</summary>
    [HttpGet("ai-status")]
    public ActionResult<AiStatusDto> GetAiStatus()
    {
        return Ok(aiAnalyzer.GetStatus());
    }

    /// <summary>Scans a public YouTube VOD URL with Gemini multimodal AI to suggest highlight timestamps.</summary>
    [HttpPost("analyze-vod")]
    public async Task<ActionResult<AnalyzeVodResponseDto>> AnalyzeYoutubeVod(
        [FromBody] AnalyzeVodRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await aiAnalyzer.AnalyzeYoutubeVodAsync(request, cancellationToken);
            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet("{clipId:guid}/media/{kind}")]
    public async Task<IActionResult> StreamMedia(
        Guid clipId,
        string kind,
        CancellationToken cancellationToken)
    {
        var clip = await db.Clips.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clipId, cancellationToken);
        if (clip is null)
        {
            return NotFound();
        }

        var key = kind.Equals("edited", StringComparison.OrdinalIgnoreCase)
            ? clip.EditedClipPath
            : clip.RawClipPath;

        if (string.IsNullOrWhiteSpace(key) || !storage.Exists(key))
        {
            return NotFound(new { error = "Media file not uploaded yet." });
        }

        var stream = storage.OpenRead(key);
        if (stream is null)
        {
            return NotFound();
        }

        return File(stream, "video/mp4", enableRangeProcessing: true);
    }

    [HttpPatch("{clipId:guid}/status")]
    public async Task<ActionResult<ClipItemDto>> UpdateStatus(
        Guid clipId,
        [FromBody] UpdateClipStatusRequest request,
        CancellationToken cancellationToken)
    {
        var clip = await db.Clips
            .Include(c => c.StreamSession)
            .ThenInclude(s => s!.Channel)
            .FirstOrDefaultAsync(c => c.Id == clipId, cancellationToken);
        if (clip is null)
        {
            return NotFound(new { error = "Clip not found." });
        }

        clip.Status = request.Status;
        clip.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        await NotifyClipsChangedAsync(
            clip.StreamSession?.Channel?.CompanionKey,
            clip.Id,
            "status-updated",
            cancellationToken);

        var loaded = await LoadClipDtoAsync(clip.Id, cancellationToken);
        return Ok(loaded);
    }

    [HttpPost("{clipId:guid}/comments")]
    public async Task<ActionResult<ReviewCommentDto>> AddComment(
        Guid clipId,
        [FromBody] AddCommentRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Body))
        {
            return BadRequest(new { error = "Comment body is required." });
        }

        var clipInfo = await db.Clips
            .AsNoTracking()
            .Where(c => c.Id == clipId)
            .Select(c => new { c.Id, CompanionKey = c.StreamSession!.Channel!.CompanionKey })
            .FirstOrDefaultAsync(cancellationToken);
        if (clipInfo is null)
        {
            return NotFound(new { error = "Clip not found." });
        }

        var author = await db.Users.OrderBy(u => u.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        if (author is null)
        {
            return Conflict(new { error = "No user found." });
        }

        var comment = new ReviewComment
        {
            ClipItemId = clipId,
            AuthorId = author.Id,
            VideoTimestampSeconds = Math.Max(0, request.VideoTimestampSeconds),
            Body = request.Body.Trim()
        };

        db.ReviewComments.Add(comment);
        await db.SaveChangesAsync(cancellationToken);

        await NotifyClipsChangedAsync(clipInfo.CompanionKey, clipId, "comment-added", cancellationToken);

        var displayName = string.IsNullOrWhiteSpace(request.AuthorName)
            ? author.DisplayName
            : request.AuthorName.Trim();

        return Ok(new ReviewCommentDto(
            comment.Id,
            displayName,
            comment.VideoTimestampSeconds,
            comment.Body,
            comment.CreatedAt));
    }

    private Task NotifyClipsChangedAsync(
        string? companionKey,
        Guid clipId,
        string reason,
        CancellationToken cancellationToken)
    {
        var payload = new { clipId, reason };
        if (string.IsNullOrWhiteSpace(companionKey))
        {
            return hub.Clients.Group(StreamTriggerHub.DashboardGroup)
                .SendAsync("ClipsChanged", payload, cancellationToken);
        }

        return hub.Clients.Groups(
                StreamTriggerHub.DashboardGroup,
                StreamTriggerHub.ChannelGroup(companionKey))
            .SendAsync("ClipsChanged", payload, cancellationToken);
    }

    private static string? ValidateVideoFile(IFormFile? file)
    {
        if (file is null || file.Length == 0)
        {
            return "Video file is required.";
        }

        var ext = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(ext) || !AllowedExtensions.Contains(ext))
        {
            return "Unsupported file format. Allowed: .mp4, .mov, .mkv, .webm.";
        }

        return null;
    }

    private async Task<ClipItemDto?> LoadClipDtoAsync(Guid clipId, CancellationToken cancellationToken)
    {
        var entity = await db.Clips
            .AsNoTracking()
            .Include(c => c.StreamSession)
            .ThenInclude(s => s!.Channel)
            .Include(c => c.Comments)
            .ThenInclude(r => r.Author)
            .FirstOrDefaultAsync(c => c.Id == clipId, cancellationToken);

        return entity is null ? null : ToDto(entity);
    }

    private static ClipItemDto ToDto(ClipItem c) => new(
        c.Id,
        c.StreamSessionId,
        c.StreamSession?.Title ?? "Stream Session",
        c.StreamSession?.Channel?.ChannelName ?? "Channel",
        c.StreamSession?.Channel?.Platform ?? StreamPlatform.YouTube,
        c.Title,
        c.Source,
        c.Status,
        c.OffsetSeconds,
        c.DelaySeconds,
        !string.IsNullOrWhiteSpace(c.RawClipPath),
        !string.IsNullOrWhiteSpace(c.EditedClipPath),
        c.FileSizeBytes,
        c.AiTitle,
        c.AiTrimStartSeconds,
        c.AiTrimEndSeconds,
        c.AiHookSummary,
        !string.IsNullOrWhiteSpace(c.AiSubtitlesSrt),
        c.AiCutOffWarning,
        GeminiClipAnalyzerService.ParseReviewCheck(c.AiReviewCheckJson),
        c.AiStatus,
        c.AiAnalyzedAt,
        c.CreatedAt,
        c.Comments
            .OrderBy(r => r.VideoTimestampSeconds)
            .Select(r => new ReviewCommentDto(
                r.Id,
                r.Author?.DisplayName ?? "Reviewer",
                r.VideoTimestampSeconds,
                r.Body,
                r.CreatedAt))
            .ToList());
}
