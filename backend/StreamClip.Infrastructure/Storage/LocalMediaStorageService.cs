using StreamClip.Core.Interfaces;

namespace StreamClip.Infrastructure.Storage;

/// <summary>
/// Local disk storage implementation for local development and Docker fallback.
/// Automatically used when Cloudflare R2 credentials are not configured.
/// </summary>
public class LocalMediaStorageService : IMediaStorageService
{
    private readonly string _basePath;

    public bool IsPresignedUploadEnabled => false;
    public string StorageMode => "local";

    public LocalMediaStorageService(string basePath)
    {
        _basePath = Path.GetFullPath(basePath);
        Directory.CreateDirectory(_basePath);
    }

    public string GenerateStorageKey(string fileName)
    {
        var ext = Path.GetExtension(fileName);
        if (string.IsNullOrWhiteSpace(ext))
        {
            ext = ".mp4";
        }

        // Always generate a random safe key to prevent path traversal and filename collisions.
        return $"{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
    }

    public async Task<string> SaveClipAsync(Stream content, string fileName, CancellationToken cancellationToken = default)
    {
        var storageKey = GenerateStorageKey(fileName);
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

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default)
        => Task.FromResult(OpenRead(storageKey));

    public bool Exists(string storageKey) => File.Exists(ResolveSafePath(storageKey));

    public Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken = default)
        => Task.FromResult(Exists(storageKey));

    public Task<long?> GetFileSizeAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        var path = ResolveSafePath(storageKey);
        return Task.FromResult<long?>(File.Exists(path) ? new FileInfo(path).Length : null);
    }

    public string? GetLocalFilePath(string storageKey)
    {
        var path = ResolveSafePath(storageKey);
        return File.Exists(path) ? path : null;
    }

    public Task<string?> CreatePresignedUploadUrlAsync(
        string storageKey,
        string contentType,
        TimeSpan? expiresIn = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult<string?>(null);

    public Task<string?> CreatePresignedReadUrlAsync(
        string storageKey,
        TimeSpan? expiresIn = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult<string?>(null);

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
