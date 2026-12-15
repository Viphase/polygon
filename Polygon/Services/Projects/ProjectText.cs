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

    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:motherfuck|fuck|shit|bullshit|bitch|asshole|dickhead|cunt|pizd|blya|blja|suka\b|khuy|huy\b|hui\b)")]
    private static partial Regex Latin();

    // Учитываем границы слов и приставки, чтобы пропускать «подстрахуй», «учёба» и «употреблять».
    private static readonly Regex Obscene = new(
        @"п[ие*]зд|\bх[*]+й|\bбл[*]+[дт]|\bманд[аоуые]\b|залуп[ауыое]|" +
        @"\b(?:[вс][ъь]|вы|до|за|из|на|над|не|о|об|от|по|под|пере|при|про|раз|у|долбо|мозго|зло|много|одно|нев|наи)?[ъь]?" +
        @"(?:ху[йеяию]|хул[ие]\b|еб(?:[ауеиыо]|л|н|с|т|\b)|епт|бля(?:д|т|ц|\b))|" +
        @"\b(?:сук[аеиоуы]\b|суч[ьаи]|сучон|сучк|пид[аео]?р|педик\b|г[ао]вн|дерьм|жоп[аыеуой]|муда[кч]|мудил|гандон|гондон|шлюх|шалав|дроч|херня|нахер\b|сволоч|ублюд|мразь|чм[оы]\b)",
        RegexOptions.NonBacktracking);

    [GeneratedRegex(@"[^\p{L}\p{N}\s]+")]
    private static partial Regex Punctuation();

    [GeneratedRegex(@"\b\p{L}(?:\s+\p{L}){2,}\b")]
    private static partial Regex SpelledOut();

    public static bool IsAllowed(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return true;
        var normalized = Invisible().Replace(text.Normalize(NormalizationForm.FormKC).ToLowerInvariant(), "");
        if (Latin().IsMatch(normalized)) return false;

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
        var joined = Punctuation().Replace(words, "");
        joined = SpelledOut().Replace(joined, m => string.Concat(m.Value.Where(char.IsLetter)));
        return !Obscene.IsMatch(joined);
    }
}
