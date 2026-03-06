using System.ComponentModel.DataAnnotations;

namespace TestApiNitrosBase.Application.Contracts.Requests;

public sealed class CreateTestRequest
{
    [Required]
    [StringLength(200, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [Required]
    [MinLength(1)]
    public List<Guid> ThemeIds { get; init; } = [];

    [Required]
    [MinLength(1)]
    public List<TestQuestionRequest> Questions { get; init; } = [];
}
