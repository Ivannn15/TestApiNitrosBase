using System.ComponentModel.DataAnnotations;

namespace TestApiNitrosBase.Application.Contracts.Requests;

public sealed class AnswerOptionRequest
{
    [Required]
    [StringLength(2000, MinimumLength = 1)]
    public string Text { get; init; } = string.Empty;

    public bool IsCorrect { get; init; }
}
