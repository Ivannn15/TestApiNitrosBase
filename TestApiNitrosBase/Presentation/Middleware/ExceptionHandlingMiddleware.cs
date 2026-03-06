using Microsoft.AspNetCore.Mvc;
namespace TestApiNitrosBase.Presentation.Middleware;

public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception exception)
        {
            await HandleExceptionAsync(context, exception);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        if (exception is OperationCanceledException && context.RequestAborted.IsCancellationRequested)
        {
            return;
        }

        var exceptionMapping = ApiExceptionMapper.MapOrDefault(exception);
        var statusCode = exceptionMapping.StatusCode;

        if (statusCode >= 500)
        {
            _logger.LogError(exception, "Необработанное исключение при обработке запроса {Path}", context.Request.Path);
        }
        else
        {
            _logger.LogWarning("Запрос завершен ошибкой {StatusCode} для пути {Path} сообщение {ErrorMessage}",
                statusCode,
                context.Request.Path,
                exception.Message);
        }

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = exceptionMapping.Title,
            Detail = statusCode >= 500 ? "An unexpected error occurred." : exception.Message,
            Instance = context.Request.Path
        };

        if (exceptionMapping.ValidationErrors is not null)
        {
            problemDetails.Extensions["errors"] = exceptionMapping.ValidationErrors;
        }

        context.Response.StatusCode = statusCode;
        await context.Response.WriteAsJsonAsync(problemDetails, cancellationToken: context.RequestAborted);
    }
}
