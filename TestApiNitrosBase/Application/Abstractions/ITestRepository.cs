using TestApiNitrosBase.Application.Contracts.Requests;
using TestApiNitrosBase.Application.Contracts.Responses;

namespace TestApiNitrosBase.Application.Abstractions;

public interface ITestRepository
{
    Task<Guid> CreateAsync(CreateTestRequest request, CancellationToken cancellationToken);

    Task UpdateAsync(Guid testId, UpdateTestRequest request, CancellationToken cancellationToken);

    Task DeleteAsync(Guid testId, CancellationToken cancellationToken);

    Task<Guid> CopyAsync(Guid sourceTestId, string newName, CancellationToken cancellationToken);

    Task<TestDetailsResponse?> GetByIdAsync(Guid testId, CancellationToken cancellationToken);

    Task<int> CopyRandomQuestionsAsync(Guid sourceTestId, Guid destinationTestId, int questionsCount,
        CancellationToken cancellationToken);

    Task<PagedResponse<TestListItemResponse>> GetPagedAsync(GetTestsQuery query, CancellationToken cancellationToken);
}
