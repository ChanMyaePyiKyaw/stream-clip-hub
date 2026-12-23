using Microsoft.EntityFrameworkCore;
using StreamClip.Core.Entities;
using StreamClip.Core.Enums;
using StreamClip.Infrastructure.Data;

namespace StreamClip.Infrastructure.Data;

/// <summary>Seeds initial demo data in development when the database is empty.</summary>
public static class DevDatabaseSeeder
{
    public static async Task SeedAsync(StreamClipDbContext db)
    {
        if (await db.Users.AnyAsync())
        {
            return;
        }

        var streamer = new AppUser
        {
            DisplayName = "Demo Streamer",
            Email = "streamer@streamclip.local",
            Role = UserRole.Streamer,
            PasswordHash = "DEV_ONLY_PLACEHOLDER"
        };

        var editor = new AppUser
        {
            DisplayName = "Demo Editor",
            Email = "editor@streamclip.local",
            Role = UserRole.Editor,
            PasswordHash = "DEV_ONLY_PLACEHOLDER"
        };

        var channel = new StreamChannel
        {
            Streamer = streamer,
            ChannelName = "Myanmar Gaming Live (Demo)",
            Platform = StreamPlatform.YouTube,
            CompanionKey = "demo-obs-key-001"
        };

        var session = new StreamSession
        {
            Channel = channel,
            Title = "MLBB Ranked Night Stream #1",
            IsLive = true
        };

        var sampleClip = new ClipItem
        {
            StreamSession = session,
            AssignedEditor = editor,
            Title = "Savage Highlight @ 00:42:15",
            Source = TriggerSource.ModButton,
            Status = ClipStatus.New,
            OffsetSeconds = 2535
        };

        db.Users.AddRange(streamer, editor);
        db.Channels.Add(channel);
        db.Sessions.Add(session);
        db.Clips.Add(sampleClip);

        await db.SaveChangesAsync();
    }
}
