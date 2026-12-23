
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Polygon.Data;

namespace Polygon.Services.Projects;

public sealed record ProjectCreationResult(
    bool Succeeded,
    Guid? ProjectId = null,
    string? ErrorMessage = null);

public sealed class ProjectCreationService(
    IDbContextFactory<AppDbContext> dbFactory,
    ILogger<ProjectCreationService> logger, CurrentAccountService account)
{
    private static string? ValidateDetails(CreateProjectInput input)
    {
        string title = input.Title?.Trim() ?? "";

        if (title.Length is < 3 or > 150)
        {
            return "Название должно содержать от 3 до 150 символов.";
        }

        var errors = new List<ValidationResult>();
        if (!Validator.TryValidateObject(input, new ValidationContext(input), errors, validateAllProperties: true))
            return errors[0].ErrorMessage ?? "Проверьте данные проекта.";

        if (input.Cover is { } bytes &&
            (bytes.Length > 2_000_000 || bytes is not [0xff, 0xd8, 0xff, ..]))
            return "Не удалось прочитать обложку.";

        return null;
    }

    public async Task<ProjectCreationResult> EditAsync(Guid id, DateTime version, CreateProjectInput input, bool removeCover)
    {
        if (ValidateDetails(input) is { } problem) return new(false, ErrorMessage: problem);
        var owner = await account.RequireUserIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var title = input.Title.Trim();
        var description = input.Description.Trim();
        var website = ProjectText.Optional(input.Website);
        var trailer = ProjectText.Optional(input.TrailerUrl);
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM projects WHERE id = {id} FOR UPDATE");
        var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == id && p.OwnerId == owner &&
            !p.IsHidden && p.UpdatedAt == version);
        if (project == null)
            return new(false, ErrorMessage: "Проект изменился или недоступен. Откройте его заново перед сохранением.");
        bool changeCover = removeCover || input.Cover != null;
        db.Remember(db.Record(owner, id, ActivityKind.ProjectEdited, id), "project", id,
            ProjectVersion.Capture(project, changeCover), changeCover ? project.Cover : null);
        project.Title = title;
        project.Description = description;
        project.Website = website;
        project.TrailerUrl = trailer;
        if (changeCover) project.Cover = input.Cover;
        project.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new(true, id);
    }

    public async Task<ProjectCreationResult> CreateAsync(
        CreateProjectInput input)
    {
        if (ValidateDetails(input) is { } problem) return new(false, ErrorMessage: problem);
        var title = input.Title.Trim();
        var description = input.Description.Trim();
        var helpNeeded = ProjectText.Optional(input.HelpNeeded);

        if (helpNeeded is null && !string.IsNullOrWhiteSpace(input.HelpUrl))
            return new(false, ErrorMessage: "Добавьте вопрос к ссылке на опрос.");

        if (!Enum.IsDefined(input.Stage))
            return new(false, ErrorMessage: "Выберите этап проекта.");

        var ownerId = await account.RequireUserIdAsync();
        if (ownerId == Guid.Empty)
        {
            return new(false, ErrorMessage:
                "Не удалось определить автора проекта.");
        }

        try
        {
            await using var db =
                await dbFactory.CreateDbContextAsync();

            // 2. Проверяем наличие профиля в polygon_main.
            bool ownerExists = await db.Profiles
                .AsNoTracking()
                .AnyAsync(p => p.Id == ownerId);

            if (!ownerExists)
            {
                return new(false, ErrorMessage:
                    "Профиль ученика не найден. " +
                    "Проверьте регистрацию аккаунта.");
            }

            await using var tx = await db.Database.BeginTransactionAsync();
            List<Guid> members = [ownerId];
            if (input.TeamId is Guid teamId)
            {
                await TeamService.LockAsync(db, teamId);
                members = await db.TeamMembers.Where(m => m.TeamId == teamId && m.Accepted)
                    .Select(m => m.ProfileId).ToListAsync();
                if (!members.Contains(ownerId)) return new(false, ErrorMessage: "Нет доступа к этой команде.");
            }
            DateTime now = DateTime.UtcNow;

            // 3. Создаём новый проект.
            var project = new Project
            {
                Id = Guid.NewGuid(),
                OwnerId = ownerId,
                TeamId = input.TeamId,
                Title = title,
                Description = description,
                HelpNeeded = helpNeeded,
                Stage = input.Stage,
                CompletedAt = input.Stage == ProjectStage.Completed ? now : null,
                Cover = input.Cover,
                Website = ProjectText.Optional(input.Website),
                TrailerUrl = ProjectText.Optional(input.TrailerUrl),
                HelpId = helpNeeded is null ? null : Guid.NewGuid(),
                HelpUrl = ProjectText.Optional(input.HelpUrl),
                CreatedAt = now,
                UpdatedAt = now,
                IsHidden = true
            };

            foreach (var member in members)
            {
                project.Members.Add(new ProjectMember
                {
                    ProfileId = member, TeamRole = member == ownerId ? "Owner" : "Member", JoinedAt = now
                });
            }

            if (input.Tasks.Any(t => t.Stage == WorkStage.Completed) && input.TeamId is Guid team &&
                !await db.Teams.AnyAsync(t => t.Id == team && t.OwnerId == ownerId))
                throw new ValidationException("Только капитан может завершать задачи.");
            foreach (var draft in input.Tasks)
                project.Tasks.Add(draft.Create(members, now));

            // Проект, участники и задачи сохраняются одной транзакцией.
            db.Projects.Add(project);
            db.Record(ownerId, project.Id, ActivityKind.ProjectSubmitted, project.Id);
            foreach (var task in project.Tasks)
                db.Remember(db.Record(ownerId, task.Id, ActivityKind.TaskAdded, project.Id, task.Title), "task", task.Id, true);

            await db.SaveChangesAsync();
            await RewardService.QueueAsync(db, project.Id, project.Id, ownerId, RewardKind.Moderation);
            await db.SaveChangesAsync();
            await tx.CommitAsync();

            logger.LogInformation(
                "Создан проект {ProjectId} автором {OwnerId}",
                project.Id,
                ownerId);

            return new ProjectCreationResult(
                true,
                project.Id);
        }
        catch (ValidationException ex)
        {
            return new(false, ErrorMessage: ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Ошибка создания проекта для {OwnerId}",
                ownerId);

            return new(false, ErrorMessage:
                "Не удалось сохранить проект. " +
                "Попробуйте ещё раз.");
        }
    }
}
