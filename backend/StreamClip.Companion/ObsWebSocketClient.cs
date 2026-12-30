using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace StreamClip.Companion;

/// <summary>Minimal obs-websocket v5 client supporting authentication and SaveReplayBuffer.</summary>
public sealed class ObsWebSocketClient : IAsyncDisposable
{
    private readonly string _url;
    private readonly string _password;
    private readonly ConcurrentDictionary<string, TaskCompletionSource<JsonElement>> _pendingRequests = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly object _waiterLock = new();

    private ClientWebSocket? _socket;
    private CancellationTokenSource? _loopCts;
    private Task? _receiveTask;
    private TaskCompletionSource<string>? _replaySavedWaiter;
    private volatile bool _isConnected;

    public ObsWebSocketClient(string url, string password)
    {
        _url = url;
        _password = password;
    }

    public bool IsConnected => _isConnected;

    public event Func<bool, Task>? ConnectionChanged;

    public async Task<bool> TryConnectAsync(CancellationToken cancellationToken)
    {
        if (_isConnected)
        {
            return true;
        }

        await DisconnectInternalAsync();

        var socket = new ClientWebSocket();
        try
        {
            await socket.ConnectAsync(new Uri(_url), cancellationToken);

            var hello = await ReceiveJsonAsync(socket, cancellationToken);
            if (!hello.TryGetProperty("op", out var opProp) || opProp.GetInt32() != 0)
            {
                throw new InvalidOperationException("Expected OBS Hello (op=0) message.");
            }

            var helloData = hello.GetProperty("d");
            string? authToken = null;
            if (helloData.TryGetProperty("authentication", out var authSection) &&
                authSection.ValueKind == JsonValueKind.Object)
            {
                if (string.IsNullOrEmpty(_password))
                {
                    throw new InvalidOperationException(
                        "OBS WebSocket requires a password. Set Companion:ObsPassword or pass --obs-password=...");
                }

                var challenge = authSection.GetProperty("challenge").GetString() ?? string.Empty;
                var salt = authSection.GetProperty("salt").GetString() ?? string.Empty;
                authToken = ComputeAuth(_password, salt, challenge);
            }

            var identifyPayload = authToken is null
                ? new Dictionary<string, object> { ["rpcVersion"] = 1 }
                : new Dictionary<string, object> { ["rpcVersion"] = 1, ["authentication"] = authToken };

            var identifyMessage = JsonSerializer.Serialize(new
            {
                op = 1,
                d = identifyPayload
            });
            await SendRawAsync(socket, identifyMessage, cancellationToken);

            var identified = await ReceiveJsonAsync(socket, cancellationToken);
            if (!identified.TryGetProperty("op", out var idOp) || idOp.GetInt32() != 2)
            {
                throw new InvalidOperationException("OBS WebSocket authentication/identification failed.");
            }

            _socket = socket;
            _loopCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _receiveTask = Task.Run(() => ReceiveLoopAsync(socket, _loopCts.Token), CancellationToken.None);
            await SetConnectedAsync(true);
            return true;
        }
        catch
        {
            socket.Dispose();
            await SetConnectedAsync(false);
            return false;
        }
    }

    public async Task<string> SaveReplayBufferAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        var socket = _socket;
        if (!_isConnected || socket is null || socket.State != WebSocketState.Open)
        {
            throw new InvalidOperationException("OBS WebSocket is not connected.");
        }

        var waiter = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_waiterLock)
        {
            _replaySavedWaiter?.TrySetCanceled();
            _replaySavedWaiter = waiter;
        }

        var requestId = Guid.NewGuid().ToString("N");
        var responseTcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingRequests[requestId] = responseTcs;

        try
        {
            var payload = JsonSerializer.Serialize(new
            {
                op = 6,
                d = new
                {
                    requestType = "SaveReplayBuffer",
                    requestId
                }
            });

            await SendRawAsync(socket, payload, cancellationToken);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(timeout);

            var response = await responseTcs.Task.WaitAsync(timeoutCts.Token);
            var status = response.GetProperty("requestStatus");
            var ok = status.GetProperty("result").GetBoolean();
            if (!ok)
            {
                var comment = status.TryGetProperty("comment", out var c) ? c.GetString() : "Unknown OBS error";
                var code = status.TryGetProperty("code", out var cd) ? cd.GetInt32() : -1;
                throw new InvalidOperationException(
                    $"OBS SaveReplayBuffer failed (code {code}: {comment}). Make sure Replay Buffer is enabled & started in OBS.");
            }

            return await waiter.Task.WaitAsync(timeoutCts.Token);
        }
        finally
        {
            _pendingRequests.TryRemove(requestId, out _);
            lock (_waiterLock)
            {
                if (ReferenceEquals(_replaySavedWaiter, waiter))
                {
                    _replaySavedWaiter = null;
                }
            }
        }
    }

    public async Task<ObsRecordStatus?> GetRecordStatusAsync(CancellationToken cancellationToken)
    {
        try
        {
            var response = await SendRequestAsync("GetRecordStatus", TimeSpan.FromSeconds(5), cancellationToken);
            if (!response.TryGetProperty("responseData", out var data))
            {
                return null;
            }

            var active = data.TryGetProperty("outputActive", out var aEl) && aEl.GetBoolean();
            var timecode = data.TryGetProperty("outputTimecode", out var tcEl) ? tcEl.GetString() ?? "00:00:00.000" : "00:00:00.000";
            var durationMs = data.TryGetProperty("outputDuration", out var dEl) && dEl.TryGetInt64(out var ms) ? ms : 0;
            return new ObsRecordStatus(active, timecode, durationMs);
        }
        catch
        {
            return null;
        }
    }

    public async Task<string?> GetRecordDirectoryAsync(CancellationToken cancellationToken)
    {
        try
        {
            var response = await SendRequestAsync("GetRecordDirectory", TimeSpan.FromSeconds(5), cancellationToken);
            if (response.TryGetProperty("responseData", out var data) &&
                data.TryGetProperty("recordDirectory", out var dirEl))
            {
                return dirEl.GetString();
            }
            return null;
        }
        catch
        {
            return null;
        }
    }

    private async Task<JsonElement> SendRequestAsync(
        string requestType,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var socket = _socket;
        if (!_isConnected || socket is null || socket.State != WebSocketState.Open)
        {
            throw new InvalidOperationException("OBS WebSocket is not connected.");
        }

        var requestId = Guid.NewGuid().ToString("N");
        var responseTcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingRequests[requestId] = responseTcs;

        try
        {
            var payload = JsonSerializer.Serialize(new
            {
                op = 6,
                d = new
                {
                    requestType,
                    requestId
                }
            });

            await SendRawAsync(socket, payload, cancellationToken);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(timeout);

            var response = await responseTcs.Task.WaitAsync(timeoutCts.Token);
            var status = response.GetProperty("requestStatus");
            var ok = status.GetProperty("result").GetBoolean();
            if (!ok)
            {
                var comment = status.TryGetProperty("comment", out var c) ? c.GetString() : "Unknown OBS error";
                var code = status.TryGetProperty("code", out var cd) ? cd.GetInt32() : -1;
                throw new InvalidOperationException($"OBS {requestType} failed (code {code}: {comment}).");
            }

            return response;
        }
        finally
        {
            _pendingRequests.TryRemove(requestId, out _);
        }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested && socket.State == WebSocketState.Open)
            {
                var doc = await ReceiveJsonAsync(socket, cancellationToken);
                if (!doc.TryGetProperty("op", out var opProp))
                {
                    continue;
                }

                var op = opProp.GetInt32();
                if (op == 7 && doc.TryGetProperty("d", out var respData))
                {
                    var reqId = respData.GetProperty("requestId").GetString();
                    if (!string.IsNullOrEmpty(reqId) && _pendingRequests.TryRemove(reqId, out var tcs))
                    {
                        tcs.TrySetResult(respData.Clone());
                    }
                }
                else if (op == 5 && doc.TryGetProperty("d", out var eventData))
                {
                    var eventType = eventData.GetProperty("eventType").GetString();
                    if (string.Equals(eventType, "ReplayBufferSaved", StringComparison.Ordinal) &&
                        eventData.TryGetProperty("eventData", out var inner) &&
                        inner.TryGetProperty("savedReplayPath", out var pathProp))
                    {
                        var path = pathProp.GetString();
                        if (!string.IsNullOrWhiteSpace(path))
                        {
                            TaskCompletionSource<string>? waiter;
                            lock (_waiterLock)
                            {
                                waiter = _replaySavedWaiter;
                                _replaySavedWaiter = null;
                            }
                            waiter?.TrySetResult(path);
                        }
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
        catch
        {
            // Connection dropped; reconnect loop will re-establish.
        }
        finally
        {
            FailPendingWaiters();
            await SetConnectedAsync(false);
        }
    }

    private void FailPendingWaiters()
    {
        foreach (var kvp in _pendingRequests)
        {
            if (_pendingRequests.TryRemove(kvp.Key, out var tcs))
            {
                tcs.TrySetException(new InvalidOperationException("OBS WebSocket connection closed."));
            }
        }

        lock (_waiterLock)
        {
            _replaySavedWaiter?.TrySetException(new InvalidOperationException("OBS WebSocket connection closed."));
            _replaySavedWaiter = null;
        }
    }

    private async Task SetConnectedAsync(bool connected)
    {
        if (_isConnected == connected)
        {
            return;
        }

        _isConnected = connected;
        if (ConnectionChanged is not null)
        {
            try
            {
                await ConnectionChanged.Invoke(connected);
            }
            catch
            {
                // Ignore callback exceptions during reconnect.
            }
        }
    }

    private async Task SendRawAsync(ClientWebSocket socket, string json, CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        await _sendLock.WaitAsync(cancellationToken);
        try
        {
            await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private static async Task<JsonElement> ReceiveJsonAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[8192];
        using var ms = new MemoryStream();

        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                throw new WebSocketException("OBS WebSocket closed by server.");
            }

            ms.Write(buffer, 0, result.Count);
            if (result.EndOfMessage)
            {
                break;
            }
        }

        ms.Position = 0;
        using var doc = await JsonDocument.ParseAsync(ms, cancellationToken: cancellationToken);
        return doc.RootElement.Clone();
    }

    private static string ComputeAuth(string password, string salt, string challenge)
    {
        var secretHash = SHA256.HashData(Encoding.UTF8.GetBytes(password + salt));
        var secretBase64 = Convert.ToBase64String(secretHash);
        var authHash = SHA256.HashData(Encoding.UTF8.GetBytes(secretBase64 + challenge));
        return Convert.ToBase64String(authHash);
    }

    private async Task DisconnectInternalAsync()
    {
        _loopCts?.Cancel();
        if (_socket is not null)
        {
            try
            {
                if (_socket.State == WebSocketState.Open)
                {
                    await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", CancellationToken.None);
                }
            }
            catch
            {
                // Ignore close errors.
            }
            _socket.Dispose();
            _socket = null;
        }

        if (_receiveTask is not null)
        {
            try
            {
                await _receiveTask;
            }
            catch
            {
                // Ignore shutdown task errors.
            }
            _receiveTask = null;
        }

        _loopCts?.Dispose();
        _loopCts = null;
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectInternalAsync();
        _sendLock.Dispose();
    }
}

public sealed record ObsRecordStatus(bool OutputActive, string OutputTimecode, long OutputDurationMs);
