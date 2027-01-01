using System.ComponentModel.DataAnnotations;
using Polygon.Data;

namespace Polygon.Services.Projects;

public enum WorkStage { InProgress, Submitted, Completed }

public sealed record TaskInfo(Guid Id, string Title, DateTime DueAt, Guid? AssigneeId, WorkStage Stage,
    TaskPriority Priority = TaskPriority.Normal);

public sealed record AssignedTask(Guid ProjectId, string ProjectTitle, TaskInfo Item, string? TaskSkin = null);

public enum DeadlineStatus { Regular, Soon, Overdue }

public sealed class NewTaskInput
{
    public string Title { get; set; } = "";
    public DateOnly? Deadline { get; set; }
    public Guid? AssigneeId { get; set; }
    public TaskPriority Priority { get; set; } = TaskPriority.Normal;
    public WorkStage Stage { get; set; }

    public ProjectTask Create(IReadOnlyCollection<Guid> members, DateTime now)
    {
        var title = Title?.Trim() ?? "";
        if (title.Length is < 1 or > 200 || !ProjectText.IsAllowed(title))
            throw new ValidationException("Укажите название задачи до 200 символов без ненормативной лексики.");
        if (Deadline is not DateOnly day || day < DateOnly.FromDateTime(now.AddHours(3)))
            throw new ValidationException("Выберите сегодняшний или будущий день для дедлайна (МСК).");

        // Последняя микросекунда выбранного дня по Москве, хранение в UTC.
        var task = new ProjectTask
        {
            Title = title, CreatedAt = now,
            DueAt = day.ToDateTime(new TimeOnly(21, 0), DateTimeKind.Utc).AddTicks(-10)
        };
        TaskRules.SetPriority(task, Priority);
        TaskRules.Assign(task, AssigneeId, members);
        TaskRules.SetStage(task, Stage, now);
        return task;
    }
}

public static class TaskRules
{
    public static IQueryable<AssignedTask> AssignedTo(IQueryable<ProjectTask> tasks, Guid viewer) =>
        tasks.Where(t => t.AssigneeId == viewer && !t.Project.IsHidden &&
                t.Project.Members.Any(m => m.ProfileId == viewer))
            .OrderBy(t => t.CompletedAt != null).ThenBy(t => t.DueAt)
            .ThenByDescending(t => t.Priority).ThenBy(t => t.Id)
            .Select(t => new AssignedTask(t.ProjectId, t.Project.Title,
                new TaskInfo(t.Id, t.Title, t.DueAt, t.AssigneeId,
                    t.CompletedAt != null ? WorkStage.Completed :
                    t.SubmittedAt != null ? WorkStage.Submitted : WorkStage.InProgress, t.Priority), t.Project.TaskSkin));

    public static DeadlineStatus GetDeadlineStatus(TaskInfo item, DateTime now)
    {
        if (item.Stage == WorkStage.Completed) return DeadlineStatus.Regular;
        if (item.DueAt < now) return DeadlineStatus.Overdue;
        return item.DueAt <= now.AddHours(48) ? DeadlineStatus.Soon : DeadlineStatus.Regular;
    }

    public static string PriorityText(TaskPriority priority) => priority switch
    {
        TaskPriority.Low => "Низкий",
        TaskPriority.Normal => "Обычный",
        TaskPriority.High => "Высокий",
        TaskPriority.Critical => "Критический",
        _ => throw new ArgumentOutOfRangeException(nameof(priority))
    };

    public static string StageText(WorkStage stage) => stage switch
    {
        WorkStage.InProgress => "В работе",
        WorkStage.Submitted => "На проверке",
        WorkStage.Completed => "Готово",
        _ => throw new ArgumentOutOfRangeException(nameof(stage))
    };

    public static void SetPriority(ProjectTask task, TaskPriority priority)
    {
        if (!Enum.IsDefined(priority)) throw new ValidationException("Выберите приоритет задачи.");
        task.Priority = priority;
    }

    public static void Assign(ProjectTask task, Guid? person, IReadOnlyCollection<Guid> members)
    {
        if (person is Guid id && !members.Contains(id))
            throw new ValidationException("Выберите исполнителя из участников проекта.");
        task.AssigneeId = person;
    }

    public static void SetStage(ProjectTask task, WorkStage stage, DateTime now)
    {
        if (!Enum.IsDefined(stage)) throw new ValidationException("Выберите стадию задачи.");
        task.SubmittedAt = stage == WorkStage.InProgress ? null : task.SubmittedAt ?? now;
        task.CompletedAt = stage == WorkStage.Completed ? task.CompletedAt ?? now : null;
    }
}
