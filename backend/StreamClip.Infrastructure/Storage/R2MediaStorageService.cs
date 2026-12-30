using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using StreamClip.Core.Interfaces;

namespace StreamClip.Infrastructure.Storage;

public sealed class R2StorageOptions
{
    public string AccountId { get; set; } = string.Empty;
    public string AccessKeyId { get; set; } = string.Empty;
    public string SecretAccessKey { get; set; } = string.Empty;
    public string BucketName { get; set; } = string.Empty;
    public int PresignedUploadExpiryMinutes { get; set; } = 30;
    public int PresignedReadExpiryMinutes { get; set; } = 60;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(AccountId) &&
        !string.IsNullOrWhiteSpace(AccessKeyId) &&
        !string.IsNullOrWhiteSpace(SecretAccessKey) &&
        !string.IsNullOrWhiteSpace(BucketName);
}

/// <summary>
/// Cloudflare R2 media storage via S3-compatible API and zero-bytes-through-Render pre-signed URLs.
/// </summary>
public sealed class R2MediaStorageService : IMediaStorageService, IDisposable
{
    private readonly IAmazonS3 _s3Client;
    private readonly string _bucketName;
    private readonly TimeSpan _defaultUploadExpiry;
    private readonly TimeSpan _defaultReadExpiry;

    public bool IsPresignedUploadEnabled => true;
    public string StorageMode => "r2";

    public R2MediaStorageService(R2StorageOptions options)
    {
        if (!options.IsConfigured)
        {
            throw new InvalidOperationException("Cloudflare R2 options are incomplete.");
        }

        _bucketName = options.BucketName.Trim();
        _defaultUploadExpiry = TimeSpan.FromMinutes(Math.Clamp(options.PresignedUploadExpiryMinutes, 5, 180));
        _defaultReadExpiry = TimeSpan.FromMinutes(Math.Clamp(options.PresignedReadExpiryMinutes, 5, 360));

        var credentials = new BasicAWSCredentials(
            options.AccessKeyId.Trim(),
            options.SecretAccessKey.Trim());

        var s3Config = new AmazonS3Config
        {
            ServiceURL = $"https://{options.AccountId.Trim()}.r2.cloudflarestorage.com",
            ForcePathStyle = true,
            AuthenticationRegion = "auto",
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED
        };

        _s3Client = new AmazonS3Client(credentials, s3Config);
    }

    public string GenerateStorageKey(string fileName)
    {
        var ext = Path.GetExtension(fileName);
        if (string.IsNullOrWhiteSpace(ext))
        {
            ext = ".mp4";
        }

        return $"{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
    }

    public async Task<string> SaveClipAsync(Stream content, string fileName, CancellationToken cancellationToken = default)
    {
        var storageKey = GenerateStorageKey(fileName);
        var request = new PutObjectRequest
        {
            BucketName = _bucketName,
            Key = storageKey,
            InputStream = content,
            ContentType = GuessContentType(storageKey),
            DisablePayloadSigning = true
        };

        await _s3Client.PutObjectAsync(request, cancellationToken);
        return storageKey;
    }

    public Stream? OpenRead(string storageKey)
        => OpenReadAsync(storageKey).GetAwaiter().GetResult();

    public async Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        var safeKey = NormalizeKey(storageKey);
        try
        {
            var response = await _s3Client.GetObjectAsync(_bucketName, safeKey, cancellationToken);
            return new R2ObjectStream(response);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public bool Exists(string storageKey)
        => ExistsAsync(storageKey).GetAwaiter().GetResult();

    public async Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        return await GetFileSizeAsync(storageKey, cancellationToken) is not null;
    }

    public async Task<long?> GetFileSizeAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        var safeKey = NormalizeKey(storageKey);
        try
        {
            var meta = await _s3Client.GetObjectMetadataAsync(_bucketName, safeKey, cancellationToken);
            return meta.ContentLength;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public string? GetLocalFilePath(string storageKey) => null;

    public async Task<string?> CreatePresignedUploadUrlAsync(
        string storageKey,
        string contentType,
        TimeSpan? expiresIn = null,
        CancellationToken cancellationToken = default)
    {
        var safeKey = NormalizeKey(storageKey);
        var request = new GetPreSignedUrlRequest
        {
            BucketName = _bucketName,
            Key = safeKey,
            Verb = HttpVerb.PUT,
            Expires = DateTime.UtcNow.Add(expiresIn ?? _defaultUploadExpiry),
            ContentType = string.IsNullOrWhiteSpace(contentType) ? GuessContentType(safeKey) : contentType.Trim()
        };

        return await _s3Client.GetPreSignedURLAsync(request);
    }

    public async Task<string?> CreatePresignedReadUrlAsync(
        string storageKey,
        TimeSpan? expiresIn = null,
        CancellationToken cancellationToken = default)
    {
        var safeKey = NormalizeKey(storageKey);
        var request = new GetPreSignedUrlRequest
        {
            BucketName = _bucketName,
            Key = safeKey,
            Verb = HttpVerb.GET,
            Expires = DateTime.UtcNow.Add(expiresIn ?? _defaultReadExpiry)
        };

        return await _s3Client.GetPreSignedURLAsync(request);
    }

    public void Dispose() => _s3Client.Dispose();

    private static string NormalizeKey(string storageKey)
    {
        var safeFileName = Path.GetFileName(storageKey);
        if (string.IsNullOrWhiteSpace(safeFileName) ||
            !string.Equals(safeFileName, storageKey.Trim(), StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Invalid storage key.");
        }

        return safeFileName;
    }

    private static string GuessContentType(string storageKey)
    {
        return Path.GetExtension(storageKey).ToLowerInvariant() switch
        {
            ".mov" => "video/quicktime",
            ".mkv" => "video/x-matroska",
            ".webm" => "video/webm",
            _ => "video/mp4"
        };
    }

    private sealed class R2ObjectStream(GetObjectResponse response) : Stream
    {
        private readonly GetObjectResponse _response = response;
        private readonly Stream _inner = response.ResponseStream;

        public override bool CanRead => _inner.CanRead;
        public override bool CanSeek => _inner.CanSeek;
        public override bool CanWrite => _inner.CanWrite;
        public override long Length => _inner.Length;
        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public override void Flush() => _inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => _inner.ReadAsync(buffer, cancellationToken);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => _inner.ReadAsync(buffer, offset, count, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
        public override void SetLength(long value) => _inner.SetLength(value);
        public override void Write(byte[] buffer, int offset, int count) => _inner.Write(buffer, offset, count);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
                _response.Dispose();
            }
            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await _inner.DisposeAsync();
            _response.Dispose();
            await base.DisposeAsync();
        }
    }
}
