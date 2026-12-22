#if DEBUG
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

        static byte[] Cover(string file) =>
            File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Data", "Demo", file + ".jpg"));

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
            Cover = Cover("planner"),
            Description = "Удобный сервис для домашних заданий и расписания.",
            Stage = ProjectStage.InProgress,
            HelpId = Guid.NewGuid(), HelpNeeded = "Нужна помощь с тестированием интерфейса.",
            CreatedAt = now.AddDays(-10),
            UpdatedAt = now.AddDays(-3)
        };

        var ecoMap = new Project
        {
            OwnerId = vera.Id,
            Title = "Эко-карта кампуса",
            Cover = Cover("botany"),
            Description = "Интерактивная карта экологических объектов школы.",
            Stage = ProjectStage.Idea,
            HelpId = Guid.NewGuid(), HelpNeeded = "Нужны разработчики и исследователи.",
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

        void AddDemo(string image, string title, string description, Profile owner,
            int hours, ProjectStage stage, string? help = null)
        {
            var created = now.AddHours(-hours);
            var project = new Project
            {
                Title = title, Description = description, Cover = Cover(image),
                OwnerId = owner.Id, HelpId = string.IsNullOrWhiteSpace(help) ? null : Guid.NewGuid(), HelpNeeded = help, Stage = stage,
                CreatedAt = created, UpdatedAt = created,
                CompletedAt = stage == ProjectStage.Completed ? created : null
            };
            project.Members.Add(new ProjectMember { ProfileId = owner.Id, TeamRole = "Owner", JoinedAt = created });
            db.Projects.Add(project);
        }

        AddDemo("cosmos", "Орбита", "Собираем снимки Земли со спутников в интерактивный атлас ночных городов.", maxim, 1, ProjectStage.InProgress, "Ищем разработчика карты");
        AddDemo("ceramics", "Из глины", "Керамика школьной мастерской. Изучаем, как обжиг меняет форму и цвет глазури.", alina, 3, ProjectStage.Completed);
        AddDemo("sport", "После звонка", "Короткий фильм о том, чем живёт школьная баскетбольная команда между матчами.", vera, 4, ProjectStage.InProgress, "Нужен оператор");
        AddDemo("arch", "Тихие места", "Гид по местам кампуса, где удобно заниматься одному или небольшой группой.", alina, 6, ProjectStage.Testing);
        AddDemo("sound", "Частота", "Записываем шумы кампуса и делаем из них музыку. Первый трек посвятили переменам.", maxim, 11, ProjectStage.InProgress);
        AddDemo("trail", "За перевалом", "Маршруты походов с картами, заметками и советами для первой экспедиции.", vera, 16, ProjectStage.Testing, "Ищем тестеров");
        AddDemo("robot", "Робот-гид", "Учимся распознавать голосовые команды в шумных коридорах.", maxim, 20, ProjectStage.InProgress);
        AddDemo("zine", "Поля", "Независимый журнал рассказов, иллюстраций и эссе учеников.", alina, 26, ProjectStage.InProgress, "Приглашаем иллюстраторов");
        AddDemo("waves", "Волна", "Модель движения воды для экспериментов на уроках физики.", vera, 46, ProjectStage.Idea);
        AddDemo("screen", "Киноклуб", "Выбираем фильмы для пятничных показов и собираем рецензии зрителей.", maxim, 72, ProjectStage.InProgress);

        db.Profiles.AddRange(alina, maxim, vera);
        db.Projects.AddRange(planner, ecoMap);
        db.ProjectMembers.AddRange(members);
        db.Tasks.AddRange(tasks);

        await db.SaveChangesAsync();
    }
}
#endif
