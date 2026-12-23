namespace Polygon.Data;

// Each context stores its own events in the same transaction as the change.
public class AdminEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? ActorId { get; set; }
    public Guid TargetId { get; set; }
    public Guid? ProjectId { get; set; }
    public string? Detail { get; set; }
    public string Action { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
