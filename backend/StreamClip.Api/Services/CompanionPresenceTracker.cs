using System.Collections.Concurrent;

namespace StreamClip.Api.Services;

/// <summary>Tracks live SignalR connections for OBS Companion clients by companion key.</summary>
public sealed class CompanionPresenceTracker
{
    private sealed record ConnectionEntry(string CompanionKey, bool ObsConnected);

    private readonly ConcurrentDictionary<string, ConnectionEntry> _connections = new();

    public string Register(string connectionId, string companionKey, bool obsConnected)
    {
        var normalized = companionKey.Trim();
        _connections[connectionId] = new ConnectionEntry(normalized, obsConnected);
        return normalized;
    }

    public string? UpdateObsStatus(string connectionId, bool obsConnected)
    {
        if (_connections.TryGetValue(connectionId, out var existing))
        {
            _connections[connectionId] = existing with { ObsConnected = obsConnected };
            return existing.CompanionKey;
        }

        return null;
    }

    public string? Unregister(string connectionId)
    {
        return _connections.TryRemove(connectionId, out var removed)
            ? removed.CompanionKey
            : null;
    }

    public CompanionSnapshot GetStatus(string companionKey)
    {
        var normalized = companionKey.Trim();
        var matching = _connections.Values
            .Where(c => string.Equals(c.CompanionKey, normalized, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return new CompanionSnapshot(
            normalized,
            matching.Count > 0,
            matching.Any(c => c.ObsConnected),
            matching.Count);
    }
}

public sealed record CompanionSnapshot(
    string CompanionKey,
    bool IsOnline,
    bool ObsConnected,
    int ConnectionCount);
