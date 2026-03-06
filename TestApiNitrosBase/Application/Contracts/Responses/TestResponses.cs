namespace TestApiNitrosBase.Application.Contracts.Responses;

public sealed class ThemeResponse
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;
}

public sealed class AnswerOptionResponse
{
    public Guid Id { get; init; }

    public string Text { get; init; } = string.Empty;

    public bool IsCorrect { get; init; }
}

public sealed class QuestionResponse
{
    public Guid Id { get; init; }

    public int OrderNumber { get; init; }

    public string Text { get; init; } = string.Empty;

    public IReadOnlyCollection<AnswerOptionResponse> AnswerOptions { get; init; } = Array.Empty<AnswerOptionResponse>();
}

public sealed class TestDetailsResponse
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public DateTime CreatedAtUtc { get; init; }

    public DateTime UpdatedAtUtc { get; init; }

    public IReadOnlyCollection<ThemeResponse> Themes { get; init; } = Array.Empty<ThemeResponse>();

    public IReadOnlyCollection<QuestionResponse> Questions { get; init; } = Array.Empty<QuestionResponse>();
}

public sealed class TestListItemResponse
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public DateTime CreatedAtUtc { get; init; }

    public DateTime UpdatedAtUtc { get; init; }

    public int QuestionsCount { get; init; }

    public IReadOnlyCollection<ThemeResponse> Themes { get; init; } = Array.Empty<ThemeResponse>();
}
