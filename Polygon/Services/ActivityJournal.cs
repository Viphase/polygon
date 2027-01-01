using Polygon.Data;

namespace Polygon.Services;

internal enum ActivityKind
{
    RevisionUndone, AccountCreated, NameChanged, AvatarChanged, AvatarRemoved, PasswordChanged,
    TeamCreated, TeamDeleted, TeamRestored, InvitationSent, InvitationAccepted, InvitationDeclined,
    ProjectSubmitted, ProjectPublished, ProjectDeclined, ProjectEdited, StageChanged, TrailerChanged,
    TaskAdded, PriorityChanged, AssigneeChanged, TaskStageChanged,
    HelpOpened, HelpChanged, HelpClosed, HelpResponse, CommentAdded,
    PostAdded, PostEdited, PostDeleted, Followed, Unfollowed, Supported, SupportRemoved,
    RewardGranted, RewardRejected, BalanceChanged, Reversal, Freeze, Unfreeze, Purchase, AppearanceChanged
}

internal static class ActivityJournal
{
    // Only metadata goes into the journal. Never copy a deleted post, credential or link.
    public static AdminEvent Record(this AppDbContext db, Guid? actor, Guid target, ActivityKind kind,
        Guid? projectId = null, string? detail = null, Guid? eventId = null) =>
        db.ContentEvents.Add(new AdminEvent
        {
            Id = eventId ?? Guid.NewGuid(), ActorId = actor, TargetId = target, Action = kind.ToString(), ProjectId = projectId, Detail = detail
        }).Entity;

    public static string Caption(string action)
    {
        if (Enum.TryParse<AdminAction>(action, out var admin)) return admin switch
        {
            AdminAction.Block => "Аккаунт заблокирован",
            AdminAction.Unblock => "Аккаунт разблокирован",
            AdminAction.DeleteAccount => "Аккаунт удалён",
            AdminAction.RestoreAccount => "Аккаунт восстановлен",
            AdminAction.HideProject => "Проект скрыт",
            AdminAction.RestoreProject => "Проект восстановлен",
            AdminAction.HideComment => "Комментарий скрыт",
            AdminAction.RestoreComment => "Комментарий восстановлен",
            AdminAction.PurgeAccount => "Аккаунт удалён навсегда",
            AdminAction.PurgeProject => "Проект удалён навсегда",
            AdminAction.PurgeComment => "Комментарий удалён навсегда",
            AdminAction.EditProject => "Администратор изменил проект",
            AdminAction.GrantAdmin => "Назначен администратор",
            _ => action
        };
        return Enum.TryParse<ActivityKind>(action, out var kind) ? kind switch
        {
            ActivityKind.RevisionUndone => "Отменено изменение",
            ActivityKind.AccountCreated => "Регистрация",
            ActivityKind.NameChanged => "Изменено имя",
            ActivityKind.AvatarChanged => "Обновлена фотография",
            ActivityKind.AvatarRemoved => "Удалена фотография",
            ActivityKind.PasswordChanged => "Изменён пароль",
            ActivityKind.TeamCreated => "Создана команда",
            ActivityKind.TeamRestored => "Команда восстановлена",
            ActivityKind.TeamDeleted => "Удалена команда",
            ActivityKind.InvitationSent => "Отправлено приглашение",
            ActivityKind.InvitationAccepted => "Принято приглашение",
            ActivityKind.InvitationDeclined => "Отклонено приглашение",
            ActivityKind.ProjectSubmitted => "Проект отправлен на проверку",
            ActivityKind.ProjectPublished => "Проект опубликован",
            ActivityKind.ProjectDeclined => "Публикация отклонена",
            ActivityKind.ProjectEdited => "Владелец изменил проект",
            ActivityKind.StageChanged => "Изменён этап проекта",
            ActivityKind.TrailerChanged => "Изменён трейлер",
            ActivityKind.TaskAdded => "Добавлена задача",
            ActivityKind.PriorityChanged => "Изменён приоритет задачи",
            ActivityKind.AssigneeChanged => "Изменён исполнитель задачи",
            ActivityKind.TaskStageChanged => "Изменён статус задачи",
            ActivityKind.HelpOpened => "Открыт набор",
            ActivityKind.HelpChanged => "Изменён запрос помощи",
            ActivityKind.HelpClosed => "Набор закрыт",
            ActivityKind.HelpResponse => "Предложена помощь",
            ActivityKind.CommentAdded => "Добавлен отзыв",
            ActivityKind.PostAdded => "Опубликована запись в блоге",
            ActivityKind.PostEdited => "Изменена запись в блоге",
            ActivityKind.PostDeleted => "Удалена запись из блога",
            ActivityKind.Followed => "Подписка на проект",
            ActivityKind.Unfollowed => "Отписка от проекта",
            ActivityKind.Supported => "Проект поддержан",
            ActivityKind.SupportRemoved => "Поддержка снята",
            ActivityKind.Purchase => "Покупка в магазине",
            ActivityKind.AppearanceChanged => "Изменено оформление",
            ActivityKind.RewardGranted => "Начислена награда",
            ActivityKind.RewardRejected => "Заявка на награду отклонена",
            ActivityKind.BalanceChanged => "Изменён баланс",
            ActivityKind.Reversal => "Операция отменена",
            ActivityKind.Freeze => "Расходы заморожены",
            ActivityKind.Unfreeze => "Расходы разморожены",
            _ => action
        } : action;
    }
}
