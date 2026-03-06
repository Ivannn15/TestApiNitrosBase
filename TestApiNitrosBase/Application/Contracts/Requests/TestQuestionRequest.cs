using System.ComponentModel.DataAnnotations;

namespace TestApiNitrosBase.Application.Contracts.Requests;

public sealed class TestQuestionRequest
{
    [Range(1, int.MaxValue)]
    public int OrderNumber { get; init; }

    [Required]
    [StringLength(2000, MinimumLength = 1)]
    public string Text { get; init; } = string.Empty;

    [Required]
    [MinLength(1)]
    public List<AnswerOptionRequest> AnswerOptions { get; init; } = [];
}
