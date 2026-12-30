using System.Text.Json.Serialization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using StreamClip.Api.Hubs;
using StreamClip.Api.Services;
using StreamClip.Core.Interfaces;
using StreamClip.Infrastructure.Data;
using StreamClip.Infrastructure.Storage;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddOpenApi();
builder.Services.AddSignalR();
builder.Services.AddSingleton<CompanionPresenceTracker>();
builder.Services.AddHttpClient<GeminiClipAnalyzerService>();

var rawConnectionString =
    builder.Configuration.GetConnectionString("DefaultConnection")
    ?? builder.Configuration["DATABASE_URL"]
    ?? throw new InvalidOperationException(
        "Configure ConnectionStrings:DefaultConnection or DATABASE_URL.");

var connectionString = NormalizePostgresConnectionString(rawConnectionString);

builder.Services.AddDbContext<StreamClipDbContext>(options =>
    options.UseNpgsql(connectionString));

var r2Options = builder.Configuration.GetSection("R2").Get<R2StorageOptions>() ?? new R2StorageOptions();
if (r2Options.IsConfigured)
{
    builder.Services.AddSingleton<IMediaStorageService>(_ => new R2MediaStorageService(r2Options));
}
else
{
    var localStoragePath =
        builder.Configuration["STORAGE_PATH"]
        ?? builder.Configuration["Storage:LocalPath"]
        ?? Path.Combine(builder.Environment.ContentRootPath, "local-storage");
    builder.Services.AddSingleton<IMediaStorageService>(_ => new LocalMediaStorageService(localStoragePath));
}

var allowedOrigins = ResolveAllowedOrigins(builder.Configuration);

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendPolicy", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

var forwardedHeadersOptions = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
};
forwardedHeadersOptions.KnownIPNetworks.Clear();
forwardedHeadersOptions.KnownProxies.Clear();

var app = builder.Build();

var activeStorage = app.Services.GetRequiredService<IMediaStorageService>();
app.Logger.LogInformation(
    "Media storage initialized: mode={StorageMode}, presignedUploads={PresignedUploads}",
    activeStorage.StorageMode,
    activeStorage.IsPresignedUploadEnabled);

app.UseForwardedHeaders(forwardedHeadersOptions);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

var autoInitDb = builder.Configuration.GetValue("Database:AutoInitialize", true);
var seedDemoData = builder.Configuration.GetValue("Database:SeedDemoData", true);

if (autoInitDb)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<StreamClipDbContext>();
    await db.Database.EnsureCreatedAsync();
    await EnsureClipsSchemaUpgradedAsync(db);

    if (app.Environment.IsDevelopment() || seedDemoData)
    {
        await DevDatabaseSeeder.SeedAsync(db);
    }
}

app.UseCors("FrontendPolicy");
app.UseAuthorization();

app.MapGet("/", () => Results.Ok(new { status = "ok", service = "StreamClip.Api" }));
app.MapGet("/api/health", () => Results.Ok(new { status = "ok", service = "StreamClip.Api" }));
app.MapControllers();
app.MapHub<StreamTriggerHub>("/hubs/stream");

app.Run();

static string NormalizePostgresConnectionString(string raw)
{
    var trimmed = raw.Trim();
    if (!trimmed.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
        !trimmed.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
    {
        return trimmed;
    }

    var uri = new Uri(trimmed);
    var userInfo = uri.UserInfo.Split(':', 2);
    var npgsql = new NpgsqlConnectionStringBuilder
    {
        Host = uri.Host,
        Port = uri.Port > 0 ? uri.Port : 5432,
        Database = uri.AbsolutePath.TrimStart('/'),
        Username = userInfo.Length > 0 ? Uri.UnescapeDataString(userInfo[0]) : string.Empty,
        Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : string.Empty,
        SslMode = SslMode.Require
    };

    var query = uri.Query.TrimStart('?');
    if (!string.IsNullOrWhiteSpace(query))
    {
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=', 2);
            if (kv.Length == 2 &&
                kv[0].Equals("sslmode", StringComparison.OrdinalIgnoreCase) &&
                Enum.TryParse<SslMode>(kv[1], ignoreCase: true, out var parsedSsl))
            {
                npgsql.SslMode = parsedSsl;
            }
        }
    }

    return npgsql.ConnectionString;
}

static string[] ResolveAllowedOrigins(IConfiguration configuration)
{
    var origins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    var arrayOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();
    if (arrayOrigins is not null)
    {
        foreach (var origin in arrayOrigins)
        {
            if (!string.IsNullOrWhiteSpace(origin))
            {
                origins.Add(origin.Trim().TrimEnd('/'));
            }
        }
    }

    var csvOrigins = configuration["CORS_ALLOWED_ORIGINS"] ?? configuration["Cors:AllowedOriginsCsv"];
    if (!string.IsNullOrWhiteSpace(csvOrigins))
    {
        foreach (var origin in csvOrigins.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!string.IsNullOrWhiteSpace(origin))
            {
                origins.Add(origin.Trim().TrimEnd('/'));
            }
        }
    }

    if (origins.Count == 0)
    {
        origins.Add("http://localhost:4200");
    }

    return origins.ToArray();
}

static async Task EnsureClipsSchemaUpgradedAsync(StreamClipDbContext db)
{
    if (!db.Database.IsNpgsql())
    {
        return;
    }

    const string sql = """
        ALTER TABLE "Clips" ADD COLUMN IF NOT EXISTS "DelaySeconds" integer NOT NULL DEFAULT 0;
        ALTER TABLE "Clips" ADD COLUMN IF NOT EXISTS "AiTitle" character varying(300);
        ALTER TABLE "Clips" ADD COLUMN IF NOT EXISTS "AiTrimStartSeconds" integer;
        ALTER TABLE "Clips" ADD COLUMN IF NOT EXISTS "AiTrimEndSeconds" integer;
        ALTER TABLE "Clips" ADD COLUMN IF NOT EXISTS "AiHookSummary" character varying(2000);
        ALTER TABLE "Clips" ADD COLUMN IF NOT EXISTS "AiSubtitlesSrt" text;
        ALTER TABLE "Clips" ADD COLUMN IF NOT EXISTS "AiCutOffWarning" character varying(1000);
        ALTER TABLE "Clips" ADD COLUMN IF NOT EXISTS "AiReviewCheckJson" text;
        ALTER TABLE "Clips" ADD COLUMN IF NOT EXISTS "AiStatus" character varying(40);
        ALTER TABLE "Clips" ADD COLUMN IF NOT EXISTS "AiAnalyzedAt" timestamp with time zone;
        """;

    await db.Database.ExecuteSqlRawAsync(sql);
}
