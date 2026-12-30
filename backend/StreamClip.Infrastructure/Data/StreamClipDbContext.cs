using Microsoft.EntityFrameworkCore;
using StreamClip.Core.Entities;

namespace StreamClip.Infrastructure.Data;

/// <summary>Entity Framework Core database context for StreamClip Hub.</summary>
public class StreamClipDbContext(DbContextOptions<StreamClipDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<StreamChannel> Channels => Set<StreamChannel>();
    public DbSet<StreamSession> Sessions => Set<StreamSession>();
    public DbSet<ClipItem> Clips => Set<ClipItem>();
    public DbSet<ReviewComment> ReviewComments => Set<ReviewComment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<AppUser>(entity =>
        {
            entity.HasIndex(u => u.Email).IsUnique();
            entity.Property(u => u.DisplayName).HasMaxLength(120).IsRequired();
            entity.Property(u => u.Email).HasMaxLength(255).IsRequired();
        });

        modelBuilder.Entity<StreamChannel>(entity =>
        {
            entity.HasIndex(c => c.CompanionKey).IsUnique();
            entity.Property(c => c.ChannelName).HasMaxLength(150).IsRequired();
            entity.HasOne(c => c.Streamer)
                .WithMany(u => u.Channels)
                .HasForeignKey(c => c.StreamerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<StreamSession>(entity =>
        {
            entity.Property(s => s.Title).HasMaxLength(255).IsRequired();
            entity.HasOne(s => s.Channel)
                .WithMany(c => c.Sessions)
                .HasForeignKey(s => s.ChannelId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ClipItem>(entity =>
        {
            entity.Property(c => c.Title).HasMaxLength(255).IsRequired();
            entity.Property(c => c.AiTitle).HasMaxLength(300);
            entity.Property(c => c.AiHookSummary).HasMaxLength(2000);
            entity.Property(c => c.AiCutOffWarning).HasMaxLength(1000);
            entity.Property(c => c.AiStatus).HasMaxLength(40);
            entity.HasOne(c => c.StreamSession)
                .WithMany(s => s.Clips)
                .HasForeignKey(c => c.StreamSessionId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(c => c.AssignedEditor)
                .WithMany()
                .HasForeignKey(c => c.AssignedEditorId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<ReviewComment>(entity =>
        {
            entity.Property(r => r.Body).HasMaxLength(1000).IsRequired();
            entity.HasOne(r => r.ClipItem)
                .WithMany(c => c.Comments)
                .HasForeignKey(r => r.ClipItemId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(r => r.Author)
                .WithMany()
                .HasForeignKey(r => r.AuthorId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
