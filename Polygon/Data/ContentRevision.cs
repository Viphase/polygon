namespace Polygon.Data;

// Private undo data. Never load Payload or Image when listing journal entries.
internal sealed class ContentRevision
{
    public long Position { get; set; }
    public Guid EventId { get; set; }
    public Guid? ProjectId { get; set; }
    public Guid? ProfileId { get; set; }
    public Guid SubjectId { get; set; }
    public string Group { get; set; } = "";
    public string? Payload { get; set; }
    public byte[]? Image { get; set; }
}
