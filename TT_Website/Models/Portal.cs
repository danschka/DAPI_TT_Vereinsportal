using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;

namespace TT_Website.Models;

public sealed class NewsPhoto
{
    public string Path { get; set; } = "";
    public string Alt { get; set; } = "";
    public bool Video { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string Thumbnail => Path.StartsWith("/news-media/", StringComparison.Ordinal) ? Path + "/small" : Path;
}

public sealed class NewsAsset
{
    public string Id { get; set; } = "";
    public byte[] Full { get; set; } = [];
    public byte[] Small { get; set; } = [];
    public DateTime Added { get; set; } = DateTime.UtcNow;
}

public enum ReviewState { Pending, Accepted, Rejected, ImportFailed }
public sealed class InstagramImport
{
    public int Id { get; set; }
    public string Account { get; set; } = "";
    public string MediaId { get; set; } = "";
    public string Permalink { get; set; } = "";
    public DateTime Posted { get; set; }
    public ReviewState Status { get; set; }
    public DateTime Created { get; set; } = DateTime.UtcNow;
    public DateTime Changed { get; set; } = DateTime.UtcNow;
    public DateTime? Decided { get; set; }
    public string? Editor { get; set; }
    public string? Reviewer { get; set; }
    public string? Reason { get; set; }
    public int? NewsId { get; set; }
    public string Snapshot { get; set; } = "";
    public int Attempts { get; set; }
    public int Round { get; set; }
    [ConcurrencyCheck] public int Revision { get; set; }
    [NotMapped] public NewsPost Draft
    {
        get => Snapshot == "" ? new NewsPost { IsPublished = false } : JsonSerializer.Deserialize<NewsPost>(Snapshot)!;
        set => Snapshot = JsonSerializer.Serialize(value);
    }
}

public sealed class InstagramConnection
{
    [DatabaseGenerated(DatabaseGeneratedOption.None)] public int Id { get; set; } = 1;
    public string? MetaAppId { get; set; }
    public string? ConfigId { get; set; }
    public string? ProtectedAppSecret { get; set; }
    public string? ExpectedUsername { get; set; }
    public string? BusinessId { get; set; }
    public string? SystemUserId { get; set; }
    public string Account { get; set; } = "";
    public string Username { get; set; } = "";
    public string? Avatar { get; set; }
    public string Token { get; set; } = "";
    public DateTime? Activated { get; set; }
    public DateTime? Connected { get; set; }
    public DateTime? Expires { get; set; }
    public DateTime? Refresh { get; set; }
    public DateTime? LastAttempt { get; set; }
    public DateTime? LastSuccess { get; set; }
    public DateTime? Next { get; set; }
    public string? Error { get; set; }
    public int Failures { get; set; }
    public bool Automatic { get; set; } = true;
    public int Minutes { get; set; } = 120;
    public bool Images { get; set; } = true;
    public bool Albums { get; set; } = true;
    public bool Reels { get; set; } = true;
    public bool Hashtags { get; set; } = true;
    public bool Link { get; set; } = true;
    public int RetentionDays { get; set; } = 90;
    public string? InviteHash { get; set; }
    public string? StateHash { get; set; }
    public DateTime? LinkExpiry { get; set; }
    public DateTime? LeaseUntil { get; set; }
    [ConcurrencyCheck] public int Revision { get; set; }
}

public sealed class NoticeRead
{
    public string Admin { get; set; } = "";
    public string Notice { get; set; } = "";
    public DateTime ReadAt { get; set; } = DateTime.UtcNow;
}

public sealed class MemberMessage
{
    public Guid Id { get; set; }
    public DateTime Received { get; set; }
    public string Payload { get; set; } = "";
    public bool ToClub { get; set; }
    public bool ToMember { get; set; }
    public int Attempts { get; set; }
    public DateTime Next { get; set; }
    public DateTime? Completed { get; set; }
    public string? Problem { get; set; }
    public string Fingerprint { get; set; } = "";
}
