using Microsoft.AspNetCore.SignalR;
using StreamClip.Api.Contracts;
using StreamClip.Api.Services;

namespace StreamClip.Api.Hubs;

/// <summary>
/// Real-time SignalR hub connecting the Moderator web remote,
/// OBS Tray Companion, and Streamer/Editor dashboards.
/// </summary>
public class StreamTriggerHub(CompanionPresenceTracker tracker) : Hub
{
    public const string DashboardGroup = "dashboard";

    public static string ChannelGroup(string companionKey) => $"channel:{companionKey.Trim()}";

    /// <summary>Subscribes a web dashboard client to live clip and companion status updates.</summary>
    public Task JoinDashboard() =>
        Groups.AddToGroupAsync(Context.ConnectionId, DashboardGroup);

    /// <summary>Unsubscribes a web dashboard client from live updates.</summary>
    public Task LeaveDashboard() =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, DashboardGroup);

    /// <summary>Joins a channel room using the streamer's companion key.</summary>
    public Task JoinChannel(string companionKey)
    {
        if (string.IsNullOrWhiteSpace(companionKey))
        {
            return Task.CompletedTask;
        }

        return Groups.AddToGroupAsync(Context.ConnectionId, ChannelGroup(companionKey));
    }

    /// <summary>Leaves a channel room.</summary>
    public Task LeaveChannel(string companionKey)
    {
        if (string.IsNullOrWhiteSpace(companionKey))
        {
            return Task.CompletedTask;
        }

        return Groups.RemoveFromGroupAsync(Context.ConnectionId, ChannelGroup(companionKey));
    }

    /// <summary>Registers an active OBS Companion client and broadcasts its online state.</summary>
    public async Task RegisterCompanion(string companionKey, bool obsConnected)
    {
        if (string.IsNullOrWhiteSpace(companionKey))
        {
            return;
        }

        var normalized = tracker.Register(Context.ConnectionId, companionKey, obsConnected);
        await Groups.AddToGroupAsync(Context.ConnectionId, ChannelGroup(normalized));
        await BroadcastCompanionStatusAsync(normalized);
    }

    /// <summary>Updates whether local OBS WebSocket is currently connected for this companion.</summary>
    public async Task UpdateObsStatus(bool obsConnected)
    {
        var key = tracker.UpdateObsStatus(Context.ConnectionId, obsConnected);
        if (!string.IsNullOrWhiteSpace(key))
        {
            await BroadcastCompanionStatusAsync(key);
        }
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var key = tracker.Unregister(Context.ConnectionId);
        if (!string.IsNullOrWhiteSpace(key))
        {
            await BroadcastCompanionStatusAsync(key);
        }

        await base.OnDisconnectedAsync(exception);
    }

    private Task BroadcastCompanionStatusAsync(string companionKey)
    {
        var snapshot = tracker.GetStatus(companionKey);
        var dto = new CompanionStatusDto(
            snapshot.CompanionKey,
            snapshot.IsOnline,
            snapshot.ObsConnected,
            snapshot.ConnectionCount);

        return Clients.Groups(DashboardGroup, ChannelGroup(companionKey))
            .SendAsync("CompanionStatusChanged", dto);
    }
}
