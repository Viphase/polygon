namespace Polygon.Data;

public enum RewardKind
{
    Publication, Update, Completion, Task, Feedback, Bug, Testing,
    Support5, Support10, Support25, Support50, Adjustment, Reversal, Freeze, Unfreeze, Moderation, Purchase
}

public enum RewardStatus { Pending, Granted, Rejected, Reversed }

// One decision per source. A team decision produces one entry per recipient.
public sealed class RewardClaim
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Guid SourceId { get; set; }
    public RewardKind Kind { get; set; }
    public Guid RecipientId { get; set; }
    public Guid? ConfirmedBy { get; set; }
    public RewardStatus Status { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
    public Guid? ReviewerId { get; set; }
    public string? Reason { get; set; }
}

// Historical IDs survive removal of the underlying content.
public sealed class RewardEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string? ItemCode { get; set; }
    public Guid? ClaimId { get; set; }
    public Guid? ReversesId { get; set; }
    public Guid ProfileId { get; set; }
    public Guid? ActorId { get; set; }
    public RewardKind Kind { get; set; }
    public long Experience { get; set; }
    public long Vertices { get; set; }
    public string Reason { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
