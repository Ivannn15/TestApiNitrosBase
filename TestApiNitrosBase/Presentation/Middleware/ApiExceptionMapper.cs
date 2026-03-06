using TestApiNitrosBase.Application.Common.Exceptions;

namespace TestApiNitrosBase.Presentation.Middleware;

internal static class ApiExceptionMapper
{
    public static bool TryMap(Exception exception, out ApiExceptionMapping mapping)
    {
        switch (exception)
        {
            case ValidationException validationException:
                mapping = new ApiExceptionMapping(
                    StatusCodes.Status400BadRequest,
                    "Validation failed",
                    validationException.Errors);
                return true;
            case NotFoundException:
                mapping = new ApiExceptionMapping(
                    StatusCodes.Status404NotFound,
                    "Resource not found",
                    null);
                return true;
            case ConflictException:
                mapping = new ApiExceptionMapping(
                    StatusCodes.Status409Conflict,
                    "Conflict",
                    null);
                return true;
            default:
                mapping = default;
                return false;
        }
    }

    public static ApiExceptionMapping MapOrDefault(Exception exception)
    {
        return TryMap(exception, out var mapping)
            ? mapping
            : new ApiExceptionMapping(StatusCodes.Status500InternalServerError, "Internal server error", null);
    }
}

internal readonly record struct ApiExceptionMapping(
    int StatusCode,
    string Title,
    IReadOnlyCollection<string>? ValidationErrors);
