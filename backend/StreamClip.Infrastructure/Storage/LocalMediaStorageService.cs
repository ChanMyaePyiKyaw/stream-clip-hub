using StreamClip.Core.Interfaces;

namespace StreamClip.Infrastructure.Storage;

/// <summary>
/// Local disk storage implementation for Phase 0 development.
/// Swap with an S3/Cloudflare R2 implementation in production.
/// </summary>
public class LocalMediaStorageService : IMediaStorageService
{
    private readonly string _basePath;

    public LocalMediaStorageService(string basePath)
    {
        _basePath = Path.GetFullPath(basePath);
        Directory.CreateDirectory(_basePath);
    }

    public async Task<string> SaveClipAsync(Stream content, string fileName, CancellationToken cancellationToken = default)
    {
        var ext = Path.GetExtension(fileName);
        if (string.IsNullOrWhiteSpace(ext))
        {
            ext = ".mp4";
        }

        // Always generate a random safe key to prevent path traversal and filename collisions.
        var storageKey = $"{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        var targetPath = ResolveSafePath(storageKey);

        await using var targetStream = File.Create(targetPath);
        await content.CopyToAsync(targetStream, cancellationToken);
        return storageKey;
    }

    public Stream? OpenRead(string storageKey)
    {
        var targetPath = ResolveSafePath(storageKey);
        return File.Exists(targetPath) ? File.OpenRead(targetPath) : null;
    }

    public bool Exists(string storageKey) => File.Exists(ResolveSafePath(storageKey));

    public string? GetLocalFilePath(string storageKey)
    {
        var path = ResolveSafePath(storageKey);
        return File.Exists(path) ? path : null;
    }

    private string ResolveSafePath(string storageKey)
    {
        var safeFileName = Path.GetFileName(storageKey);
        var fullPath = Path.GetFullPath(Path.Combine(_basePath, safeFileName));
        if (!fullPath.StartsWith(_basePath, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Invalid storage key.");
        }

        return fullPath;
    }
}
