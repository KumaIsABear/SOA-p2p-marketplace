namespace Admin.API.Domain.Entities;

public sealed class PlatformFeeConfig {
    public int ConfigId { get; set; } = 1;
    public int FeeBasisPoints { get; set; } = 500;
    public long Version { get; set; } = 1;
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<PlatformFeeConfigAudit> Audits { get; set; } = new List<PlatformFeeConfigAudit>();
}