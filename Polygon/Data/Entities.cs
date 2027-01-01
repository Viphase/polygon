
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
    public long Experience { get; set; }
    public string? AvatarFrame { get; set; }
    public long Vertices { get; set; }
    public bool SpendingFrozen { get; set; }
    public DateTime RegisteredAt { get; set; } = DateTime.UtcNow;
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required, MaxLength(100)]
    public string DisplayName { get; set; } = "";

    [MaxLength(20)]
    public string? SchoolClass { get; set; }
    public byte[]? Avatar { get; set; }

    // Проекты, которыми владеет пользователь.
    public List<Project> OwnedProjects { get; set; } = [];

    // Участие в командах проектов.
    public List<ProjectMember> Memberships { get; set; } = [];
}

// 2. Ученический проект.
public class Project
{
    public string? CardSkin { get; set; }
    public string? TaskSkin { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid? TeamId { get; set; }
    public Team? Team { get; set; }

    public Guid OwnerId { get; set; }
    public Profile Owner { get; set; } = null!;

    [Required, MaxLength(150)]
    public string Title { get; set; } = "";

    [Required]
    public string Description { get; set; } = "";

    public ProjectStage Stage { get; set; }
        = ProjectStage.Idea;

    public byte[]? Cover { get; set; }
    [MaxLength(2048)]
    public string? Website { get; set; }

    [MaxLength(2048)]
    public string? TrailerUrl { get; set; }

    public string? HelpNeeded { get; set; }
    public Guid? HelpId { get; set; }
    [MaxLength(2048)]
    public string? HelpUrl { get; set; }

    public void SetHelp(string? topic, string? url)
    {
        topic = string.IsNullOrWhiteSpace(topic) ? null : topic.Trim();
        url = topic == null || string.IsNullOrWhiteSpace(url) ? null : url.Trim();
        if (topic != HelpNeeded || url != HelpUrl)
            HelpId = topic == null ? null : Guid.NewGuid();
        HelpNeeded = topic;
        HelpUrl = url;
    }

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
public enum TaskPriority { Low = 0, Normal = 1, High = 2, Critical = 3 }

public class ProjectTask
{
    public TaskPriority Priority { get; set; } = TaskPriority.Normal;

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

    public Guid? SubmittedById { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

// Теги поиска помощников.
public class RecruitmentTag
{
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required, MaxLength(50)]
    public string Label { get; set; } = "";
}

// Связь проектов и тегов.
public class ProjectRecruitmentTag
{
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public Guid TagId { get; set; }
    public RecruitmentTag Tag { get; set; } = null!;
}

// Комментарии к проектам.
public class Feedback
{
    // Отклик сохраняет текст запроса даже после завершения набора.
    public Guid? HelpId { get; set; }
    public string? HelpTopic { get; set; }

    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public Guid AuthorId { get; set; }
    public Profile Author { get; set; } = null!;

    [Required]
    public string Body { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    public bool IsHidden { get; set; }
}

// Напоминания по дедлайнам задач.
public class Reminder
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid TaskId { get; set; }
    public ProjectTask Task { get; set; } = null!;

    public Guid RecipientId { get; set; }
    public Profile Recipient { get; set; } = null!;

    public DateTime ScheduledAt { get; set; }
    public DateTime? SentAt { get; set; }
}

// Виды операций с баллами.
public enum PointEventType
{
    TaskReward,
    CosmeticPurchase,
    ArchivedTaskReward
}

// История начислений и списаний баллов.
public class PointEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ProfileId { get; set; }
    public Profile Profile { get; set; } = null!;

    public Guid? TaskId { get; set; }
    public ProjectTask? Task { get; set; }

    public Guid? ItemId { get; set; }
    public CosmeticItem? Item { get; set; }

    public PointEventType EventType { get; set; }

    public int Delta { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// Виды предметов оформления.
public enum CosmeticType
{
    AvatarFrame,
    NameColor,
    ProjectTheme,
    Badge
}

// Предметы в магазине.
public class CosmeticItem
{
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required, MaxLength(100)]
    public string Name { get; set; } = "";

    public int PricePoints { get; set; }

    public CosmeticType Type { get; set; }

    [Required, MaxLength(200)]
    public string AssetKey { get; set; } = "";
}

// Купленные пользователями предметы.
public class ProfileCosmetic
{
    public Guid ProfileId { get; set; }
    public Profile Profile { get; set; } = null!;

    public Guid ItemId { get; set; }
    public CosmeticItem Item { get; set; } = null!;

    public bool IsEquipped { get; set; }

    public DateTime PurchasedAt { get; set; } = DateTime.UtcNow;
}

// Состояния жалобы.
public enum ReportStatus
{
    Pending,
    InReview,
    Resolved,
    Rejected
}

// Жалобы на проекты и комментарии.
public class Report
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ReporterId { get; set; }
    public Profile Reporter { get; set; } = null!;

    public Guid? ProjectId { get; set; }
    public Project? Project { get; set; }

    public Guid? FeedbackId { get; set; }
    public Feedback? Feedback { get; set; }

    public Guid? ModeratorId { get; set; }
    public Profile? Moderator { get; set; }

    [Required]
    public string Reason { get; set; } = "";

    public ReportStatus Status { get; set; } = ReportStatus.Pending;

    public string? Resolution { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
}

public class ProjectInterest
{
    public Guid ProjectId { get; set; }
    public Guid ProfileId { get; set; }
    public DateTime? SupportedAt { get; set; }
    public bool Supported { get; set; }
    public bool Following { get; set; }
}

public class ProjectUpdate
{
    [MaxLength(120)]
    public string? Headline { get; set; }
    [MaxLength(2048)]
    public string? Link { get; set; }
    public Guid? FeedbackId { get; set; }

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Guid AuthorId { get; set; }
    public Profile Author { get; set; } = null!;
    public string Body { get; set; } = "";
    public ProjectStage Stage { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
