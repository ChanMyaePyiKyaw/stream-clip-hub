namespace StreamClip.Core.Interfaces;

/// <summary>Abstraction for storing and retrieving raw and edited clip files.</summary>
public interface IMediaStorageService
{
    Task<string> SaveClipAsync(Stream content, string fileName, CancellationToken cancellationToken = default);
    Stream? OpenRead(string storageKey);
    bool Exists(string storageKey);
    string? GetLocalFilePath(string storageKey);
}
