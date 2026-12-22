#:project ../Polygon/Polygon.csproj
#:property PublishAot=false
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Polygon.Components.Shared;
using Polygon.Services;
using Polygon.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Polygon.Services.Projects;

static void Check(bool success, string message)
{
    if (!success) throw new InvalidOperationException(message);
}

Check(ProjectText.CountWords("Робот-гид для школы. https://example.org/news 🎨") == 3, "Ссылки и дефисы");
Check(ProjectText.CountWords(" — ...  !  ") == 0, "Пунктуация");

string[] allowed =
[
    "Веб-сервис для учёбы", "Выбери себе команду", "Подстрахуй нас на тестировании",
    "Рассказ про корабль и путешествие", "Вебинар о том, как употреблять термины",
    "Команда делает игру про суккуленты", "Уроки робототехники", "Модель движения воды",
    "Вечер пятницы", "Страхуй на скалодроме", "Хулиган", "Учебный план", "Ноябрь и декабрь", "Студия веб-дизайна", "Педикюр", "Сухую смесь"
];
foreach (var value in allowed)
    Check(ProjectText.IsAllowed(value), $"Ложное срабатывание для «{value}»");

string[] blocked =
[
    "х у й", "иди н а х у й", "б л я т ь", "идите на х у й", "ху й", "ХУЙ!", "жoпа", "с_у_к_а",
    "ты пидорас", "ПИЗДЕЦ", "f.u.c.k", "fuuuck", "xuy", "ебаный", "пид@рас", "нахуй123", "блять123", "блядь", "мудaк",
    "х.у.й", "п и з д а", "бляТЬ", "заебись", "ёбаный", "пиздец", "xуЙ",
    "бл*ть", "х*й", "п*здец", "е6ать", "оХУЕть", "долбоёб", "съебать", "сука", "бля\u200bдь", "пииизда", "fuck"
];
foreach (var value in blocked)
    Check(!ProjectText.IsAllowed(value), $"Фильтр пропустил «{value}»");

static string[] Errors(CreateProjectInput input)
{
    var results = new List<ValidationResult>();
    Validator.TryValidateObject(input, new ValidationContext(input), results, validateAllProperties: true);
    return results.SelectMany(result => result.MemberNames).Order().ToArray();
}

var project = new CreateProjectInput
{
    Title = "Орбита",
    Description = "Собираем снимки Земли со спутников в интерактивный атлас городов."
};
Check(Errors(project).SequenceEqual(["Description"]), "Девять слов");
project.Description += " Вместе!";
Check(Errors(project).Length == 0, "Десять слов");
project.Title = project.HelpNeeded = blocked[0];
project.Description += " " + blocked[1];
Check(Errors(project).SequenceEqual(["Description", "HelpNeeded", "Title"]), "Ошибки полей проекта");
foreach (var link in new[] { "http://example.org", "javascript:alert(1)", "//example.org", "https://x@y.test/" })
    Check(!ProjectText.IsValidLink(link), "Недопустимая ссылка");
Check(ProjectText.IsValidLink("https://example.org/demo.mp4?v=1"), "Материал по HTTPS");
var request = new Project();
request.SetHelp("Тестирование", "https://example.org");
var firstRequest = request.HelpId;
request.SetHelp(" Тестирование ", "https://example.org");
Check(firstRequest != null && request.HelpId == firstRequest, "Сохранение исходной просьбы");
request.SetHelp(null, null);
Check(request.HelpId == null && request.HelpUrl == null && request.HelpNeeded == null, "Закрытие набора");
request.SetHelp("Тестирование", "https://example.org");
Check(request.HelpId != firstRequest, "Новый набор с прежним текстом");

static void Reject(Action action)
{
    try { action(); }
    catch (ValidationException) { return; }
    throw new InvalidOperationException("Ожидалась ошибка проверки задачи.");
}

var now = new DateTime(2026, 12, 22, 21, 0, 0, DateTimeKind.Utc);
var member = Guid.NewGuid();
var draft = new NewTaskInput { Title = " Макет ", AssigneeId = member };
Reject(() => draft.Create([member], now));
draft.Deadline = new(2026, 12, 22);
Reject(() => draft.Create([member], now));
draft.Deadline = new(2026, 12, 23);
Reject(() => draft.Create([], now));
var task = draft.Create([member], now);
var due = task.DueAt;
Check(task.Priority == TaskPriority.Normal, "Обычный приоритет по умолчанию");
draft.Priority = TaskPriority.Critical;
Check(draft.Create([member], now).Priority == TaskPriority.Critical, "Приоритет при создании");
TaskRules.SetPriority(task, TaskPriority.High);
Reject(() => TaskRules.SetPriority(task, (TaskPriority)42));
Check(task.Priority == TaskPriority.High && task.DueAt == due, "Смена приоритета без переноса срока");
var active = new TaskInfo(task.Id, task.Title, due, member, WorkStage.InProgress, task.Priority);
Check(TaskRules.GetDeadlineStatus(active, due.AddHours(-49)) == DeadlineStatus.Regular, "Обычный срок");
Check(TaskRules.GetDeadlineStatus(active, due.AddHours(-48)) == DeadlineStatus.Soon, "Граница 48 часов");
Check(TaskRules.GetDeadlineStatus(active, due.AddSeconds(1)) == DeadlineStatus.Overdue, "Просрочка");
Check(TaskRules.GetDeadlineStatus(active with { Stage = WorkStage.Completed }, due.AddDays(1))
    == DeadlineStatus.Regular, "Выполненная задача не просрочена");
Check(task.Title == "Макет" && task.AssigneeId == member && due == now.AddDays(1).AddTicks(-10), "Дедлайн по Москве");
Reject(() => TaskRules.Assign(task, Guid.NewGuid(), [member]));
Reject(() => TaskRules.SetStage(task, (WorkStage)99, now));
TaskRules.SetStage(task, WorkStage.Submitted, now);
TaskRules.SetStage(task, WorkStage.Completed, now.AddHours(1));
Check(task.SubmittedAt == now && task.CompletedAt == now.AddHours(1), "Сдача и завершение");
TaskRules.SetStage(task, WorkStage.InProgress, now.AddDays(2));
TaskRules.Assign(task, null, [member]);
Check(task.CompletedAt == null && task.SubmittedAt == null && task.AssigneeId == null && task.DueAt == due,
    "Возврат в работу и снятие исполнителя без изменения срока");
draft.Title = blocked[0];
Reject(() => draft.Create([member], now));
var visible = new Project { Members = [new() { ProfileId = member }] };
var hidden = new Project { IsHidden = true, Members = [new() { ProfileId = member }] };
ProjectTask[] sample =
[
    new() { Project = visible, AssigneeId = member, Title = "Done", CompletedAt = now, DueAt = now },
    new() { Project = visible, AssigneeId = member, Title = "Normal", DueAt = due },
    new() { Project = visible, AssigneeId = member, Title = "High", DueAt = due, Priority = TaskPriority.High },
    new() { Project = hidden, AssigneeId = member },
    new() { Project = visible, AssigneeId = Guid.NewGuid() },
    new() { Project = visible },
    new() { Project = new Project(), AssigneeId = member }
];
Check(TaskRules.AssignedTo(sample.AsQueryable(), member).Select(x => x.Item.Title)
    .SequenceEqual(new[] { "High", "Normal", "Done" }), "Доступ и сортировка личных задач");

// Проверка метаданных без подключения и без запуска приложения.
var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql().UseSnakeCaseNamingConvention().Options;
await using (var db = new AppDbContext(options))
{
    Check(TaskRules.AssignedTo(db.Tasks, member).ToQueryString().Contains("is_hidden"),
        "Фильтр скрытых проектов в запросе PostgreSQL");
    var script = db.GetService<IMigrator>().GenerateScript("20261220214543_ProfileTeams", "20261222211603_TaskPriority");
    Check(script.Contains("priority integer NOT NULL DEFAULT 1"), "Начальный приоритет в миграции");
    Check(!db.Database.HasPendingModelChanges(), "Снимок модели основной базы устарел");
}

await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
await renderer.Dispatcher.InvokeAsync(async () =>
{
    var invited = Guid.NewGuid();
    var parameters = new Dictionary<string, object?>
    {
        [nameof(TaskFields.People)] = new TeamPerson[] { new(member, "Member", true), new(invited, "Pending", false) },
        [nameof(TaskFields.Draft)] = new NewTaskInput { AssigneeId = member }
    };
    async Task<string> Render() =>
        (await renderer.RenderComponentAsync<TaskFields>(ParameterView.FromDictionary(parameters))).ToHtmlString();

    var html = await Render();
    Check(html.Contains("type=\"date\"") && html.Contains(member.ToString()) && !html.Contains(invited.ToString()),
        "Срок и список принятых участников в форме создания");
    parameters.Remove(nameof(TaskFields.Draft));
    parameters[nameof(TaskFields.Item)] = new TaskInfo(task.Id, task.Title, due, member, WorkStage.Completed);
    html = await Render();
    Check(!html.Contains("<input") && html.Contains("<select"), "У существующей задачи срок недоступен для ввода");
});
Console.WriteLine("Проверки текста и задач пройдены.");
