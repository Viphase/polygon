
using Microsoft.EntityFrameworkCore;

namespace Polygon.Data;

public class AppDbContext(
    DbContextOptions<AppDbContext> options)
    : DbContext(options)
{
    public DbSet<RewardClaim> RewardClaims => Set<RewardClaim>();
    public DbSet<RewardEntry> RewardEntries => Set<RewardEntry>();
    internal DbSet<ContentRevision> Revisions => Set<ContentRevision>();
    public DbSet<TeamRecovery> TeamRecoveries => Set<TeamRecovery>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();
    public DbSet<AdminEvent> ContentEvents => Set<AdminEvent>();
    public DbSet<ProjectInterest> Interests => Set<ProjectInterest>();
    public DbSet<ProjectUpdate> Updates => Set<ProjectUpdate>();

    // Таблицы, с которыми будем работать.
    public DbSet<Profile> Profiles => Set<Profile>();

    public DbSet<Project> Projects => Set<Project>();

    public DbSet<ProjectMember> ProjectMembers
        => Set<ProjectMember>();

    public DbSet<ProjectTask> Tasks => Set<ProjectTask>();

    public DbSet<RecruitmentTag> RecruitmentTags
        => Set<RecruitmentTag>();

    public DbSet<ProjectRecruitmentTag> ProjectRecruitmentTags
        => Set<ProjectRecruitmentTag>();

    public DbSet<Feedback> Feedbacks
        => Set<Feedback>();

    public DbSet<Reminder> Reminders
        => Set<Reminder>();

    public DbSet<PointEvent> PointEvents
        => Set<PointEvent>();

    public DbSet<CosmeticItem> CosmeticItems
        => Set<CosmeticItem>();

    public DbSet<ProfileCosmetic> ProfileCosmetics
        => Set<ProfileCosmetic>();

    public DbSet<Report> Reports
        => Set<Report>();


    protected override void OnModelCreating(
        ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<AdminEvent>().HasIndex(e => new { e.CreatedAt, e.Id }).IsDescending(true, false);
        modelBuilder.Entity<Profile>().Property(p => p.RegisteredAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
        modelBuilder.Entity<Profile>().ToTable(t => t.HasCheckConstraint("ck_reward_balance", "experience >= 0 AND vertices >= 0"));
        modelBuilder.Entity<RewardClaim>(e =>
        {
            e.Property(c => c.Kind).HasConversion<string>();
            e.Property(c => c.Status).HasConversion<string>();
            e.HasIndex(c => new { c.Kind, c.SourceId }).IsUnique();
            e.HasIndex(c => c.SourceId).IsUnique().HasFilter("kind IN ('Feedback','Bug','Testing')");
            e.HasIndex(c => new { c.Status, c.CreatedAt });
            e.HasIndex(c => new { c.RecipientId, c.Kind, c.ReviewedAt });
        });
        modelBuilder.Entity<RewardEntry>(e =>
        {
            e.Property(r => r.Kind).HasConversion<string>();
            e.HasIndex(r => new { r.ClaimId, r.ProfileId }).IsUnique();
            e.HasIndex(r => new { r.ProfileId, r.ItemCode }).IsUnique();
            e.HasIndex(r => r.ReversesId).IsUnique();
            e.HasIndex(r => new { r.ProfileId, r.CreatedAt });
            e.HasOne<RewardClaim>().WithMany().HasForeignKey(r => r.ClaimId);
        });

        modelBuilder.Entity<ContentRevision>(entity =>
        {
            entity.HasKey(r => r.Position);
            entity.HasIndex(r => r.EventId).IsUnique();
            entity.HasIndex(r => new { r.ProjectId, r.SubjectId, r.Group, r.Position });
            entity.HasOne<AdminEvent>().WithOne().HasForeignKey<ContentRevision>(r => r.EventId);
            entity.HasOne<Project>().WithMany().HasForeignKey(r => r.ProjectId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Profile>().WithMany().HasForeignKey(r => r.ProfileId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Team>(entity =>
        {
            entity.HasOne<Profile>().WithMany().HasForeignKey(t => t.OwnerId).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<TeamMember>(entity =>
        {
            entity.HasKey(m => new { m.TeamId, m.ProfileId });
            entity.HasOne(m => m.Profile).WithMany().HasForeignKey(m => m.ProfileId);
            entity.HasOne(m => m.Team).WithMany(t => t.Members).HasForeignKey(m => m.TeamId);
        });

        modelBuilder.Entity<ProjectInterest>(entity =>
        {
            entity.ToTable("project_interests");
            entity.HasKey(x => new { x.ProjectId, x.ProfileId });
            entity.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId);
            entity.HasOne<Profile>().WithMany().HasForeignKey(x => x.ProfileId);
        });

        modelBuilder.Entity<ProjectUpdate>(entity =>
        {
            entity.ToTable("project_updates");
            entity.HasOne<Feedback>().WithMany().HasForeignKey(x => x.FeedbackId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId);
            entity.HasOne(x => x.Author).WithMany().HasForeignKey(x => x.AuthorId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.Property(x => x.Stage).HasConversion<string>().HasMaxLength(30);
            entity.HasIndex(x => new { x.ProjectId, x.CreatedAt });
        });

        // Таблица profiles
        modelBuilder.Entity<Profile>(entity =>
        {
            entity.ToTable("profiles");
            entity.HasKey(x => x.Id);
        });

        // Таблица projects
        modelBuilder.Entity<Project>(entity =>
        {
            entity.ToTable("projects");
            entity.HasKey(x => x.Id);

            // Enum хранится в базе строкой.
            entity.Property(x => x.Stage)
                .HasConversion<string>()
                .HasMaxLength(30);

            // Один профиль владеет многими проектами.
            entity.HasOne(x => x.Owner)
                .WithMany(x => x.OwnedProjects)
                .HasForeignKey(x => x.OwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => x.CreatedAt);
            entity.HasIndex(x => x.Stage);
        });

        // Таблица project_members
        modelBuilder.Entity<ProjectMember>(entity =>
        {
            entity.ToTable("project_members");

            // Составной первичный ключ.
            entity.HasKey(x => new
            {
                x.ProjectId,
                x.ProfileId
            });

            entity.HasOne(x => x.Project)
                .WithMany(x => x.Members)
                .HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Profile)
                .WithMany(x => x.Memberships)
                .HasForeignKey(x => x.ProfileId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Таблица tasks
        modelBuilder.Entity<ProjectTask>(entity =>
        {
            entity.ToTable("tasks");
            entity.HasKey(x => x.Id);

            entity.HasOne(x => x.Project)
                .WithMany(x => x.Tasks)
                .HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Assignee)
                .WithMany()
                .HasForeignKey(x => x.AssigneeId)
                .OnDelete(DeleteBehavior.Restrict);

            // Исполнитель должен входить
            // в команду именно этого проекта.
            entity.HasOne(x => x.AssigneeMembership)
                .WithMany(x => x.AssignedTasks)
                .HasForeignKey(x => new
                {
                    x.ProjectId,
                    x.AssigneeId
                })
                .HasPrincipalKey(x => new
                {
                    x.ProjectId,
                    x.ProfileId
                })
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => new
            {
                x.ProjectId,
                x.DueAt
            });

            entity.HasIndex(x => new
            {
                x.AssigneeId,
                x.DueAt
            });

            // Дедлайн не раньше создания задачи.
            entity.ToTable(table =>
                table.HasCheckConstraint(
                    "ck_tasks_due_at",
                    "due_at >= created_at"));
        });

        // 5. recruitment_tags
        modelBuilder.Entity<RecruitmentTag>(entity =>
        {
            entity.ToTable("recruitment_tags");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Label)
                .IsRequired()
                .HasMaxLength(50);

            entity.HasIndex(x => x.Label).IsUnique();
        });

        // 6. project_recruitment_tags
        modelBuilder.Entity<ProjectRecruitmentTag>(entity =>
        {
            entity.ToTable("project_recruitment_tags");

            entity.HasKey(x => new
            {
                x.ProjectId,
                x.TagId
            });

            entity.HasOne(x => x.Project)
                .WithMany()
                .HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Tag)
                .WithMany()
                .HasForeignKey(x => x.TagId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => x.TagId);
        });

        // 7. feedback
        modelBuilder.Entity<Feedback>(entity =>
        {
            entity.ToTable("feedback");

            entity.HasKey(x => x.Id);

            entity.HasOne(x => x.Project)
                .WithMany()
                .HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Author)
                .WithMany()
                .HasForeignKey(x => x.AuthorId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.Property(x => x.IsHidden)
                .HasDefaultValue(false);

            entity.HasIndex(x => new
            {
                x.ProjectId,
                x.CreatedAt
            });
        });

        // 8. reminders
        modelBuilder.Entity<Reminder>(entity =>
        {
            entity.ToTable("reminders");

            entity.HasKey(x => x.Id);

            entity.HasOne(x => x.Task)
                .WithMany()
                .HasForeignKey(x => x.TaskId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Recipient)
                .WithMany()
                .HasForeignKey(x => x.RecipientId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => x.ScheduledAt)
                .HasFilter("sent_at IS NULL");
        });

        // 9. point_events
        modelBuilder.Entity<PointEvent>(entity =>
        {
            entity.ToTable("point_events", table =>
                table.HasCheckConstraint(
                    "ck_point_events_type",
                    "(event_type = 'TaskReward' " +
                    "AND delta > 0 " +
                    "AND task_id IS NOT NULL " +
                    "AND item_id IS NULL) OR " +
                    "(event_type = 'ArchivedTaskReward' " +
                    "AND delta > 0 AND task_id IS NULL AND item_id IS NULL) OR " +
                    "(event_type = 'CosmeticPurchase' " +
                    "AND delta < 0 " +
                    "AND task_id IS NULL " +
                    "AND item_id IS NOT NULL)"
                ));

            entity.HasKey(x => x.Id);

            entity.Property(x => x.EventType)
                .HasConversion<string>()
                .HasMaxLength(30);

            entity.HasOne(x => x.Profile)
                .WithMany()
                .HasForeignKey(x => x.ProfileId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Task)
                .WithMany()
                .HasForeignKey(x => x.TaskId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Item)
                .WithMany()
                .HasForeignKey(x => x.ItemId)
                .OnDelete(DeleteBehavior.Restrict);

            // Одна награда за одну задачу.
            entity.HasIndex(x => x.TaskId).IsUnique();

            entity.HasIndex(x => new
            {
                x.ProfileId,
                x.CreatedAt
            });
        });

        // 10. cosmetic_items
        modelBuilder.Entity<CosmeticItem>(entity =>
        {
            entity.ToTable("cosmetic_items", table =>
                table.HasCheckConstraint(
                    "ck_cosmetic_items_price",
                    "price_points > 0"
                ));

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Type)
                .HasConversion<string>()
                .HasMaxLength(30);
        });

        // 11. profile_cosmetics
        modelBuilder.Entity<ProfileCosmetic>(entity =>
        {
            entity.ToTable("profile_cosmetics");

            entity.HasKey(x => new
            {
                x.ProfileId,
                x.ItemId
            });

            entity.HasOne(x => x.Profile)
                .WithMany()
                .HasForeignKey(x => x.ProfileId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Item)
                .WithMany()
                .HasForeignKey(x => x.ItemId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.Property(x => x.IsEquipped)
                .HasDefaultValue(false);
        });

        // 12. reports
        modelBuilder.Entity<Report>(entity =>
        {
            entity.ToTable("reports", table =>
                table.HasCheckConstraint(
                    "ck_reports_target",
                    "(project_id IS NOT NULL " +
                    "AND feedback_id IS NULL) OR " +
                    "(project_id IS NULL " +
                    "AND feedback_id IS NOT NULL)"
                ));

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Status)
                .HasConversion<string>()
                .HasMaxLength(20);

            entity.HasOne(x => x.Reporter)
                .WithMany()
                .HasForeignKey(x => x.ReporterId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Project)
                .WithMany()
                .HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Feedback)
                .WithMany()
                .HasForeignKey(x => x.FeedbackId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Moderator)
                .WithMany()
                .HasForeignKey(x => x.ModeratorId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => new
            {
                x.Status,
                x.CreatedAt
            });
        });

    }
}
