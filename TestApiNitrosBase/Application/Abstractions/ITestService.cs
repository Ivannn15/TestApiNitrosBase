using TestApiNitrosBase.Application.Contracts.Requests;
using TestApiNitrosBase.Application.Contracts.Responses;

namespace TestApiNitrosBase.Application.Abstractions;

public interface ITestService
{
    Task<Guid> CreateAsync(CreateTestRequest request, CancellationToken cancellationToken);

    Task UpdateAsync(Guid testId, UpdateTestRequest request, CancellationToken cancellationToken);

    Task DeleteAsync(Guid testId, CancellationToken cancellationToken);

    Task<Guid> CopyAsync(Guid sourceTestId, CopyTestRequest request, CancellationToken cancellationToken);

    Task<TestDetailsResponse> GetByIdAsync(Guid testId, CancellationToken cancellationToken);

    Task<int> CopyRandomQuestionsAsync(CopyRandomQuestionsRequest request, CancellationToken cancellationToken);

    Task<PagedResponse<TestListItemResponse>> GetPagedAsync(GetTestsQuery query, CancellationToken cancellationToken);
}
