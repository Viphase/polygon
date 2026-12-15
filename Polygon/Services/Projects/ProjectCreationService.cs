
using Microsoft.EntityFrameworkCore;
using Polygon.Data;

namespace Polygon.Services.Projects;

public sealed record ProjectCreationResult(
    bool Succeeded,
    Guid? ProjectId = null,
    string? ErrorMessage = null);

public sealed class ProjectCreationService(
    IDbContextFactory<AppDbContext> dbFactory,
    ILogger<ProjectCreationService> logger)
{
    public async Task<ProjectCreationResult> CreateAsync(
        Guid ownerId,
        CreateProjectInput input)
    {
        // 1. Проверяем данные формы.
        string title = input.Title?.Trim() ?? "";
        string description = input.Description?.Trim() ?? "";
        string? helpNeeded = input.HelpNeeded?.Trim();

        if (title.Length is < 3 or > 150)
        {
            return new(false, ErrorMessage:
                "Название должно содержать от 3 до 150 символов.");
        }

        if (description.Length is < 20 or > 5000)
        {
            return new(false, ErrorMessage:
                "Описание должно содержать от 20 до 5000 символов.");
        }

        if (helpNeeded?.Length > 500)
        {
            return new(false, ErrorMessage:
                "Описание необходимой помощи слишком длинное.");
        }

        if (string.IsNullOrWhiteSpace(helpNeeded))
        {
            helpNeeded = null;
        }

        string? website = input.Website?.Trim();
        if (string.IsNullOrEmpty(website)) website = null;
        if (website is not null && (website.Length > 2048 ||
            !Uri.TryCreate(website, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps))
            return new(false, ErrorMessage: "Укажите полную ссылку с https://.");

        if (!Enum.IsDefined(input.Stage))
            return new(false, ErrorMessage: "Выберите этап проекта.");

        if (input.Cover is { } bytes &&
            (bytes.Length > 2_000_000 || bytes is not [0xff, 0xd8, 0xff, ..]))
            return new(false, ErrorMessage: "Не удалось прочитать обложку.");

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

            DateTime now = DateTime.UtcNow;

            // 3. Создаём новый проект.
            var project = new Project
            {
                Id = Guid.NewGuid(),
                OwnerId = ownerId,
                Title = title,
                Description = description,
                HelpNeeded = helpNeeded,
                Stage = input.Stage,
                CompletedAt = input.Stage == ProjectStage.Completed ? now : null,
                Cover = input.Cover,
                Website = website,
                CreatedAt = now,
                UpdatedAt = now,
                IsHidden = false
            };

            // 4. Добавляем автора в команду.
            project.Members.Add(new ProjectMember
            {
                ProjectId = project.Id,
                ProfileId = ownerId,
                TeamRole = "Owner",
                JoinedAt = now
            });

            // 5. Сохраняем проект и участника вместе.
            db.Projects.Add(project);

            await db.SaveChangesAsync();

            logger.LogInformation(
                "Создан проект {ProjectId} автором {OwnerId}",
                project.Id,
                ownerId);

            return new ProjectCreationResult(
                true,
                project.Id);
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
