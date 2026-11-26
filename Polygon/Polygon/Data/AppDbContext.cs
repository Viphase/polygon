
using Microsoft.EntityFrameworkCore;

namespace Polygon.Data;

public class AppDbContext(
    DbContextOptions<AppDbContext> options)
    : DbContext(options)
{
    // Таблицы, с которыми будем работать.
    public DbSet<Profile> Profiles => Set<Profile>();

    public DbSet<Project> Projects => Set<Project>();

    public DbSet<ProjectMember> ProjectMembers
        => Set<ProjectMember>();

    public DbSet<ProjectTask> Tasks => Set<ProjectTask>();

    protected override void OnModelCreating(
        ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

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
    }
}
