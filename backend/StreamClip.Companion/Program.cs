using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Configuration;
using StreamClip.Companion;

var options = LoadOptions(args);
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

Console.WriteLine("==============================================");
Console.WriteLine(" StreamClip Hub — OBS Companion (Phase 1)");
Console.WriteLine("==============================================");
Console.WriteLine($"API URL       : {options.ApiBaseUrl}");
Console.WriteLine($"Companion Key : {options.CompanionKey}");
Console.WriteLine($"OBS WebSocket : {options.ObsWebSocketUrl}");
Console.WriteLine($"Simulate Mode : {(options.SimulateWhenObsOffline ? "ENABLED (fallback if OBS offline)" : "OFF (requires OBS)")}");
Console.WriteLine($"FFmpeg Slicer : {(RecordingSlicer.IsFfmpegAvailable ? "AVAILABLE" : "NOT FOUND on PATH (Replay Buffer / Simulate fallback)")}");
Console.WriteLine($"Default Delay : {options.DefaultDelaySeconds}s  |  Prefer Recording Slice: {options.PreferRecordingSlice}");
Console.WriteLine();

using var http = new HttpClient
{
    BaseAddress = new Uri(options.ApiBaseUrl.TrimEnd('/') + "/"),
    Timeout = TimeSpan.FromMinutes(3)
};

await using var obs = new ObsWebSocketClient(options.ObsWebSocketUrl, options.ObsPassword);

var hubUrl = $"{options.ApiBaseUrl.TrimEnd('/')}/hubs/stream";
await using var hub = new HubConnectionBuilder()
    .WithUrl(hubUrl)
    .WithAutomaticReconnect()
    .Build();

var clipLock = new SemaphoreSlim(1, 1);

obs.ConnectionChanged += async connected =>
{
    Console.WriteLine(connected
        ? "[OBS] Connected to OBS WebSocket."
        : "[OBS] Disconnected from OBS WebSocket.");

    if (hub.State == HubConnectionState.Connected)
    {
        try
        {
            await hub.InvokeAsync("UpdateObsStatus", connected, cts.Token);
        }
        catch
        {
            // Ignore transient status sync error.
        }
    }
};

hub.Reconnecting += error =>
{
    Console.WriteLine($"[SignalR] Reconnecting... ({error?.Message})");
    return Task.CompletedTask;
};

hub.Reconnected += async _ =>
{
    Console.WriteLine("[SignalR] Reconnected. Re-registering companion...");
    await hub.InvokeAsync("RegisterCompanion", options.CompanionKey, obs.IsConnected, cts.Token);
};

hub.On<TriggerClipPayload>("TriggerClip", async payload =>
{
    try
    {
        var delaySeconds = Math.Clamp(payload.DelaySeconds, 0, 60);
        Console.WriteLine();
        Console.WriteLine(
            $"[TriggerClip] Received '{payload.Title}' (ClipId={payload.ClipId}, Source={payload.Source}, Delay={delaySeconds}s)");

        if (delaySeconds > 0)
        {
            Console.WriteLine($"[Zero-Miss] Waiting {delaySeconds}s post-trigger delay so ending reaction is captured...");
            await Task.Delay(TimeSpan.FromSeconds(delaySeconds), cts.Token);
        }

        await clipLock.WaitAsync(cts.Token);
        try
        {
            string? filePath = null;
            var deleteAfterUpload = false;

            if (obs.IsConnected)
            {
                if (options.PreferRecordingSlice)
                {
                    var recStatus = await obs.GetRecordStatusAsync(cts.Token);
                    if (recStatus is not null && recStatus.OutputActive)
                    {
                        var slicedPath = await RecordingSlicer.TrySliceActiveRecordingAsync(
                            obs,
                            recStatus,
                            payload.ClipId,
                            delaySeconds,
                            payload.PreBufferSeconds > 0 ? payload.PreBufferSeconds : options.DefaultPreBufferSeconds,
                            payload.PostBufferSeconds > 0 ? payload.PostBufferSeconds : options.DefaultPostBufferSeconds,
                            cts.Token);
                        if (!string.IsNullOrWhiteSpace(slicedPath))
                        {
                            filePath = slicedPath;
                            deleteAfterUpload = true;
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(filePath))
                {
                    try
                    {
                        Console.WriteLine("[OBS] Requesting SaveReplayBuffer...");
                        filePath = await obs.SaveReplayBufferAsync(
                            TimeSpan.FromSeconds(Math.Max(5, options.ReplaySaveTimeoutSeconds)),
                            cts.Token);
                        Console.WriteLine($"[OBS] Replay saved: {filePath}");
                    }
                    catch (Exception replayEx)
                    {
                        Console.WriteLine($"[OBS] SaveReplayBuffer failed ({replayEx.Message}). Checking active recording fallback...");
                        var recStatus = await obs.GetRecordStatusAsync(cts.Token);
                        if (recStatus is not null && recStatus.OutputActive)
                        {
                            var slicedPath = await RecordingSlicer.TrySliceActiveRecordingAsync(
                                obs,
                                recStatus,
                                payload.ClipId,
                                delaySeconds,
                                payload.PreBufferSeconds > 0 ? payload.PreBufferSeconds : options.DefaultPreBufferSeconds,
                                payload.PostBufferSeconds > 0 ? payload.PostBufferSeconds : options.DefaultPostBufferSeconds,
                                cts.Token);
                            if (!string.IsNullOrWhiteSpace(slicedPath))
                            {
                                filePath = slicedPath;
                                deleteAfterUpload = true;
                            }
                        }

                        if (string.IsNullOrWhiteSpace(filePath))
                        {
                            if (options.SimulateWhenObsOffline)
                            {
                                Console.WriteLine("[SIM] Replay/Recording unavailable -> creating simulated clip upload...");
                                (filePath, deleteAfterUpload) = await SimulatedClipProvider.CreateClipAsync(
                                    payload.ClipId,
                                    options.SampleVideoPath,
                                    cts.Token);
                            }
                            else
                            {
                                throw;
                            }
                        }
                    }
                }
            }
            else if (options.SimulateWhenObsOffline)
            {
                Console.WriteLine("[SIM] OBS offline -> creating simulated clip upload...");
                (filePath, deleteAfterUpload) = await SimulatedClipProvider.CreateClipAsync(
                    payload.ClipId,
                    options.SampleVideoPath,
                    cts.Token);
            }
            else
            {
                Console.WriteLine("[WARN] OBS is not connected and Simulate mode is OFF. Clip was NOT saved/uploaded.");
                Console.WriteLine("       Start OBS with WebSocket + Replay Buffer, or run with --simulate.");
                return;
            }

            try
            {
                await UploadClipAsync(http, payload.ClipId, filePath, cts.Token);
                Console.WriteLine($"[Upload] Attached raw clip to '{payload.Title}' successfully.");
            }
            finally
            {
                if (deleteAfterUpload && File.Exists(filePath))
                {
                    File.Delete(filePath);
                }
            }
        }
        finally
        {
            clipLock.Release();
        }
    }
    catch (Exception ex) when (!cts.IsCancellationRequested)
    {
        Console.WriteLine($"[ERROR] Failed handling TriggerClip: {ex.Message}");
    }
});

// Connect to OBS in the background and retry every 5s if OBS isn't open yet.
var obsReconnectTask = Task.Run(async () =>
{
    while (!cts.IsCancellationRequested)
    {
        if (!obs.IsConnected)
        {
            await obs.TryConnectAsync(cts.Token);
        }
        await Task.Delay(TimeSpan.FromSeconds(5), cts.Token);
    }
}, cts.Token);

// Connect to SignalR with retry until API is reachable.
while (!cts.IsCancellationRequested)
{
    try
    {
        await hub.StartAsync(cts.Token);
        await hub.InvokeAsync("RegisterCompanion", options.CompanionKey, obs.IsConnected, cts.Token);
        Console.WriteLine("[SignalR] Connected and registered with StreamClip.Api.");
        break;
    }
    catch (Exception ex) when (!cts.IsCancellationRequested)
    {
        Console.WriteLine($"[SignalR] Waiting for API at {hubUrl} ({ex.Message})...");
        await Task.Delay(TimeSpan.FromSeconds(3), cts.Token);
    }
}

Console.WriteLine();
Console.WriteLine("Ready! Commands: [M] Mark Hotkey Highlight  |  [S] Status  |  [Q] Quit");

while (!cts.IsCancellationRequested)
{
    if (!Console.IsInputRedirected && Console.KeyAvailable)
    {
        var key = Console.ReadKey(intercept: true).Key;
        if (key == ConsoleKey.Q)
        {
            cts.Cancel();
            break;
        }
        if (key == ConsoleKey.S)
        {
            Console.WriteLine($"[Status] SignalR={hub.State}, OBS={(obs.IsConnected ? "Connected" : "Offline")}, Simulate={options.SimulateWhenObsOffline}");
        }
        if (key == ConsoleKey.M)
        {
            await TriggerLocalHotkeyMarkAsync(http, options, cts.Token);
        }
    }

    await Task.Delay(150, cts.Token);
}

try
{
    await obsReconnectTask;
}
catch (OperationCanceledException)
{
    // Expected on exit.
}

static async Task UploadClipAsync(HttpClient http, Guid clipId, string filePath, CancellationToken cancellationToken)
{
    // Wait briefly if OBS is still finalizing file locks.
    await WaitForFileReadableAsync(filePath, cancellationToken);

    var fileName = Path.GetFileName(filePath);
    var fileSizeBytes = new FileInfo(filePath).Length;
    var contentType = ResolveVideoContentType(filePath);

    var presignResp = await http.PostAsJsonAsync("api/clips/presign-raw", new
    {
        clipId,
        fileName,
        contentType,
        fileSizeBytes
    }, cancellationToken);

    if (presignResp.IsSuccessStatusCode)
    {
        var presign = await presignResp.Content.ReadFromJsonAsync<PresignedUploadResponse>(cancellationToken: cancellationToken);
        if (presign is { PresignedEnabled: true } &&
            !string.IsNullOrWhiteSpace(presign.UploadUrl) &&
            !string.IsNullOrWhiteSpace(presign.StorageKey))
        {
            Console.WriteLine($"[Upload] Uploading {fileSizeBytes / 1024} KB directly to Cloudflare R2...");
            using var r2Http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            await using var r2Stream = File.OpenRead(filePath);
            using var putContent = new StreamContent(r2Stream);
            putContent.Headers.ContentType = new MediaTypeHeaderValue(
                string.IsNullOrWhiteSpace(presign.ContentType) ? contentType : presign.ContentType);
            putContent.Headers.ContentLength = fileSizeBytes;

            using var putResp = await r2Http.PutAsync(presign.UploadUrl, putContent, cancellationToken);
            if (!putResp.IsSuccessStatusCode)
            {
                var putErr = await putResp.Content.ReadAsStringAsync(cancellationToken);
                throw new InvalidOperationException($"Direct R2 upload failed ({(int)putResp.StatusCode}): {putErr}");
            }

            var completeResp = await http.PostAsJsonAsync("api/clips/complete-raw", new
            {
                clipId,
                storageKey = presign.StorageKey,
                fileName,
                fileSizeBytes
            }, cancellationToken);

            if (!completeResp.IsSuccessStatusCode)
            {
                var completeBody = await completeResp.Content.ReadAsStringAsync(cancellationToken);
                throw new InvalidOperationException($"Complete-raw returned {(int)completeResp.StatusCode}: {completeBody}");
            }

            Console.WriteLine($"[Upload] Direct R2 upload completed ({fileSizeBytes / 1024} KB).");
            return;
        }
    }

    using var form = new MultipartFormDataContent();
    form.Add(new StringContent(clipId.ToString()), "clipId");

    await using var fileStream = File.OpenRead(filePath);
    var streamContent = new StreamContent(fileStream);
    streamContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
    form.Add(streamContent, "file", fileName);

    var response = await http.PostAsync("api/clips/upload-raw", form, cancellationToken);
    if (!response.IsSuccessStatusCode)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        throw new InvalidOperationException($"Upload returned {(int)response.StatusCode}: {body}");
    }
}

static string ResolveVideoContentType(string filePath)
{
    return Path.GetExtension(filePath).ToLowerInvariant() switch
    {
        ".mov" => "video/quicktime",
        ".mkv" => "video/x-matroska",
        ".webm" => "video/webm",
        _ => "video/mp4"
    };
}

static async Task WaitForFileReadableAsync(string path, CancellationToken cancellationToken)
{
    for (var attempt = 0; attempt < 10; attempt++)
    {
        try
        {
            await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (fs.Length > 0)
            {
                return;
            }
        }
        catch (IOException)
        {
            await Task.Delay(250, cancellationToken);
        }
    }
}

static async Task TriggerLocalHotkeyMarkAsync(HttpClient http, CompanionOptions options, CancellationToken cancellationToken)
{
    try
    {
        var response = await http.PostAsJsonAsync("api/clips/mark", new
        {
            companionKey = options.CompanionKey,
            title = $"Hotkey Highlight ({DateTime.Now:HH:mm:ss})",
            source = "Hotkey",
            offsetSeconds = 0,
            delaySeconds = options.DefaultDelaySeconds,
            preBufferSeconds = options.DefaultPreBufferSeconds,
            postBufferSeconds = options.DefaultPostBufferSeconds
        }, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            Console.WriteLine($"[Hotkey] Mark failed ({(int)response.StatusCode}): {body}");
        }
        else
        {
            Console.WriteLine($"[Hotkey] Marked highlight (delay {options.DefaultDelaySeconds}s)! Waiting for TriggerClip...");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[Hotkey] Request error: {ex.Message}");
    }
}

static CompanionOptions LoadOptions(string[] args)
{
    var config = new ConfigurationBuilder()
        .SetBasePath(AppContext.BaseDirectory)
        .AddJsonFile("appsettings.json", optional: true)
        .AddEnvironmentVariables()
        .AddCommandLine(args)
        .Build();

    var section = config.GetSection("Companion");
    var options = new CompanionOptions
    {
        ApiBaseUrl = section["ApiBaseUrl"] ?? "http://localhost:5244",
        CompanionKey = section["CompanionKey"] ?? "demo-obs-key-001",
        ObsWebSocketUrl = section["ObsWebSocketUrl"] ?? "ws://localhost:4455",
        ObsPassword = section["ObsPassword"] ?? string.Empty,
        SimulateWhenObsOffline = bool.TryParse(section["SimulateWhenObsOffline"], out var sim) && sim,
        SampleVideoPath = section["SampleVideoPath"] ?? string.Empty,
        ReplaySaveTimeoutSeconds = int.TryParse(section["ReplaySaveTimeoutSeconds"], out var timeout) ? timeout : 20,
        DefaultDelaySeconds = int.TryParse(section["DefaultDelaySeconds"], out var defDelay) ? defDelay : 10,
        DefaultPreBufferSeconds = int.TryParse(section["DefaultPreBufferSeconds"], out var defPre) ? defPre : 90,
        DefaultPostBufferSeconds = int.TryParse(section["DefaultPostBufferSeconds"], out var defPost) ? defPost : 15,
        PreferRecordingSlice = bool.TryParse(section["PreferRecordingSlice"], out var prefSlice) && prefSlice
    };

    foreach (var arg in args)
    {
        if (arg.Equals("--simulate", StringComparison.OrdinalIgnoreCase))
        {
            options.SimulateWhenObsOffline = true;
        }
        else if (arg.Equals("--prefer-recording-slice", StringComparison.OrdinalIgnoreCase))
        {
            options.PreferRecordingSlice = true;
        }
        else if (arg.StartsWith("--delay=", StringComparison.OrdinalIgnoreCase) &&
                 int.TryParse(arg["--delay=".Length..], out var cliDelay))
        {
            options.DefaultDelaySeconds = Math.Clamp(cliDelay, 0, 60);
        }
        else if (arg.StartsWith("--key=", StringComparison.OrdinalIgnoreCase))
        {
            options.CompanionKey = arg["--key=".Length..];
        }
        else if (arg.StartsWith("--api=", StringComparison.OrdinalIgnoreCase))
        {
            options.ApiBaseUrl = arg["--api=".Length..];
        }
        else if (arg.StartsWith("--obs-url=", StringComparison.OrdinalIgnoreCase))
        {
            options.ObsWebSocketUrl = arg["--obs-url=".Length..];
        }
        else if (arg.StartsWith("--obs-password=", StringComparison.OrdinalIgnoreCase))
        {
            options.ObsPassword = arg["--obs-password=".Length..];
        }
        else if (arg.StartsWith("--sample=", StringComparison.OrdinalIgnoreCase))
        {
            options.SampleVideoPath = arg["--sample=".Length..];
        }
    }

    return options;
}

internal sealed record TriggerClipPayload(
    Guid ClipId,
    Guid SessionId,
    string CompanionKey,
    string Title,
    int OffsetSeconds,
    string Source,
    int DelaySeconds = 0,
    int PreBufferSeconds = 90,
    int PostBufferSeconds = 15);

internal sealed record PresignedUploadResponse(
    bool PresignedEnabled,
    string StorageMode,
    string? UploadUrl,
    string? StorageKey,
    string ContentType);
