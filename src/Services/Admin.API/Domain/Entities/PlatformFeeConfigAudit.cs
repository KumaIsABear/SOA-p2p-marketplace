namespace Admin.API.Domain.Entities;

public sealed class PlatformFeeConfigAudit {
    public Guid AuditId { get; set; }
    public int ConfigId { get; set; } = 1;
    public Guid ActorId { get; set; }
    public int FeeBasisPoints { get; set; }
    public long Version { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }

    public PlatformFeeConfig Config { get; set; } = null!;
}