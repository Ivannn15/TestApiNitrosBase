using TestApiNitrosBase.Application.Abstractions;
using TestApiNitrosBase.Application.Common.Exceptions;
using TestApiNitrosBase.Application.Contracts.Requests;
using TestApiNitrosBase.Application.Contracts.Responses;

namespace TestApiNitrosBase.Application.Services;

public sealed class TestService : ITestService
{
    private const int MaxCopyRandomQuestionsCount = 2000;
    private readonly ITestRepository _repository;

    public TestService(ITestRepository repository)
    {
        _repository = repository;
    }

    public Task<Guid> CreateAsync(CreateTestRequest request, CancellationToken cancellationToken)
    {
        var normalizedRequest = NormalizeAndValidate(request);
        return _repository.CreateAsync(normalizedRequest, cancellationToken);
    }

    public Task UpdateAsync(Guid testId, UpdateTestRequest request, CancellationToken cancellationToken)
    {
        if (testId == Guid.Empty)
        {
            throw new ValidationException("Test identifier must not be empty");
        }

        var normalizedRequest = NormalizeAndValidate(request);
        return _repository.UpdateAsync(testId, normalizedRequest, cancellationToken);
    }

    public Task DeleteAsync(Guid testId, CancellationToken cancellationToken)
    {
        if (testId == Guid.Empty)
        {
            throw new ValidationException("Test identifier must not be empty");
        }

        return _repository.DeleteAsync(testId, cancellationToken);
    }

    public Task<Guid> CopyAsync(Guid sourceTestId, CopyTestRequest request, CancellationToken cancellationToken)
    {
        if (sourceTestId == Guid.Empty)
        {
            throw new ValidationException("Source test identifier must not be empty");
        }

        var newName = (request.NewName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(newName))
        {
            throw new ValidationException("New test name is required");
        }

        if (newName.Length > 200)
        {
            throw new ValidationException("New test name must not exceed 200 characters");
        }

        return _repository.CopyAsync(sourceTestId, newName, cancellationToken);
    }

    public async Task<TestDetailsResponse> GetByIdAsync(Guid testId, CancellationToken cancellationToken)
    {
        if (testId == Guid.Empty)
        {
            throw new ValidationException("Test identifier must not be empty");
        }

        var test = await _repository.GetByIdAsync(testId, cancellationToken);
        if (test is null)
        {
            throw new NotFoundException($"Test '{testId}' was not found");
        }

        return test;
    }

    public Task<int> CopyRandomQuestionsAsync(CopyRandomQuestionsRequest request, CancellationToken cancellationToken)
    {
        if (request.SourceTestId == Guid.Empty)
        {
            throw new ValidationException("Source test identifier must not be empty");
        }

        if (request.DestinationTestId == Guid.Empty)
        {
            throw new ValidationException("Destination test identifier must not be empty");
        }

        if (request.SourceTestId == request.DestinationTestId)
        {
            throw new ValidationException("Source and destination tests must be different");
        }

        if (request.QuestionsCount <= 0)
        {
            throw new ValidationException("Questions count must be greater than zero");
        }

        if (request.QuestionsCount > MaxCopyRandomQuestionsCount)
        {
            throw new ValidationException(
                $"Questions count must not exceed {MaxCopyRandomQuestionsCount}");
        }

        return _repository.CopyRandomQuestionsAsync(
            request.SourceTestId,
            request.DestinationTestId,
            request.QuestionsCount,
            cancellationToken);
    }

    public Task<PagedResponse<TestListItemResponse>> GetPagedAsync(GetTestsQuery query, CancellationToken cancellationToken)
    {
        var normalizedQuery = Normalize(query);
        return _repository.GetPagedAsync(normalizedQuery, cancellationToken);
    }

    private static CreateTestRequest NormalizeAndValidate(CreateTestRequest request)
    {
        return NormalizeAndValidate(
            request.Name,
            request.ThemeIds,
            request.Questions,
            static (name, themeIds, questions) => new CreateTestRequest
            {
                Name = name,
                ThemeIds = themeIds,
                Questions = questions
            });
    }

    private static UpdateTestRequest NormalizeAndValidate(UpdateTestRequest request)
    {
        return NormalizeAndValidate(
            request.Name,
            request.ThemeIds,
            request.Questions,
            static (name, themeIds, questions) => new UpdateTestRequest
            {
                Name = name,
                ThemeIds = themeIds,
                Questions = questions
            });
    }

    private static TRequest NormalizeAndValidate<TRequest>(
        string? name,
        IReadOnlyCollection<Guid>? themeIds,
        IReadOnlyCollection<TestQuestionRequest>? questions,
        Func<string, List<Guid>, List<TestQuestionRequest>, TRequest> requestFactory)
    {
        var normalizedName = (name ?? string.Empty).Trim();
        var normalizedThemeIds = (themeIds ?? []).Where(themeId => themeId != Guid.Empty).Distinct().ToList();
        var normalizedQuestions = NormalizeQuestions(questions);

        Validate(normalizedName, normalizedThemeIds, normalizedQuestions);

        return requestFactory(normalizedName, normalizedThemeIds, normalizedQuestions);
    }

    private static List<TestQuestionRequest> NormalizeQuestions(IReadOnlyCollection<TestQuestionRequest>? questions)
    {
        if (questions is null)
        {
            return [];
        }

        var normalizedQuestions = new List<TestQuestionRequest>(questions.Count);
        var questionPosition = 0;

        foreach (var question in questions.Cast<TestQuestionRequest?>())
        {
            questionPosition++;
            if (question is null)
            {
                throw new ValidationException($"Questions collection contains null item at position {questionPosition}");
            }

            normalizedQuestions.Add(new TestQuestionRequest
            {
                OrderNumber = question.OrderNumber,
                Text = (question.Text ?? string.Empty).Trim(),
                AnswerOptions = NormalizeAnswerOptions(question.AnswerOptions, question.OrderNumber)
            });
        }

        return normalizedQuestions
            .OrderBy(question => question.OrderNumber)
            .ToList();
    }

    private static List<AnswerOptionRequest> NormalizeAnswerOptions(IReadOnlyCollection<AnswerOptionRequest>? answerOptions,
        int questionOrderNumber)
    {
        if (answerOptions is null)
        {
            return [];
        }

        var normalizedAnswerOptions = new List<AnswerOptionRequest>(answerOptions.Count);
        var answerOptionPosition = 0;

        foreach (var answerOption in answerOptions.Cast<AnswerOptionRequest?>())
        {
            answerOptionPosition++;
            if (answerOption is null)
            {
                throw new ValidationException(
                    $"Question #{questionOrderNumber} contains null answer option at position {answerOptionPosition}");
            }

            normalizedAnswerOptions.Add(new AnswerOptionRequest
            {
                Text = (answerOption.Text ?? string.Empty).Trim(),
                IsCorrect = answerOption.IsCorrect
            });
        }

        return normalizedAnswerOptions;
    }

    private static GetTestsQuery Normalize(GetTestsQuery query)
    {
        var pageNumber = query.PageNumber <= 0 ? 1 : query.PageNumber;
        var pageSize = query.PageSize <= 0 ? 20 : Math.Min(query.PageSize, 100);

        return new GetTestsQuery
        {
            PageNumber = pageNumber,
            PageSize = pageSize,
            Name = string.IsNullOrWhiteSpace(query.Name) ? null : query.Name.Trim(),
            ThemeIds = (query.ThemeIds ?? []).Where(themeId => themeId != Guid.Empty).Distinct().ToList()
        };
    }

    private static void Validate(string name, IReadOnlyCollection<Guid> themeIds,
        IReadOnlyCollection<TestQuestionRequest> questions)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(name))
        {
            errors.Add("Test name is required");
        }
        else if (name.Length > 200)
        {
            errors.Add("Test name must not exceed 200 characters");
        }

        if (themeIds.Count == 0)
        {
            errors.Add("At least one theme must be specified");
        }

        if (questions.Count == 0)
        {
            errors.Add("At least one question must be specified");
        }

        var duplicateOrderNumbers = questions
            .GroupBy(question => question.OrderNumber)
            .Where(group => group.Key <= 0 || group.Count() > 1)
            .Select(group => group.Key)
            .OrderBy(value => value)
            .ToArray();

        if (duplicateOrderNumbers.Length > 0)
        {
            errors.Add("Question order numbers must be unique and greater than zero");
        }

        foreach (var question in questions)
        {
            if (string.IsNullOrWhiteSpace(question.Text))
            {
                errors.Add($"Question #{question.OrderNumber} text is required");
            }
            else if (question.Text.Length > 2000)
            {
                errors.Add($"Question #{question.OrderNumber} text must not exceed 2000 characters");
            }

            if (question.AnswerOptions.Count == 0)
            {
                errors.Add($"Question #{question.OrderNumber} must contain at least one answer option");
                continue;
            }

            if (question.AnswerOptions.All(answerOption => !answerOption.IsCorrect))
            {
                errors.Add($"Question #{question.OrderNumber} must contain at least one correct answer");
            }

            if (question.AnswerOptions.Any(answerOption => string.IsNullOrWhiteSpace(answerOption.Text)))
            {
                errors.Add($"Question #{question.OrderNumber} contains answer option with empty text");
            }

            if (question.AnswerOptions.Any(answerOption => answerOption.Text.Length > 2000))
            {
                errors.Add($"Question #{question.OrderNumber} contains answer option text longer than 2000 characters");
            }
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }
    }
}
