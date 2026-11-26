
using System.ComponentModel.DataAnnotations;

namespace Polygon.Data;

// Стадия развития проекта.
// В PostgreSQL будем хранить её строкой.
public enum ProjectStage
{
    Idea,
    InProgress,
    Testing,
    Completed,
    OnHold,
    Cancelled
}

// 1. Публичный профиль пользователя.
public class Profile
{
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required, MaxLength(100)]
    public string DisplayName { get; set; } = "";

    [MaxLength(20)]
    public string? SchoolClass { get; set; }

    // Проекты, которыми владеет пользователь.
    public List<Project> OwnedProjects { get; set; } = [];

    // Участие в командах проектов.
    public List<ProjectMember> Memberships { get; set; } = [];
}

// 2. Ученический проект.
public class Project
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid OwnerId { get; set; }
    public Profile Owner { get; set; } = null!;

    [Required, MaxLength(150)]
    public string Title { get; set; } = "";

    [Required]
    public string Description { get; set; } = "";

    public ProjectStage Stage { get; set; }
        = ProjectStage.Idea;

    public string? HelpNeeded { get; set; }

    public DateTime CreatedAt { get; set; }
        = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; }
        = DateTime.UtcNow;

    public DateTime? CompletedAt { get; set; }

    public bool IsHidden { get; set; }

    public List<ProjectMember> Members { get; set; } = [];
    public List<ProjectTask> Tasks { get; set; } = [];
}

// 3. Участник проектной команды.
public class ProjectMember
{
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public Guid ProfileId { get; set; }
    public Profile Profile { get; set; } = null!;

    [Required, MaxLength(50)]
    public string TeamRole { get; set; } = "Member";

    public DateTime JoinedAt { get; set; }
        = DateTime.UtcNow;

    public List<ProjectTask> AssignedTasks { get; set; } = [];
}

// 4. Задача проекта.
public class ProjectTask
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public Guid? AssigneeId { get; set; }
    public Profile? Assignee { get; set; }

    public ProjectMember? AssigneeMembership { get; set; }

    [Required, MaxLength(200)]
    public string Title { get; set; } = "";

    public string? Description { get; set; }

    public DateTime CreatedAt { get; set; }
        = DateTime.UtcNow;

    public DateTime DueAt { get; set; }

    public DateTime? SubmittedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}
