
using System.ComponentModel.DataAnnotations;

namespace Polygon.Services.Projects;

public sealed class CreateProjectInput
{
    public byte[]? Cover { get; set; }
    public string? Website { get; set; }
    public Polygon.Data.ProjectStage Stage { get; set; }

    [Required(
        ErrorMessage = "Введите название проекта.")]
    [StringLength(
        150,
        MinimumLength = 3,
        ErrorMessage =
            "Название должно содержать от 3 до 150 символов.")]
    public string Title { get; set; } = "";

    [Required(
        ErrorMessage = "Введите описание проекта.")]
    [StringLength(
        5000,
        MinimumLength = 20,
        ErrorMessage =
            "Описание должно содержать от 20 до 5000 символов.")]
    public string Description { get; set; } = "";

    [StringLength(
        500,
        ErrorMessage =
            "Описание необходимой помощи не должно " +
            "превышать 500 символов.")]
    public string? HelpNeeded { get; set; }
}
