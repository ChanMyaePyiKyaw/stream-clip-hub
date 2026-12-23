using StreamClip.Core.Enums;

namespace StreamClip.Core.Entities;

/// <summary>Application user (streamer, editor, moderator, or admin).</summary>
public class AppUser
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string DisplayName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.Streamer;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<StreamChannel> Channels { get; set; } = new List<StreamChannel>();
}
