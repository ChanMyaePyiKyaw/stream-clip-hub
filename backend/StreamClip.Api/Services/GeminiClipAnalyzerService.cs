using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StreamClip.Api.Contracts;
using StreamClip.Core.Entities;
using StreamClip.Core.Interfaces;
using StreamClip.Infrastructure.Data;

namespace StreamClip.Api.Services;

/// <summary>
/// Free-tier-friendly Gemini AI analyzer for StreamClip Hub:
/// - Raw clip analysis (catchy Burmese/English title, best trim window, social caption + hashtags, cut-off warning, .srt subtitles)
/// - Edited 9:16 pre-review check (safe-zone, hook strength, audio clarity)
/// - Public YouTube VOD highlight discovery via Gemini multimodal URL support
/// Includes DB caching, multi-model fallback, exponential backoff on 429/503, and Demo fallback when ApiKey is empty.
/// </summary>
public sealed class GeminiClipAnalyzerService(
    HttpClient httpClient,
    StreamClipDbContext db,
    IMediaStorageService storage,
    IConfiguration config,
    ILogger<GeminiClipAnalyzerService> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly Lazy<bool> FfmpegAvailable = new(CheckFfmpegAvailable);

    public bool IsFfmpegAvailable => FfmpegAvailable.Value;

    public AiStatusDto GetStatus()
    {
        var hasKey = !string.IsNullOrWhiteSpace(config["Gemini:ApiKey"]);
        var models = ResolveModels();
        return new AiStatusDto(
            GeminiConfigured: hasKey,
            PrimaryModel: models.FirstOrDefault() ?? "gemini-3-flash-preview",
            FallbackModels: models.Skip(1).ToList(),
            EnableDemoFallback: config.GetValue("Gemini:EnableDemoFallback", true),
            FfmpegAvailable: IsFfmpegAvailable,
            StorageMode: storage.StorageMode,
            PresignedUploadEnabled: storage.IsPresignedUploadEnabled);
    }

    public async Task<ClipItem?> AnalyzeRawClipAsync(
        Guid clipId,
        bool force = false,
        CancellationToken ct = default)
    {
        var clip = await db.Clips
            .Include(c => c.StreamSession)
            .ThenInclude(s => s!.Channel)
            .FirstOrDefaultAsync(c => c.Id == clipId, ct);

        if (clip is null)
        {
            return null;
        }

        var apiKey = config["Gemini:ApiKey"]?.Trim();
        var hasApiKey = !string.IsNullOrWhiteSpace(apiKey);

        // Return cached DB result unless forced or upgrading from Demo to live Gemini when key is now configured.
        var canUpgradeDemo = hasApiKey && string.Equals(clip.AiStatus, "Demo", StringComparison.OrdinalIgnoreCase);
        if (!force && !canUpgradeDemo &&
            clip.AiStatus is "Completed" or "Demo" &&
            !string.IsNullOrWhiteSpace(clip.AiTitle))
        {
            return clip;
        }

        var enableDemoFallback = config.GetValue("Gemini:EnableDemoFallback", true);
        if (!hasApiKey)
        {
            if (!enableDemoFallback)
            {
                throw new InvalidOperationException("Gemini:ApiKey is not configured.");
            }

            ApplyDemoRawAnalysis(clip);
            await db.SaveChangesAsync(ct);
            return clip;
        }

        var models = ResolveModels();
        var mediaParts = new List<object>();
        var tempFiles = new List<string>();
        string? uploadedFileName = null;

        try
        {
            var mediaDescription = "Metadata-only clip (video payload unavailable or simulated stub).";
            var (rawPath, rawSizeBytes) = await ResolveReadableLocalPathAsync(
                clip.RawClipPath,
                clip.FileSizeBytes,
                tempFiles,
                ct);

            if (!string.IsNullOrWhiteSpace(rawPath) && File.Exists(rawPath) && rawSizeBytes >= 1024)
            {
                var prepared = await PrepareMediaForRawAnalysisAsync(rawPath, tempFiles, ct);
                if (prepared.Bytes is not null)
                {
                    var (part, fileName) = await BuildGeminiMediaPartAsync(
                        apiKey!,
                        prepared.Bytes,
                        prepared.MimeType,
                        $"clip-{clip.Id:N}{prepared.Extension}",
                        ct);
                    if (part is not null)
                    {
                        mediaParts.Add(part);
                        uploadedFileName = fileName;
                        mediaDescription = $"Attached {prepared.MimeType} ({prepared.Bytes.Length / 1024} KB).";
                    }
                }
            }
            else if (rawSizeBytes > 0 && rawSizeBytes < 1024)
            {
                mediaDescription = $"Simulated clip stub ({rawSizeBytes} bytes) — infer realistic highlight suggestions from title & context.";
            }

            var channelName = clip.StreamSession?.Channel?.ChannelName ?? "Gaming Channel";
            var platform = clip.StreamSession?.Channel?.Platform.ToString() ?? "YouTube";
            var prompt = $$"""
                You are a Myanmar & English short-form gaming/live-stream clip editor AI for StreamClip Hub.
                Analyze this raw stream highlight clip and return structured JSON.

                Clip Context:
                - Channel: {{channelName}} ({{platform}})
                - Raw Title / Mod Note: {{clip.Title}}
                - Trigger Source: {{clip.Source}}
                - Stream Offset Seconds: {{clip.OffsetSeconds}}
                - Post-Trigger Delay Seconds: {{clip.DelaySeconds}}
                - Media Attachment Note: {{mediaDescription}}

                Tasks:
                1. `aiTitle`: Catchy short-form title mixing natural spoken Burmese + English gaming/stream terms (max 90 chars).
                2. `trimStartSeconds` & `trimEndSeconds`: Best tight highlight window in seconds (integer, `trimEndSeconds > trimStartSeconds`, ideally 18-45 seconds long inside a 0-180s buffer).
                3. `socialCaption`: Engaging 1-2 line Myanmar/English caption for TikTok/Reels/Shorts.
                4. `hashtags`: 3 to 5 relevant hashtags (e.g. #MyanmarGaming #MLBB #Highlights).
                5. `cutOffWarning`: If the clip climax or reaction appears cut off at the start/end, provide a short Burmese/English warning; otherwise empty string "".
                6. `subtitlesSrt`: Valid SubRip (.srt) timestamped subtitles (3 to 8 cues, natural spoken Burmese with key English gaming terms, aligned to 00:00:00,000 timestamps starting from 0s of the trimmed clip).
                """;

            mediaParts.Add(new { text = prompt });

            var requestBody = new
            {
                contents = new[]
                {
                    new
                    {
                        role = "user",
                        parts = mediaParts.ToArray()
                    }
                },
                generationConfig = new
                {
                    temperature = 0.5,
                    responseMimeType = "application/json",
                    responseSchema = new
                    {
                        type = "OBJECT",
                        properties = new
                        {
                            aiTitle = new { type = "STRING" },
                            trimStartSeconds = new { type = "INTEGER" },
                            trimEndSeconds = new { type = "INTEGER" },
                            socialCaption = new { type = "STRING" },
                            hashtags = new
                            {
                                type = "ARRAY",
                                items = new { type = "STRING" }
                            },
                            cutOffWarning = new { type = "STRING" },
                            subtitlesSrt = new { type = "STRING" }
                        },
                        required = new[]
                        {
                            "aiTitle",
                            "trimStartSeconds",
                            "trimEndSeconds",
                            "socialCaption",
                            "hashtags",
                            "cutOffWarning",
                            "subtitlesSrt"
                        }
                    }
                }
            };

            var (jsonText, activeModel) = await SendGeminiJsonRequestAsync(apiKey!, models, requestBody, ct);
            var parsed = JsonSerializer.Deserialize<RawAnalysisPayload>(jsonText, JsonOptions)
                ?? throw new InvalidOperationException("Failed to deserialize Gemini raw clip analysis.");

            var trimStart = Math.Max(0, parsed.TrimStartSeconds);
            var trimEnd = Math.Max(trimStart + 5, parsed.TrimEndSeconds);
            var hashtags = parsed.Hashtags is { Count: > 0 }
                ? string.Join(" ", parsed.Hashtags.Select(h => h.StartsWith('#') ? h : $"#{h}"))
                : "#StreamClipHub #GamingMM #Highlights";

            clip.AiTitle = Truncate(parsed.AiTitle, 300);
            clip.AiTrimStartSeconds = trimStart;
            clip.AiTrimEndSeconds = trimEnd;
            clip.AiHookSummary = Truncate($"{parsed.SocialCaption?.Trim()}\n{hashtags}".Trim(), 2000);
            clip.AiCutOffWarning = string.IsNullOrWhiteSpace(parsed.CutOffWarning)
                ? null
                : Truncate(parsed.CutOffWarning.Trim(), 1000);
            clip.AiSubtitlesSrt = NormalizeSrt(parsed.SubtitlesSrt, clip.AiTitle);
            clip.AiStatus = "Completed";
            clip.AiAnalyzedAt = DateTimeOffset.UtcNow;
            clip.UpdatedAt = DateTimeOffset.UtcNow;

            logger.LogInformation("Gemini raw analysis completed for Clip {ClipId} using {Model}.", clip.Id, activeModel);
            await db.SaveChangesAsync(ct);
            return clip;
        }
        catch (Exception ex) when (enableDemoFallback && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Gemini raw analysis failed for Clip {ClipId}; falling back to Demo analysis.", clip.Id);
            ApplyDemoRawAnalysis(clip);
            await db.SaveChangesAsync(ct);
            return clip;
        }
        finally
        {
            CleanupTempFiles(tempFiles);
            if (!string.IsNullOrWhiteSpace(uploadedFileName) && !string.IsNullOrWhiteSpace(apiKey))
            {
                _ = DeleteGeminiFileQuietlyAsync(apiKey, uploadedFileName);
            }
        }
    }

    public async Task<AiReviewCheckDto?> AnalyzeEditedClipAsync(
        Guid clipId,
        bool force = false,
        CancellationToken ct = default)
    {
        var clip = await db.Clips
            .Include(c => c.StreamSession)
            .ThenInclude(s => s!.Channel)
            .FirstOrDefaultAsync(c => c.Id == clipId, ct);

        if (clip is null)
        {
            return null;
        }

        if (!force && !string.IsNullOrWhiteSpace(clip.AiReviewCheckJson))
        {
            var existing = ParseReviewCheck(clip.AiReviewCheckJson);
            if (existing is not null)
            {
                var hasKey = !string.IsNullOrWhiteSpace(config["Gemini:ApiKey"]);
                if (!existing.IsDemoMode || !hasKey)
                {
                    return existing;
                }
            }
        }

        var apiKey = config["Gemini:ApiKey"]?.Trim();
        var enableDemoFallback = config.GetValue("Gemini:EnableDemoFallback", true);

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            if (!enableDemoFallback)
            {
                throw new InvalidOperationException("Gemini:ApiKey is not configured.");
            }

            var demo = BuildDemoReviewCheck(clip);
            clip.AiReviewCheckJson = JsonSerializer.Serialize(demo);
            clip.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return demo;
        }

        var models = ResolveModels();
        var mediaParts = new List<object>();
        var tempFiles = new List<string>();
        string? uploadedFileName = null;

        try
        {
            var mediaNote = "Edited 9:16 file metadata check.";
            var (editedPath, editedSizeBytes) = await ResolveReadableLocalPathAsync(
                clip.EditedClipPath,
                knownFileSizeBytes: 0,
                tempFiles,
                ct);

            if (!string.IsNullOrWhiteSpace(editedPath) && File.Exists(editedPath) && editedSizeBytes >= 1024)
            {
                var prepared = await PrepareMediaForEditedCheckAsync(editedPath, tempFiles, ct);
                if (prepared.Bytes is not null)
                {
                    var (part, fileName) = await BuildGeminiMediaPartAsync(
                        apiKey,
                        prepared.Bytes,
                        prepared.MimeType,
                        $"edited-{clip.Id:N}{prepared.Extension}",
                        ct);
                    if (part is not null)
                    {
                        mediaParts.Add(part);
                        uploadedFileName = fileName;
                        mediaNote = $"Attached compressed edited clip ({prepared.Bytes.Length / 1024} KB).";
                    }
                }
            }
            else if (editedSizeBytes > 0 && editedSizeBytes < 1024)
            {
                mediaNote = $"Simulated edited stub ({editedSizeBytes} bytes) — evaluate based on clip title & workflow checklist.";
            }

            var prompt = $$"""
                You are a short-form 9:16 TikTok / Instagram Reels / YouTube Shorts QA reviewer.
                Perform a pre-review check on this edited vertical clip before the Streamer reviews it.

                Clip Title: {{clip.AiTitle ?? clip.Title}}
                Channel: {{clip.StreamSession?.Channel?.ChannelName ?? "Channel"}}
                Media Note: {{mediaNote}}

                Return JSON evaluating:
                1. `safeZoneStatus`: "Pass" | "Warn" | "Check"
                2. `safeZoneNote`: Short Myanmar/English note on whether subtitles/facecam avoid TikTok/Reels bottom caption & right-side icon overlays.
                3. `hookStrength`: "Strong" | "Moderate" | "NeedsBoost"
                4. `hookNote`: Short Myanmar/English feedback on the opening 0-3s hook.
                5. `audioClarity`: "Clear" | "CheckLevels"
                6. `audioNote`: Short Myanmar/English note on voice vs game SFX balance.
                7. `overallNote`: 1-line summary recommendation for Streamer & Editor.
                """;

            mediaParts.Add(new { text = prompt });

            var requestBody = new
            {
                contents = new[]
                {
                    new
                    {
                        role = "user",
                        parts = mediaParts.ToArray()
                    }
                },
                generationConfig = new
                {
                    temperature = 0.35,
                    responseMimeType = "application/json",
                    responseSchema = new
                    {
                        type = "OBJECT",
                        properties = new
                        {
                            safeZoneStatus = new { type = "STRING" },
                            safeZoneNote = new { type = "STRING" },
                            hookStrength = new { type = "STRING" },
                            hookNote = new { type = "STRING" },
                            audioClarity = new { type = "STRING" },
                            audioNote = new { type = "STRING" },
                            overallNote = new { type = "STRING" }
                        },
                        required = new[]
                        {
                            "safeZoneStatus",
                            "safeZoneNote",
                            "hookStrength",
                            "hookNote",
                            "audioClarity",
                            "audioNote",
                            "overallNote"
                        }
                    }
                }
            };

            var (jsonText, activeModel) = await SendGeminiJsonRequestAsync(apiKey, models, requestBody, ct);
            var parsed = JsonSerializer.Deserialize<EditedCheckPayload>(jsonText, JsonOptions)
                ?? throw new InvalidOperationException("Failed to deserialize Gemini 9:16 pre-check.");

            var dto = new AiReviewCheckDto(
                SafeZoneStatus: NormalizeEnumLabel(parsed.SafeZoneStatus, "Check", "Pass", "Warn", "Check"),
                SafeZoneNote: parsed.SafeZoneNote ?? string.Empty,
                HookStrength: NormalizeEnumLabel(parsed.HookStrength, "Moderate", "Strong", "Moderate", "NeedsBoost"),
                HookNote: parsed.HookNote ?? string.Empty,
                AudioClarity: NormalizeEnumLabel(parsed.AudioClarity, "Clear", "Clear", "CheckLevels"),
                AudioNote: parsed.AudioNote ?? string.Empty,
                OverallNote: parsed.OverallNote ?? string.Empty,
                IsDemoMode: false,
                ModelUsed: activeModel,
                CheckedAt: DateTimeOffset.UtcNow);

            clip.AiReviewCheckJson = JsonSerializer.Serialize(dto);
            clip.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return dto;
        }
        catch (Exception ex) when (enableDemoFallback && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Gemini 9:16 pre-check failed for Clip {ClipId}; falling back to Demo check.", clip.Id);
            var demo = BuildDemoReviewCheck(clip);
            clip.AiReviewCheckJson = JsonSerializer.Serialize(demo);
            clip.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return demo;
        }
        finally
        {
            CleanupTempFiles(tempFiles);
            if (!string.IsNullOrWhiteSpace(uploadedFileName) && !string.IsNullOrWhiteSpace(apiKey))
            {
                _ = DeleteGeminiFileQuietlyAsync(apiKey, uploadedFileName);
            }
        }
    }

    public async Task<AnalyzeVodResponseDto> AnalyzeYoutubeVodAsync(
        AnalyzeVodRequest request,
        CancellationToken ct = default)
    {
        var (canonicalUrl, urlTimestampSeconds) = NormalizeYoutubeUrl(request.YouTubeUrl);
        var apiKey = config["Gemini:ApiKey"]?.Trim();
        var enableDemoFallback = config.GetValue("Gemini:EnableDemoFallback", true);
        var lang = string.Equals(request.Language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "my";

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            if (!enableDemoFallback)
            {
                throw new InvalidOperationException("Gemini:ApiKey is not configured.");
            }

            return BuildDemoVodHighlights(canonicalUrl, lang, fallbackReason: null);
        }

        // Bound scan window + low FPS to stay comfortably under Free Tier 1M context / TPM limits on long gaming VODs.
        int startSec;
        int endSec;
        if (request.StartSeconds.HasValue || request.EndSeconds.HasValue)
        {
            startSec = Math.Max(0, request.StartSeconds ?? 0);
            endSec = Math.Max(startSec + 60, request.EndSeconds ?? (startSec + 1800));
        }
        else if (urlTimestampSeconds is > 0)
        {
            startSec = Math.Max(0, urlTimestampSeconds.Value - 300);
            endSec = urlTimestampSeconds.Value + 1200;
        }
        else
        {
            startSec = 0;
            endSec = 1800;
        }

        var models = ResolveModels();
        var languageInstruction = lang == "en"
            ? "Write titles, reasons, and summary in concise English."
            : "Write titles, reasons, and summary in natural spoken Burmese mixed with clear English gaming/stream terms.";

        var windowLabel = $"{FormatTimestamp(startSec)} - {FormatTimestamp(endSec)}";
        var prompt = $$"""
            Watch this public YouTube gaming/livestream VOD segment ({{windowLabel}}) and identify the top 4 to 6 viral short-form highlight moments (TikTok / Reels / Shorts worthy).
            {{languageInstruction}}

            For each highlight return:
            - `startSeconds`: integer start second in the full VOD (within {{startSec}}..{{endSec}})
            - `endSeconds`: integer end second in the full VOD (20-60s duration)
            - `timestampRange`: formatted "MM:SS - MM:SS" (or "HH:MM:SS - HH:MM:SS" if over 1 hour)
            - `title`: catchy short clip title
            - `reason`: why this moment is exciting, funny, or viral
            - `confidenceLabel`: "High" | "Medium"
            """;

        var responseSchema = new
        {
            type = "OBJECT",
            properties = new
            {
                summary = new { type = "STRING" },
                highlights = new
                {
                    type = "ARRAY",
                    items = new
                    {
                        type = "OBJECT",
                        properties = new
                        {
                            startSeconds = new { type = "INTEGER" },
                            endSeconds = new { type = "INTEGER" },
                            timestampRange = new { type = "STRING" },
                            title = new { type = "STRING" },
                            reason = new { type = "STRING" },
                            confidenceLabel = new { type = "STRING" }
                        },
                        required = new[]
                        {
                            "startSeconds",
                            "endSeconds",
                            "timestampRange",
                            "title",
                            "reason",
                            "confidenceLabel"
                        }
                    }
                }
            },
            required = new[] { "summary", "highlights" }
        };

        object BuildVodRequestBody(bool includeVideoMetadata) => new
        {
            contents = new[]
            {
                new
                {
                    role = "user",
                    parts = new object[]
                    {
                        includeVideoMetadata
                            ? new
                            {
                                file_data = new
                                {
                                    file_uri = canonicalUrl
                                },
                                video_metadata = new
                                {
                                    start_offset = $"{startSec}s",
                                    end_offset = $"{endSec}s",
                                    fps = 0.5
                                }
                            }
                            : new
                            {
                                file_data = new
                                {
                                    file_uri = canonicalUrl
                                }
                            },
                        new { text = prompt }
                    }
                }
            },
            generationConfig = new
            {
                temperature = 0.4,
                mediaResolution = "MEDIA_RESOLUTION_LOW",
                responseMimeType = "application/json",
                responseSchema
            }
        };

        try
        {
            string jsonText;
            string activeModel;
            try
            {
                (jsonText, activeModel) = await SendGeminiJsonRequestAsync(
                    apiKey,
                    models,
                    BuildVodRequestBody(includeVideoMetadata: true),
                    ct,
                    timeoutOverrideSeconds: 95);
            }
            catch (HttpRequestException ex) when (ex.Message.Contains("400", StringComparison.Ordinal))
            {
                logger.LogWarning(ex, "Gemini VOD request with video_metadata returned 400; retrying without video_metadata.");
                (jsonText, activeModel) = await SendGeminiJsonRequestAsync(
                    apiKey,
                    models,
                    BuildVodRequestBody(includeVideoMetadata: false),
                    ct,
                    timeoutOverrideSeconds: 95);
            }

            var parsed = JsonSerializer.Deserialize<VodAnalysisPayload>(jsonText, JsonOptions)
                ?? throw new InvalidOperationException("Failed to deserialize Gemini VOD highlights.");

            var items = (parsed.Highlights ?? [])
                .Select(h =>
                {
                    var start = Math.Max(0, h.StartSeconds);
                    var end = Math.Max(start + 10, h.EndSeconds);
                    var range = string.IsNullOrWhiteSpace(h.TimestampRange)
                        ? $"{FormatTimestamp(start)} - {FormatTimestamp(end)}"
                        : h.TimestampRange.Trim();

                    return new VodHighlightSuggestionDto(
                        start,
                        end,
                        range,
                        string.IsNullOrWhiteSpace(h.Title) ? $"Highlight @ {FormatTimestamp(start)}" : h.Title.Trim(),
                        h.Reason?.Trim() ?? string.Empty,
                        string.IsNullOrWhiteSpace(h.ConfidenceLabel) ? "High" : h.ConfidenceLabel.Trim());
                })
                .Take(8)
                .ToList();

            return new AnalyzeVodResponseDto(
                canonicalUrl,
                IsDemoMode: false,
                ModelUsed: activeModel,
                Summary: parsed.Summary?.Trim() ?? string.Empty,
                Highlights: items);
        }
        catch (Exception ex) when (enableDemoFallback && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Gemini VOD highlight analysis failed for {Url}; returning Demo fallback.", canonicalUrl);
            return BuildDemoVodHighlights(canonicalUrl, lang, fallbackReason: ex.Message);
        }
    }

    public static AiReviewCheckDto? ParseReviewCheck(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<AiReviewCheckDto>(json, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    private List<string> ResolveModels()
    {
        var primary = config["Gemini:Model"] ?? "gemini-3-flash-preview";
        var fallbacks = config.GetSection("Gemini:FallbackModels").Get<string[]>()
            ?? ["gemini-flash-lite-latest", "gemini-3.1-flash-lite"];

        return new[] { primary }
            .Concat(fallbacks)
            .Where(m => !string.IsNullOrWhiteSpace(m))
            .Select(m => m.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task<(string Text, string ActiveModel)> SendGeminiJsonRequestAsync(
        string apiKey,
        List<string> modelsToTry,
        object requestBody,
        CancellationToken ct,
        int? timeoutOverrideSeconds = null)
    {
        var timeoutSeconds = timeoutOverrideSeconds
            ?? Math.Clamp(config.GetValue("Gemini:RequestTimeoutSeconds", 45), 10, 120);
        Exception? lastError = null;

        foreach (var candidateModel in modelsToTry)
        {
            var url = $"https://generativelanguage.googleapis.com/v1beta/models/{candidateModel}:generateContent";

            for (var attempt = 0; attempt < 3; attempt++)
            {
                using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                attemptCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

                try
                {
                    using var req = new HttpRequestMessage(HttpMethod.Post, url);
                    req.Headers.Add("x-goog-api-key", apiKey);
                    req.Content = JsonContent.Create(requestBody);

                    using var resp = await httpClient.SendAsync(req, attemptCts.Token);
                    var bodyText = await resp.Content.ReadAsStringAsync(attemptCts.Token);

                    if (resp.IsSuccessStatusCode)
                    {
                        using var doc = JsonDocument.Parse(bodyText);
                        var text = doc.RootElement
                            .GetProperty("candidates")[0]
                            .GetProperty("content")
                            .GetProperty("parts")[0]
                            .GetProperty("text")
                            .GetString();

                        if (string.IsNullOrWhiteSpace(text))
                        {
                            throw new InvalidOperationException($"Gemini model {candidateModel} returned empty text.");
                        }

                        return (text, candidateModel);
                    }

                    var statusCode = (int)resp.StatusCode;
                    var detail = ExtractGeminiErrorMessage(bodyText);
                    logger.LogWarning("Gemini model {Model} returned {StatusCode}: {Body}", candidateModel, statusCode, bodyText);
                    lastError = new HttpRequestException(
                        string.IsNullOrWhiteSpace(detail)
                            ? $"Gemini API returned {statusCode} ({candidateModel})"
                            : $"Gemini API {statusCode} ({candidateModel}): {detail}");

                    // Exponential backoff for transient 429/503 rate limits before falling back to next model.
                    if (statusCode is 429 or 503 && attempt < 2)
                    {
                        var delayMs = (int)(1500 * Math.Pow(2, attempt));
                        await Task.Delay(delayMs, ct);
                        continue;
                    }

                    if (statusCode is not (400 or 404 or 429 or 500 or 502 or 503 or 504))
                    {
                        throw lastError;
                    }

                    break;
                }
                catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
                {
                    logger.LogWarning(ex, "Gemini model {Model} timed out after {Seconds}s.", candidateModel, timeoutSeconds);
                    lastError = new TimeoutException($"Gemini model {candidateModel} timed out.", ex);
                    break;
                }
                catch (HttpRequestException ex) when (!ReferenceEquals(ex, lastError))
                {
                    logger.LogWarning(ex, "Gemini model {Model} transport error.", candidateModel);
                    lastError = ex;
                    break;
                }
            }
        }

        throw lastError ?? new HttpRequestException("All configured Gemini models failed.");
    }

    private async Task<(string? LocalPath, long FileSizeBytes)> ResolveReadableLocalPathAsync(
        string? storageKey,
        long knownFileSizeBytes,
        List<string> tempFiles,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
        {
            return (null, 0);
        }

        var localPath = storage.GetLocalFilePath(storageKey);
        if (!string.IsNullOrWhiteSpace(localPath) && File.Exists(localPath))
        {
            return (localPath, new FileInfo(localPath).Length);
        }

        var sizeBytes = knownFileSizeBytes > 0
            ? knownFileSizeBytes
            : await storage.GetFileSizeAsync(storageKey, ct) ?? 0;

        if (sizeBytes is > 0 and < 1024)
        {
            return (null, sizeBytes);
        }

        await using var remoteStream = await storage.OpenReadAsync(storageKey, ct);
        if (remoteStream is null)
        {
            return (null, 0);
        }

        var ext = Path.GetExtension(storageKey);
        if (string.IsNullOrWhiteSpace(ext))
        {
            ext = ".mp4";
        }

        var tempPath = Path.Combine(Path.GetTempPath(), $"streamclip-r2-{Guid.NewGuid():N}{ext}");
        tempFiles.Add(tempPath);

        await using (var tempFileStream = File.Create(tempPath))
        {
            await remoteStream.CopyToAsync(tempFileStream, ct);
        }

        return (tempPath, new FileInfo(tempPath).Length);
    }

    private async Task<(byte[]? Bytes, string MimeType, string Extension)> PrepareMediaForRawAnalysisAsync(
        string rawPath,
        List<string> tempFiles,
        CancellationToken ct)
    {
        var maxBytes = config.GetValue("Gemini:MaxInlineBytes", 15 * 1024 * 1024);

        if (IsFfmpegAvailable)
        {
            var audioOut = Path.Combine(Path.GetTempPath(), $"streamclip-audio-{Guid.NewGuid():N}.mp3");
            tempFiles.Add(audioOut);

            var ok = await RunFfmpegAsync(
                $"-y -i \"{rawPath}\" -vn -ac 1 -ar 16000 -b:a 32k -t 180 \"{audioOut}\"",
                ct);
            if (ok && File.Exists(audioOut))
            {
                var audioInfo = new FileInfo(audioOut);
                if (audioInfo.Length > 256 && audioInfo.Length <= maxBytes)
                {
                    return (await File.ReadAllBytesAsync(audioOut, ct), "audio/mpeg", ".mp3");
                }
            }
        }

        var rawInfo = new FileInfo(rawPath);
        if (rawInfo.Length <= maxBytes)
        {
            return (await File.ReadAllBytesAsync(rawPath, ct), GuessVideoMimeType(rawPath), Path.GetExtension(rawPath));
        }

        return (null, "video/mp4", ".mp4");
    }

    private async Task<(byte[]? Bytes, string MimeType, string Extension)> PrepareMediaForEditedCheckAsync(
        string editedPath,
        List<string> tempFiles,
        CancellationToken ct)
    {
        var maxBytes = config.GetValue("Gemini:MaxInlineBytes", 15 * 1024 * 1024);

        if (IsFfmpegAvailable)
        {
            var lowResOut = Path.Combine(Path.GetTempPath(), $"streamclip-check-{Guid.NewGuid():N}.mp4");
            tempFiles.Add(lowResOut);

            var ok = await RunFfmpegAsync(
                $"-y -i \"{editedPath}\" -vf \"scale=360:-2\" -c:v libx264 -preset ultrafast -crf 32 -c:a aac -b:a 48k -t 45 \"{lowResOut}\"",
                ct);
            if (ok && File.Exists(lowResOut))
            {
                var info = new FileInfo(lowResOut);
                if (info.Length > 256 && info.Length <= maxBytes)
                {
                    return (await File.ReadAllBytesAsync(lowResOut, ct), "video/mp4", ".mp4");
                }
            }
        }

        var rawInfo = new FileInfo(editedPath);
        if (rawInfo.Length <= maxBytes)
        {
            return (await File.ReadAllBytesAsync(editedPath, ct), GuessVideoMimeType(editedPath), Path.GetExtension(editedPath));
        }

        return (null, "video/mp4", ".mp4");
    }

    private async Task<(object? Part, string? UploadedFileName)> BuildGeminiMediaPartAsync(
        string apiKey,
        byte[] bytes,
        string mimeType,
        string displayName,
        CancellationToken ct)
    {
        // Stay fast with inline_data for <= 4 MB (e.g. extracted MP3 audio); use Gemini Files API for larger files.
        if (bytes.Length <= 4 * 1024 * 1024)
        {
            var inlinePart = new
            {
                inline_data = new
                {
                    mime_type = mimeType,
                    data = Convert.ToBase64String(bytes)
                }
            };
            return (inlinePart, null);
        }

        var uploadUrl = "https://generativelanguage.googleapis.com/upload/v1beta/files";
        using var startReq = new HttpRequestMessage(HttpMethod.Post, uploadUrl);
        startReq.Headers.Add("x-goog-api-key", apiKey);
        startReq.Headers.Add("X-Goog-Upload-Protocol", "resumable");
        startReq.Headers.Add("X-Goog-Upload-Command", "start");
        startReq.Headers.Add("X-Goog-Upload-Header-Content-Length", bytes.Length.ToString());
        startReq.Headers.Add("X-Goog-Upload-Header-Content-Type", mimeType);
        startReq.Content = JsonContent.Create(new { file = new { display_name = displayName } });

        using var startResp = await httpClient.SendAsync(startReq, ct);
        if (!startResp.IsSuccessStatusCode)
        {
            logger.LogWarning("Gemini Files upload start failed ({Status}).", (int)startResp.StatusCode);
            return (null, null);
        }

        if (!startResp.Headers.TryGetValues("X-Goog-Upload-URL", out var uploadUrls))
        {
            return (null, null);
        }

        var sessionUrl = uploadUrls.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(sessionUrl))
        {
            return (null, null);
        }

        using var uploadReq = new HttpRequestMessage(HttpMethod.Post, sessionUrl);
        uploadReq.Headers.Add("X-Goog-Upload-Command", "upload, finalize");
        uploadReq.Headers.Add("X-Goog-Upload-Offset", "0");
        uploadReq.Content = new ByteArrayContent(bytes);
        uploadReq.Content.Headers.ContentType = new MediaTypeHeaderValue(mimeType);

        using var uploadResp = await httpClient.SendAsync(uploadReq, ct);
        if (!uploadResp.IsSuccessStatusCode)
        {
            logger.LogWarning("Gemini Files upload finalize failed ({Status}).", (int)uploadResp.StatusCode);
            return (null, null);
        }

        var body = await uploadResp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("file", out var fileEl))
        {
            return (null, null);
        }

        var fileName = fileEl.TryGetProperty("name", out var nEl) ? nEl.GetString() : null;
        var fileUri = fileEl.TryGetProperty("uri", out var uEl) ? uEl.GetString() : null;
        var state = fileEl.TryGetProperty("state", out var sEl) ? sEl.GetString() : "ACTIVE";

        if (string.IsNullOrWhiteSpace(fileUri) || string.IsNullOrWhiteSpace(fileName))
        {
            return (null, null);
        }

        // Poll briefly until Gemini finishes processing video/audio file.
        for (var i = 0; i < 10 && !string.Equals(state, "ACTIVE", StringComparison.OrdinalIgnoreCase); i++)
        {
            if (string.Equals(state, "FAILED", StringComparison.OrdinalIgnoreCase))
            {
                return (null, fileName);
            }

            await Task.Delay(1500, ct);
            using var statusReq = new HttpRequestMessage(
                HttpMethod.Get,
                $"https://generativelanguage.googleapis.com/v1beta/{fileName}");
            statusReq.Headers.Add("x-goog-api-key", apiKey);
            using var statusResp = await httpClient.SendAsync(statusReq, ct);
            if (!statusResp.IsSuccessStatusCode)
            {
                break;
            }

            var statusJson = await statusResp.Content.ReadAsStringAsync(ct);
            using var statusDoc = JsonDocument.Parse(statusJson);
            state = statusDoc.RootElement.TryGetProperty("state", out var st) ? st.GetString() : state;
        }

        var part = new
        {
            file_data = new
            {
                mime_type = mimeType,
                file_uri = fileUri
            }
        };
        return (part, fileName);
    }

    private async Task DeleteGeminiFileQuietlyAsync(string apiKey, string fileName)
    {
        try
        {
            using var req = new HttpRequestMessage(
                HttpMethod.Delete,
                $"https://generativelanguage.googleapis.com/v1beta/{fileName}");
            req.Headers.Add("x-goog-api-key", apiKey);
            await httpClient.SendAsync(req);
        }
        catch
        {
            // Ignore cleanup failure; Gemini auto-expires uploaded files after 48h.
        }
    }

    private static void ApplyDemoRawAnalysis(ClipItem clip)
    {
        var baseTitle = string.IsNullOrWhiteSpace(clip.Title) ? "Epic Highlight" : clip.Title.Trim();
        var trimStart = clip.DelaySeconds > 0 ? 35 : 18;
        var trimEnd = clip.DelaySeconds > 0 ? 78 : 54;

        clip.AiTitle = Truncate($"🔥 {baseTitle} — မထင်မှတ်ထားတဲ့ Clutch ခန်း!", 300);
        clip.AiTrimStartSeconds = trimStart;
        clip.AiTrimEndSeconds = trimEnd;
        clip.AiHookSummary =
            $"ဒီအခန်းလေးကို ကြည့်လိုက်ပါဦး 🔥 \"{baseTitle}\" မှာ တကယ်မိုက်တဲ့ Play ဖြစ်သွားတယ်!\n#StreamClipHub #MyanmarGaming #Highlights #ReelsMM";
        clip.AiCutOffWarning = clip.DelaySeconds == 0
            ? "⚠️ Delay 0s ဖြင့် ဖြတ်ထားသဖြင့် အဆုံးပိုင်း Reaction ပြတ်မပြတ် ပြန်စစ်ပါ (10s/15s Delay အကြံပြုပါသည်)။"
            : null;
        clip.AiSubtitlesSrt = $"""
            1
            00:00:00,500 --> 00:00:03,800
            ဟာ ကြည့်စမ်းပါဦး — ဒီနေရာမှာ တကယ် Savage ဖြစ်တော့မယ်!

            2
            00:00:04,000 --> 00:00:08,200
            Wait for the combo... အကုန်လုံး တစ်ခါတည်း ဖြုတ်ချလိုက်ပြီ!

            3
            00:00:08,500 --> 00:00:12,500
            GGWP! ဒီလို Clip မျိုးတွေ ဆက်ကြည့်ချင်ရင် Follow နှိပ်ထားနော် 🔥
            """.Replace("\r\n", "\n");
        clip.AiStatus = "Demo";
        clip.AiAnalyzedAt = DateTimeOffset.UtcNow;
        clip.UpdatedAt = DateTimeOffset.UtcNow;
    }

    private static AiReviewCheckDto BuildDemoReviewCheck(ClipItem clip)
    {
        return new AiReviewCheckDto(
            SafeZoneStatus: "Pass",
            SafeZoneNote: "9:16 Safe-Zone စစ်ဆေးမှု: စာတန်းနှင့် Facecam နေရာများ TikTok/Reels UI ဘောင်အတွင်း အဆင်ပြေပါသည် (Demo Preview)။",
            HookStrength: "Strong",
            HookNote: "ပထမ ၃ စက္ကန့် Hook: \"" + (clip.AiTitle ?? clip.Title) + "\" ခေါင်းစဉ်ဖြင့် ဆွဲဆောင်မှုကောင်းပါသည်။",
            AudioClarity: "Clear",
            AudioNote: "အသံကြည်လင်မှု: ဂိမ်းအသံနှင့် စကားပြောအသံ မျှတမှု စစ်ဆေးပြီးပါပြီ (Demo Preview)။",
            OverallNote: "Demo Pre-Check ပြီးဆုံးပါပြီ — Live Gemini AI စစ်ဆေးရန် Gemini__ApiKey ထည့်သွင်းပါ။",
            IsDemoMode: true,
            ModelUsed: "demo-fallback",
            CheckedAt: DateTimeOffset.UtcNow);
    }

    private static AnalyzeVodResponseDto BuildDemoVodHighlights(
        string youtubeUrl,
        string lang,
        string? fallbackReason)
    {
        var isEn = lang == "en";
        var highlights = new List<VodHighlightSuggestionDto>
        {
            new(
                StartSeconds: 425,
                EndSeconds: 468,
                TimestampRange: "07:05 - 07:48",
                Title: isEn ? "Insane 1v4 Comeback Fight" : "၁ ယောက်တည်း ၄ ယောက်ကို ပြန်ဖြုတ်တဲ့ Comeback ခန်း",
                Reason: isEn
                    ? "High-intensity teamfight turnaround with loud chat & mic reaction."
                    : "အဖွဲ့လိုက် တိုက်ပွဲရှုံးခါနီးမှ ပြန်နိုင်သွားပြီး Chat နဲ့ Mic Reaction အရမ်းကောင်းတဲ့အခန်း",
                ConfidenceLabel: "High"),
            new(
                StartSeconds: 1280,
                EndSeconds: 1318,
                TimestampRange: "21:20 - 21:58",
                Title: isEn ? "Hilarious Misplay & Laugh" : "မထင်မှတ်ဘဲ Fail ဖြစ်ပြီး ရယ်ရတဲ့အခန်း",
                Reason: isEn
                    ? "Funny unexpected fail with great meme subtitle potential for TikTok."
                    : "TikTok / Reels မှာ စာတန်းထိုး Meme လုပ်လို့အရမ်းကောင်းတဲ့ ရယ်စရာအခန်း",
                ConfidenceLabel: "High"),
            new(
                StartSeconds: 2490,
                EndSeconds: 2535,
                TimestampRange: "41:30 - 42:15",
                Title: isEn ? "Final Boss / Base Race Finish" : "နောက်ဆုံး Base Race အနိုင်ယူခန်း",
                Reason: isEn
                    ? "Nail-biting final seconds ending with victory celebration."
                    : "နောက်ဆုံးစက္ကန့်ပိုင်း ရင်ခုန်စရာအနိုင်ပိုင်းခန်း",
                ConfidenceLabel: "Medium")
        };

        string summary;
        if (!string.IsNullOrWhiteSpace(fallbackReason))
        {
            var shortReason = Truncate(fallbackReason, 180);
            summary = isEn
                ? $"Live Gemini returned an error ({shortReason}) — showing Demo fallback. Try scanning a shorter 20–30 min window."
                : $"Live Gemini AI စစ်ဆေးမှု မအောင်မြင်ပါ ({shortReason}) — Demo fallback ပြသထားပါသည်။ မိနစ် ၂၀–၃၀ အပိုင်းလိုက်ခွဲစစ်ကြည့်ပါ။";
        }
        else
        {
            summary = isEn
                ? "Demo VOD scan found 3 highlight moments. Configure Gemini__ApiKey for live multimodal YouTube VOD analysis."
                : "Demo VOD စစ်ဆေးမှုဖြင့် Highlight ၃ ခု တွေ့ရှိပါသည် — တကယ့် YouTube VOD AI စစ်ဆေးရန် Gemini__ApiKey ထည့်သွင်းပါ။";
        }

        return new AnalyzeVodResponseDto(
            youtubeUrl,
            IsDemoMode: true,
            ModelUsed: "demo-fallback",
            Summary: summary,
            Highlights: highlights);
    }

    private static (string CanonicalUrl, int? UrlTimestampSeconds) NormalizeYoutubeUrl(string rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            throw new ArgumentException("YouTube URL is required.");
        }

        var trimmed = rawUrl.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("Please enter a valid http/https YouTube URL.");
        }

        var host = uri.Host.ToLowerInvariant();
        if (!host.EndsWith("youtube.com", StringComparison.Ordinal) &&
            !host.Equals("youtu.be", StringComparison.Ordinal))
        {
            throw new ArgumentException("Only public youtube.com or youtu.be URLs are supported.");
        }

        int? timestampSeconds = null;
        string? videoId = null;

        var queryPairs = uri.Query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries);
        foreach (var pair in queryPairs)
        {
            var kv = pair.Split('=', 2);
            if (kv.Length != 2) continue;
            var key = Uri.UnescapeDataString(kv[0]);
            var val = Uri.UnescapeDataString(kv[1]);
            if (key.Equals("v", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(val))
            {
                videoId = val;
            }
            else if (key.Equals("t", StringComparison.OrdinalIgnoreCase))
            {
                timestampSeconds = ParseYoutubeTimestampSeconds(val);
            }
        }

        if (string.IsNullOrWhiteSpace(videoId))
        {
            var segments = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (host.Equals("youtu.be", StringComparison.Ordinal) && segments.Length >= 1)
            {
                videoId = segments[0];
            }
            else if (segments.Length >= 2 && segments[0] is "live" or "shorts" or "embed")
            {
                videoId = segments[1];
            }
        }

        var canonical = !string.IsNullOrWhiteSpace(videoId)
            ? $"https://www.youtube.com/watch?v={videoId}"
            : uri.ToString();

        return (canonical, timestampSeconds);
    }

    private static int? ParseYoutubeTimestampSeconds(string raw)
    {
        var trimmed = raw.Trim().TrimEnd('s', 'S');
        if (int.TryParse(trimmed, out var plainSeconds) && plainSeconds >= 0)
        {
            return plainSeconds;
        }

        var match = System.Text.RegularExpressions.Regex.Match(
            raw.Trim(),
            @"^(?:(\d+)h)?(?:(\d+)m)?(?:(\d+)s?)?$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!match.Success)
        {
            return null;
        }

        var h = match.Groups[1].Success ? int.Parse(match.Groups[1].Value) : 0;
        var m = match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : 0;
        var s = match.Groups[3].Success ? int.Parse(match.Groups[3].Value) : 0;
        var total = (h * 3600) + (m * 60) + s;
        return total > 0 ? total : null;
    }

    private static string? ExtractGeminiErrorMessage(string bodyText)
    {
        if (string.IsNullOrWhiteSpace(bodyText))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(bodyText);
            if (doc.RootElement.TryGetProperty("error", out var err) &&
                err.TryGetProperty("message", out var msg))
            {
                return msg.GetString();
            }
        }
        catch
        {
            // Ignore non-JSON error bodies.
        }

        return null;
    }

    private static string NormalizeSrt(string? srt, string? fallbackTitle)
    {
        if (!string.IsNullOrWhiteSpace(srt) && srt.Contains("-->", StringComparison.Ordinal))
        {
            return srt.Replace("\r\n", "\n").Trim();
        }

        var text = string.IsNullOrWhiteSpace(fallbackTitle) ? "Stream Highlight" : fallbackTitle.Trim();
        return $"1\n00:00:00,500 --> 00:00:04,500\n{text}";
    }

    private static string NormalizeEnumLabel(string? value, string fallback, params string[] allowed)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        var match = allowed.FirstOrDefault(a => a.Equals(value.Trim(), StringComparison.OrdinalIgnoreCase));
        return match ?? fallback;
    }

    private static string GuessVideoMimeType(string filePath)
    {
        return Path.GetExtension(filePath).ToLowerInvariant() switch
        {
            ".mov" => "video/quicktime",
            ".mkv" => "video/x-matroska",
            ".webm" => "video/webm",
            _ => "video/mp4"
        };
    }

    private static string FormatTimestamp(int totalSeconds)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, totalSeconds));
        return ts.TotalHours >= 1
            ? ts.ToString(@"hh\:mm\:ss")
            : ts.ToString(@"mm\:ss");
    }

    private static string Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    private static void CleanupTempFiles(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // Ignore temp cleanup failures.
            }
        }
    }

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
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(30));
            await proc.WaitForExitAsync(timeoutCts.Token);
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private sealed record RawAnalysisPayload(
        string? AiTitle,
        int TrimStartSeconds,
        int TrimEndSeconds,
        string? SocialCaption,
        List<string>? Hashtags,
        string? CutOffWarning,
        string? SubtitlesSrt);

    private sealed record EditedCheckPayload(
        string? SafeZoneStatus,
        string? SafeZoneNote,
        string? HookStrength,
        string? HookNote,
        string? AudioClarity,
        string? AudioNote,
        string? OverallNote);

    private sealed record VodAnalysisPayload(
        string? Summary,
        List<VodHighlightItem>? Highlights);

    private sealed record VodHighlightItem(
        int StartSeconds,
        int EndSeconds,
        string? TimestampRange,
        string? Title,
        string? Reason,
        string? ConfidenceLabel);
}
