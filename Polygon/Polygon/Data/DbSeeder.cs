using Microsoft.EntityFrameworkCore;

namespace Polygon.Data;

// Creates demonstration records only when the four tables are empty.
public static class DbSeeder
{
    public static async Task SeedAsync(
        IDbContextFactory<AppDbContext> dbFactory)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        // Do not overwrite existing data or insert duplicates on every start.
        if (await db.Profiles.AnyAsync() ||
            await db.Projects.AnyAsync() ||
            await db.ProjectMembers.AnyAsync() ||
            await db.Tasks.AnyAsync())
        {
            return;
        }

        var now = DateTime.UtcNow;

        // 1. Profiles
        var alina = new Profile
        {
            DisplayName = "Алина Смирнова",
            SchoolClass = "10"
        };

        var maxim = new Profile
        {
            DisplayName = "Максим Орлов",
            SchoolClass = "9"
        };

        var vera = new Profile
        {
            DisplayName = "Вера Ким",
            SchoolClass = "11"
        };

        // 2. Projects
        var planner = new Project
        {
            OwnerId = alina.Id,
            Title = "Школьный планировщик",
            Description = "Удобный сервис для домашних заданий и расписания.",
            Stage = ProjectStage.InProgress,
            HelpNeeded = "Нужна помощь с тестированием интерфейса.",
            CreatedAt = now.AddDays(-10),
            UpdatedAt = now.AddDays(-3)
        };

        var ecoMap = new Project
        {
            OwnerId = vera.Id,
            Title = "Эко-карта кампуса",
            Description = "Интерактивная карта экологических объектов школы.",
            Stage = ProjectStage.Idea,
            HelpNeeded = "Нужны разработчики и исследователи.",
            CreatedAt = now.AddDays(-5),
            UpdatedAt = now.AddDays(-5)
        };

        // 3. Project membership (the owner is also a team member)
        var members = new[]
        {
            new ProjectMember { ProjectId = planner.Id, ProfileId = alina.Id,
                TeamRole = "Owner", JoinedAt = now.AddDays(-10) },
            new ProjectMember { ProjectId = planner.Id, ProfileId = maxim.Id,
                TeamRole = "Developer", JoinedAt = now.AddDays(-9) },
            new ProjectMember { ProjectId = planner.Id, ProfileId = vera.Id,
                TeamRole = "Designer", JoinedAt = now.AddDays(-8) },
            new ProjectMember { ProjectId = ecoMap.Id, ProfileId = vera.Id,
                TeamRole = "Owner", JoinedAt = now.AddDays(-5) },
            new ProjectMember { ProjectId = ecoMap.Id, ProfileId = alina.Id,
                TeamRole = "Researcher", JoinedAt = now.AddDays(-4) }
        };

        // 4. Project tasks
        var tasks = new[]
        {
            new ProjectTask
            {
                ProjectId = planner.Id,
                AssigneeId = maxim.Id,
                Title = "Сделать страницу расписания",
                CreatedAt = now.AddDays(-8),
                DueAt = now.AddDays(4)
            },
            new ProjectTask
            {
                ProjectId = planner.Id,
                AssigneeId = vera.Id,
                Title = "Подготовить макет интерфейса",
                CreatedAt = now.AddDays(-8),
                DueAt = now.AddDays(-1)
            },
            new ProjectTask
            {
                ProjectId = planner.Id,
                AssigneeId = alina.Id,
                Title = "Составить список функций",
                CreatedAt = now.AddDays(-8),
                DueAt = now.AddDays(2),
                SubmittedAt = now.AddDays(-2),
                CompletedAt = now.AddDays(-1)
            },
            new ProjectTask
            {
                ProjectId = ecoMap.Id,
                Title = "Собрать идеи для карты",
                CreatedAt = now.AddDays(-2),
                DueAt = now.AddDays(7)
            }
        };

        db.Profiles.AddRange(alina, maxim, vera);
        db.Projects.AddRange(planner, ecoMap);
        db.ProjectMembers.AddRange(members);
        db.Tasks.AddRange(tasks);

        await db.SaveChangesAsync();
    }
}

