
using System.ComponentModel.DataAnnotations;

namespace Polygon.Services.Projects;

public sealed class CreateProjectInput
{
    public List<NewTaskInput> Tasks { get; } = [];
    public Guid? TeamId { get; set; }
    public byte[]? Cover { get; set; }
    public Guid? HelpId { get; set; }

    [CustomValidation(typeof(ProjectText), nameof(ProjectText.ValidateLink))]
    public string? Website { get; set; }
    [CustomValidation(typeof(ProjectText), nameof(ProjectText.ValidateLink))]
    public string? TrailerUrl { get; set; }
    [CustomValidation(typeof(ProjectText), nameof(ProjectText.ValidateLink))]
    public string? HelpUrl { get; set; }

    public Polygon.Data.ProjectStage Stage { get; set; }

    [Required(
        ErrorMessage = "Введите название проекта.")]
    [StringLength(
        150,
        MinimumLength = 3,
        ErrorMessage =
            "Название должно содержать от 3 до 150 символов.")]
    [CustomValidation(typeof(ProjectText), nameof(ProjectText.ValidateLanguage))]
    public string Title { get; set; } = "";

    [Required(
        ErrorMessage = "Введите описание проекта.")]
    [StringLength(5000, ErrorMessage = "Описание не должно превышать 5000 символов.")]
    [CustomValidation(typeof(ProjectText), nameof(ProjectText.ValidateDescription))]
    public string Description { get; set; } = "";

    [StringLength(
        500,
        ErrorMessage =
            "Описание необходимой помощи не должно " +
            "превышать 500 символов.")]
    [CustomValidation(typeof(ProjectText), nameof(ProjectText.ValidateLanguage))]
    public string? HelpNeeded { get; set; }
}
