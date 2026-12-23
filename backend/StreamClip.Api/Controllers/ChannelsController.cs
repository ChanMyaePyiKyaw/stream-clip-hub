using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StreamClip.Api.Contracts;
using StreamClip.Api.Services;
using StreamClip.Core.Entities;
using StreamClip.Infrastructure.Data;

namespace StreamClip.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ChannelsController(
    StreamClipDbContext db,
    CompanionPresenceTracker companionTracker) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ChannelDto>>> GetChannels(CancellationToken cancellationToken)
    {
        var rows = await db.Channels
            .AsNoTracking()
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new
            {
                c.Id,
                c.ChannelName,
                c.Platform,
                c.ExternalChannelId,
                c.CompanionKey,
                c.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var channels = rows.Select(c =>
        {
            var status = companionTracker.GetStatus(c.CompanionKey);
            return new ChannelDto(
                c.Id,
                c.ChannelName,
                c.Platform,
                c.ExternalChannelId,
                c.CompanionKey,
                c.CreatedAt,
                status.IsOnline,
                status.ObsConnected);
        }).ToList();

        return Ok(channels);
    }

    [HttpGet("{companionKey}/companion-status")]
    public ActionResult<CompanionStatusDto> GetCompanionStatus(string companionKey)
    {
        if (string.IsNullOrWhiteSpace(companionKey))
        {
            return BadRequest(new { error = "CompanionKey is required." });
        }

        var status = companionTracker.GetStatus(companionKey);
        return Ok(new CompanionStatusDto(
            status.CompanionKey,
            status.IsOnline,
            status.ObsConnected,
            status.ConnectionCount));
    }

    [HttpPost]
    public async Task<ActionResult<ChannelDto>> CreateChannel(
        [FromBody] CreateChannelRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.ChannelName))
        {
            return BadRequest(new { error = "ChannelName is required." });
        }

        // Phase 0 MVP attaches new channels to the default workspace streamer until full JWT auth is enabled.
        var streamer = await db.Users.OrderBy(u => u.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        if (streamer is null)
        {
            return Conflict(new { error = "No base streamer user found." });
        }

        var channel = new StreamChannel
        {
            StreamerId = streamer.Id,
            ChannelName = request.ChannelName.Trim(),
            Platform = request.Platform,
            ExternalChannelId = request.ExternalChannelId?.Trim()
        };

        db.Channels.Add(channel);
        await db.SaveChangesAsync(cancellationToken);

        var status = companionTracker.GetStatus(channel.CompanionKey);
        return CreatedAtAction(
            nameof(GetChannels),
            new ChannelDto(
                channel.Id,
                channel.ChannelName,
                channel.Platform,
                channel.ExternalChannelId,
                channel.CompanionKey,
                channel.CreatedAt,
                status.IsOnline,
                status.ObsConnected));
    }

    [HttpGet("{channelId:guid}/sessions")]
    public async Task<ActionResult<IReadOnlyList<SessionDto>>> GetSessions(
        Guid channelId,
        CancellationToken cancellationToken)
    {
        var sessions = await db.Sessions
            .AsNoTracking()
            .Where(s => s.ChannelId == channelId)
            .OrderByDescending(s => s.StartedAt)
            .Select(s => new SessionDto(
                s.Id,
                s.ChannelId,
                s.Title,
                s.PlatformVideoUrl,
                s.IsLive,
                s.StartedAt))
            .ToListAsync(cancellationToken);

        return Ok(sessions);
    }

    [HttpPost("sessions")]
    public async Task<ActionResult<SessionDto>> CreateSession(
        [FromBody] CreateSessionRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Title))
        {
            return BadRequest(new { error = "Session title is required." });
        }

        var channelExists = await db.Channels.AnyAsync(c => c.Id == request.ChannelId, cancellationToken);
        if (!channelExists)
        {
            return NotFound(new { error = "Channel not found." });
        }

        var session = new StreamSession
        {
            ChannelId = request.ChannelId,
            Title = request.Title.Trim(),
            PlatformVideoUrl = request.PlatformVideoUrl?.Trim(),
            IsLive = request.IsLive
        };

        db.Sessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);

        return Ok(new SessionDto(
            session.Id,
            session.ChannelId,
            session.Title,
            session.PlatformVideoUrl,
            session.IsLive,
            session.StartedAt));
    }
}
