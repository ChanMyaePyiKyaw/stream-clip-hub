namespace StreamClip.Companion;

/// <summary>Provides a temporary test clip when running in simulated mode without OBS Studio.</summary>
public static class SimulatedClipProvider
{
    public static async Task<(string FilePath, bool DeleteAfterUpload)> CreateClipAsync(
        Guid clipId,
        string? configuredSamplePath,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(configuredSamplePath) && File.Exists(configuredSamplePath))
        {
            return (configuredSamplePath, false);
        }

        var tempPath = Path.Combine(Path.GetTempPath(), $"streamclip-sim-{clipId:N}.mp4");

        // Minimal ISO BMFF ftyp header bytes for Phase 1 upload pipeline testing when no sample MP4 is provided.
        byte[] minimalMp4Stub =
        [
            0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70,
            0x6D, 0x70, 0x34, 0x32, 0x00, 0x00, 0x00, 0x00,
            0x6D, 0x70, 0x34, 0x32, 0x69, 0x73, 0x6F, 0x6D
        ];

        await File.WriteAllBytesAsync(tempPath, minimalMp4Stub, cancellationToken);
        return (tempPath, true);
    }
}
