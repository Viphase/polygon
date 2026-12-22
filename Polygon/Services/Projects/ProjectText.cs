using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.RegularExpressions;

namespace Polygon.Services.Projects;

public static partial class ProjectText
{
    public const int MinimumWords = 10;
    public const string LanguageError = "Уберите ненормативную лексику.";

    [GeneratedRegex(@"https?://\S+|www\.\S+", RegexOptions.IgnoreCase)]
    private static partial Regex Link();

    [GeneratedRegex(@"[\p{L}\p{N}]+(?:[-‑'][\p{L}\p{N}]+)*")]
    private static partial Regex Word();

    public static int CountWords(string? text) =>
        string.IsNullOrWhiteSpace(text) ? 0 : Word().Count(Link().Replace(text, " "));

    public static string? Optional(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    public static ValidationResult? ValidateLink(string? text, ValidationContext context) =>
        IsValidLink(text) ? ValidationResult.Success : new ValidationResult(LinkError, [context.MemberName!]);

    public const string LinkError = "Укажите полную ссылку с https:// длиной до 2048 символов.";

    public static bool IsValidLink(string? text) =>
        Optional(text) is not string link ||
        (link.Length <= 2048 && Uri.TryCreate(link, UriKind.Absolute, out var url) &&
         url.Scheme == Uri.UriSchemeHttps && url.Host.Length != 0 && url.UserInfo.Length == 0 &&
         url.IsWellFormedOriginalString());

    public static ValidationResult? ValidateDescription(string? text, ValidationContext context) =>
        CountWords(text) < MinimumWords
            ? new ValidationResult($"В описании должно быть не меньше {MinimumWords} слов.", [context.MemberName!])
            : ValidateLanguage(text, context);

    public static ValidationResult? ValidateLanguage(string? text, ValidationContext context) =>
        IsAllowed(text) ? ValidationResult.Success : new ValidationResult(LanguageError, [context.MemberName!]);

    [GeneratedRegex(@"[\p{Cf}\p{Mn}]")]
    private static partial Regex Invisible();

    [GeneratedRegex(@"(.)\1+")]
    private static partial Regex Repeats();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:motherfuck|fuck|shit|bullshit|bitch|asshole|dickhead|cunt|pizd|blya|blja|suka\b|(?:kh|h|x)u[yij]|pid[oae]?r|yeb[au]|sh[i1]t|f[u*]ck)")]
    private static partial Regex Latin();

    // Учитываем границы слов и приставки, чтобы пропускать «подстрахуй», «учёба» и «употреблять».
    private static readonly Regex Obscene = new(
        @"п[ие*]зд|\bх[*]+й|\bбл[*]+[дт]|\bманд[аоуые]\b|залуп[ауыое]|" +
        @"\b(?:[вс][ъь]|вы|до|за|из|на|над|не|о|об|от|по|под|пере|при|про|раз|у|долбо|мозго|зло|много|одно|нев|наи)?[ъь]?" +
        @"(?:ху[йеяию]|хул[ие]\b|еб(?:[ауеиыо]|л|н|с|т|\b)|епт|бля(?:д|т|ц|\b))|" +
        @"\b(?:сук[аеиоуы]\b|суч[ьаи]|сучон|сучк|пид[аео]?р|педик\b|г[ао]вн|дерьм|жоп[аыеуой]|муда[кч]|мудил|гандон|гондон|шлюх|шалав|дроч|задрот|уеб|ебан|хер(?:н|а|ов|\b)|нахер\b|дебил|долба[её]б|педорас|пидрил|пид[ао]г|гнида\b|шлюш|бляд|сволоч|ублюд|мразь|чм[оы]\b)",
        RegexOptions.NonBacktracking);

    [GeneratedRegex(@"[^\p{L}\p{N}\s]+")]
    private static partial Regex Punctuation();

    [GeneratedRegex(@"\b\p{L}(?:\s+\p{L}){2,}\b")]
    private static partial Regex SpelledOut();

    // Разрешаем разрывы внутри корня, но не склеиваем произвольные соседние слова.
    private static readonly Regex SplitWord = new(
        @"\b(?:х\s*у\s*[йеияю]|б\s*л\s*я\s*[тд]|с\s*у\s*к\s*а\b|е\s*б\s*[аиу]|п\s*и\s*д\s*[оае]\s*р|f\s*u\s*c\s*k|s\s*h\s*i\s*t)|п\s*и\s*з\s*д",
        RegexOptions.NonBacktracking);

    public static bool IsAllowed(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return true;
        var normalized = Invisible().Replace(text.Normalize(NormalizationForm.FormKC).ToLowerInvariant(), "");
        normalized = normalized.Replace('_', ' ').Replace('\u0456', 'и');
        if (Latin().IsMatch(Repeats().Replace(normalized, "$1")) ||
            Latin().IsMatch(Repeats().Replace(Punctuation().Replace(normalized, ""), "$1")) ||
            SplitWord.IsMatch(normalized)) return false;

        var letters = new StringBuilder(normalized.Length);
        foreach (var c in normalized)
            letters.Append(c switch
            {
                'a' or '@' => 'а', 'b' => 'б', 'c' => 'с', 'd' => 'д', 'e' or 'ё' => 'е',
                'h' or 'x' => 'х', 'i' or '1' => 'и', 'k' => 'к', 'l' => 'л', 'm' => 'м',
                'n' or 'p' => 'п', 'o' or '0' => 'о', 's' => 'с', 't' => 'т', 'u' or 'y' => 'у',
                '3' or 'z' => 'з', '6' => 'б', _ => c
            });

        var words = Repeats().Replace(letters.ToString(), "$1");
        if (Obscene.IsMatch(words)) return false;
        var joined = Repeats().Replace(Punctuation().Replace(words, ""), "$1");
        if (SplitWord.IsMatch(joined)) return false;
        joined = SpelledOut().Replace(joined, m => string.Concat(m.Value.Where(char.IsLetter)));
        return !Obscene.IsMatch(joined);
    }
}
