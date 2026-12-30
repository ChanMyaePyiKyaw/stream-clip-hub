using System.Diagnostics;
using System.Globalization;

namespace StreamClip.Companion;

/// <summary>
/// Slices an exact [Timecode - PreSeconds, Timecode + PostSeconds] window from an active OBS recording via ffmpeg.
/// Gracefully reports availability and skips slicing if ffmpeg is not installed on PATH.
/// </summary>
public static class RecordingSlicer
{
    private static readonly string[] RecordingExtensions = [".mkv", ".mp4", ".mov", ".ts", ".flv"];
    private static readonly Lazy<bool> FfmpegAvailable = new(CheckFfmpegAvailable);

    public static bool IsFfmpegAvailable => FfmpegAvailable.Value;

    public static async Task<string?> TrySliceActiveRecordingAsync(
        ObsWebSocketClient obs,
        ObsRecordStatus recordStatus,
        Guid clipId,
        int delaySeconds,
        int preBufferSeconds,
        int postBufferSeconds,
        CancellationToken cancellationToken)
    {
        if (!recordStatus.OutputActive)
        {
            return null;
        }

        if (!IsFfmpegAvailable)
        {
            Console.WriteLine("[Zero-Miss] ffmpeg not found on PATH; falling back to OBS Replay Buffer.");
            return null;
        }

        var recordDir = await obs.GetRecordDirectoryAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(recordDir) || !Directory.Exists(recordDir))
        {
            Console.WriteLine("[Zero-Miss] Could not resolve OBS record directory; falling back to Replay Buffer.");
            return null;
        }

        var activeFile = Directory
            .EnumerateFiles(recordDir)
            .Where(path => RecordingExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            .Select(path => new FileInfo(path))
            .Where(info => info.Exists && info.Length > 0)
            .OrderByDescending(info => info.LastWriteTimeUtc)
            .FirstOrDefault();

        if (activeFile is null)
        {
            Console.WriteLine("[Zero-Miss] No active OBS recording file found; falling back to Replay Buffer.");
            return null;
        }

        var currentRecSeconds = ResolveSeconds(recordStatus);
        var triggerPoint = Math.Max(0.0, currentRecSeconds - Math.Max(0, delaySeconds));
        var startSec = Math.Max(0.0, triggerPoint - Math.Max(15, preBufferSeconds));
        var endSec = Math.Max(startSec + 10.0, triggerPoint + Math.Max(delaySeconds, postBufferSeconds));
        var durationSec = Math.Clamp(endSec - startSec, 10.0, 240.0);

        var tempOut = Path.Combine(Path.GetTempPath(), $"streamclip-slice-{clipId:N}.mp4");
        var startStr = startSec.ToString("0.###", CultureInfo.InvariantCulture);
        var durStr = durationSec.ToString("0.###", CultureInfo.InvariantCulture);

        Console.WriteLine(
            $"[Zero-Miss] Slicing active OBS recording '{activeFile.Name}' [{startStr}s + {durStr}s] via ffmpeg...");

        // Fast stream copy first; fall back to quick re-encode if container timestamps need normalization.
        var copyArgs = $"-y -ss {startStr} -i \"{activeFile.FullName}\" -t {durStr} -c copy -movflags +faststart \"{tempOut}\"";
        if (await RunFfmpegAsync(copyArgs, cancellationToken) && IsValidOutput(tempOut))
        {
            return tempOut;
        }

        var encodeArgs = $"-y -ss {startStr} -i \"{activeFile.FullName}\" -t {durStr} -c:v libx264 -preset veryfast -crf 23 -c:a aac -movflags +faststart \"{tempOut}\"";
        if (await RunFfmpegAsync(encodeArgs, cancellationToken) && IsValidOutput(tempOut))
        {
            return tempOut;
        }

        if (File.Exists(tempOut))
        {
            try { File.Delete(tempOut); } catch { }
        }

        return null;
    }

    private static double ResolveSeconds(ObsRecordStatus status)
    {
        if (status.OutputDurationMs > 0)
        {
            return status.OutputDurationMs / 1000.0;
        }

        return TimeSpan.TryParse(status.OutputTimecode, CultureInfo.InvariantCulture, out var ts)
            ? ts.TotalSeconds
            : 0.0;
    }

    private static bool IsValidOutput(string path) =>
        File.Exists(path) && new FileInfo(path).Length > 1024;

    private static bool CheckFfmpegAvailable()
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "ffmpeg",
                Arguments = "-version",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (proc is null)
            {
                return false;
            }
            if (!proc.WaitForExit(3000))
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                return false;
            }
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> RunFfmpegAsync(string arguments, CancellationToken ct)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "ffmpeg",
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (proc is null)
            {
                return false;
            }
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(45));
            await proc.WaitForExitAsync(timeoutCts.Token);
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }
}
