using Microsoft.AspNetCore.Mvc;
using TestApiNitrosBase.Application.Abstractions;
using TestApiNitrosBase.Application.Contracts.Requests;
using TestApiNitrosBase.Application.Contracts.Responses;

namespace TestApiNitrosBase.Presentation.Controllers;

[ApiController]
[Route("api/tests")]
public sealed class TestsController : ControllerBase
{
    private readonly ITestService _testService;
    private readonly ILogger<TestsController> _logger;

    public TestsController(ITestService testService, ILogger<TestsController> logger)
    {
        _testService = testService;
        _logger = logger;
    }

    [HttpPost]
    [ProducesResponseType(typeof(TestIdentifierResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TestIdentifierResponse>> Create([FromBody] CreateTestRequest request,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation("Получен запрос на создание теста с именем {TestName}", request.Name);
        var id = await _testService.CreateAsync(request, cancellationToken);
        _logger.LogInformation("Тест создан с идентификатором {TestId}", id);
        return CreatedAtAction(nameof(GetById), new { testId = id }, new TestIdentifierResponse { Id = id });
    }

    [HttpPut("{testId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update([FromRoute] Guid testId, [FromBody] UpdateTestRequest request,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation("Получен запрос на обновление теста {TestId}", testId);
        await _testService.UpdateAsync(testId, request, cancellationToken);
        _logger.LogInformation("Тест {TestId} обновлен", testId);
        return NoContent();
    }

    [HttpDelete("{testId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete([FromRoute] Guid testId, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Получен запрос на удаление теста {TestId}", testId);
        await _testService.DeleteAsync(testId, cancellationToken);
        _logger.LogInformation("Тест {TestId} удален", testId);
        return NoContent();
    }

    [HttpPost("{testId:guid}/copy")]
    [ProducesResponseType(typeof(TestIdentifierResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TestIdentifierResponse>> Copy([FromRoute] Guid testId, [FromBody] CopyTestRequest request,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation("Получен запрос на копирование теста {SourceTestId}", testId);
        var copiedTestId = await _testService.CopyAsync(testId, request, cancellationToken);
        _logger.LogInformation("Тест {SourceTestId} скопирован в {TargetTestId}", testId, copiedTestId);
        return CreatedAtAction(nameof(GetById), new { testId = copiedTestId },
            new TestIdentifierResponse { Id = copiedTestId });
    }

    [HttpGet("{testId:guid}")]
    [ProducesResponseType(typeof(TestDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TestDetailsResponse>> GetById([FromRoute] Guid testId,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation("Получен запрос на получение теста {TestId}", testId);
        var response = await _testService.GetByIdAsync(testId, cancellationToken);
        _logger.LogInformation("Тест {TestId} получен", testId);
        return Ok(response);
    }

    [HttpPost("copy-random-questions")]
    [ProducesResponseType(typeof(CopyRandomQuestionsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CopyRandomQuestionsResponse>> CopyRandomQuestions(
        [FromBody] CopyRandomQuestionsRequest request,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Получен запрос на копирование случайных вопросов из теста {SourceTestId} в тест {DestinationTestId} в количестве {QuestionsCount}",
            request.SourceTestId,
            request.DestinationTestId,
            request.QuestionsCount);
        var copiedCount = await _testService.CopyRandomQuestionsAsync(request, cancellationToken);
        _logger.LogInformation(
            "Скопировано {CopiedCount} вопросов из теста {SourceTestId} в тест {DestinationTestId}",
            copiedCount,
            request.SourceTestId,
            request.DestinationTestId);
        return Ok(new CopyRandomQuestionsResponse { CopiedQuestionsCount = copiedCount });
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResponse<TestListItemResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResponse<TestListItemResponse>>> GetPaged([FromQuery] GetTestsQuery query,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation("Получен запрос на список тестов страница {PageNumber} размер {PageSize}",
            query.PageNumber,
            query.PageSize);
        var response = await _testService.GetPagedAsync(query, cancellationToken);
        _logger.LogInformation("Возвращен список тестов страница {PageNumber} размер {PageSize} всего {TotalCount}",
            response.PageNumber,
            response.PageSize,
            response.TotalCount);
        return Ok(response);
    }
}
