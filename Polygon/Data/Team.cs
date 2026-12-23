using System.ComponentModel.DataAnnotations;

namespace Polygon.Data;

public class Team
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [MaxLength(60)] public string Name { get; set; } = "";
    public Guid? OwnerId { get; set; }
    public List<TeamMember> Members { get; set; } = [];
}

public class TeamMember
{
    public Guid TeamId { get; set; }
    public Team Team { get; set; } = null!;
    public Guid ProfileId { get; set; }
    public Profile Profile { get; set; } = null!;
    public bool Accepted { get; set; }
}

// Keyed by the deletion event. Consumed on successful restoration.
public sealed class TeamRecovery
{
    public Guid Id { get; set; }
    public Guid[] Members { get; set; } = [];
    public Guid[] Invitations { get; set; } = [];
    public Guid[] Projects { get; set; } = [];
}
