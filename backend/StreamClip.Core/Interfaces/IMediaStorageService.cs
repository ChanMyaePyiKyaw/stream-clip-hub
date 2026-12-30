namespace StreamClip.Core.Interfaces;

/// <summary>Abstraction for storing and retrieving raw and edited clip files.</summary>
public interface IMediaStorageService
{
    bool IsPresignedUploadEnabled { get; }
    string StorageMode { get; }

    Task<string> SaveClipAsync(Stream content, string fileName, CancellationToken cancellationToken = default);
    Stream? OpenRead(string storageKey);
    Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default);
    bool Exists(string storageKey);
    Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken = default);
    Task<long?> GetFileSizeAsync(string storageKey, CancellationToken cancellationToken = default);
    string? GetLocalFilePath(string storageKey);
    string GenerateStorageKey(string fileName);
    Task<string?> CreatePresignedUploadUrlAsync(
        string storageKey,
        string contentType,
        TimeSpan? expiresIn = null,
        CancellationToken cancellationToken = default);
    Task<string?> CreatePresignedReadUrlAsync(
        string storageKey,
        TimeSpan? expiresIn = null,
        CancellationToken cancellationToken = default);
}
