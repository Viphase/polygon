#:project ../Polygon/Polygon.csproj
#:property PublishAot=false
using System.ComponentModel.DataAnnotations;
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
    "Вечер пятницы", "Страхуй на скалодроме", "Хулиган", "Учебный план"
];
foreach (var value in allowed)
    Check(ProjectText.IsAllowed(value), $"Ложное срабатывание для «{value}»");

string[] blocked =
[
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
Console.WriteLine("Проверки текста пройдены.");
