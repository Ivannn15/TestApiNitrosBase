using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Mvc;
using TestApiNitrosBase.Application.Abstractions;
using TestApiNitrosBase.Application.Common.Exceptions;
using TestApiNitrosBase.Application.Common.Idempotency;
using TestApiNitrosBase.Infrastructure.Data;
using TestApiNitrosBase.Infrastructure.Sql;

namespace TestApiNitrosBase.Presentation.Middleware;

public sealed class IdempotencyMiddleware
{
    private const string HeaderName = "Idempotency-Key";
    private const int PendingStatusCode = -1;
    private const int MaxEndpointLength = 700;
    private static readonly HashSet<string> SupportedMethods = [HttpMethods.Post, HttpMethods.Put];
    private static readonly TimeSpan CompletedRecordTtl = TimeSpan.FromHours(24);
    private static readonly TimeSpan PendingLeaseTtl = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan PendingLeaseRenewInterval = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan WaitDelay = TimeSpan.FromMilliseconds(100);

    private readonly RequestDelegate _next;
    private readonly ISqlConnectionFactory _connectionFactory;
    private readonly IIdempotencyContextAccessor _idempotencyContextAccessor;
    private readonly ILogger<IdempotencyMiddleware> _logger;

    public IdempotencyMiddleware(RequestDelegate next, ISqlConnectionFactory connectionFactory,
        IIdempotencyContextAccessor idempotencyContextAccessor,
        ILogger<IdempotencyMiddleware> logger)
    {
        _next = next;
        _connectionFactory = connectionFactory;
        _idempotencyContextAccessor = idempotencyContextAccessor;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!SupportedMethods.Contains(context.Request.Method))
        {
            await _next(context);
            return;
        }

        if (!context.Request.Headers.TryGetValue(HeaderName, out var values))
        {
            await _next(context);
            return;
        }

        var key = values.ToString().Trim();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 100)
        {
            _logger.LogWarning("Передан некорректный заголовок {HeaderName} для запроса {Method} {Path}",
                HeaderName,
                context.Request.Method,
                context.Request.Path);
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new
            {
                title = "Validation failed",
                detail = "idempotency key header is required and must not exceed 100 characters"
            }, cancellationToken: context.RequestAborted);
            return;
        }

        var endpoint = $"{context.Request.Method}:{context.Request.Path}{context.Request.QueryString}";
        if (endpoint.Length > MaxEndpointLength)
        {
            _logger.LogWarning(
                "Передан слишком длинный endpoint для idempotency ключа {IdempotencyKey} длина {EndpointLength} лимит {EndpointLimit}",
                key,
                endpoint.Length,
                MaxEndpointLength);
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new
            {
                title = "Validation failed",
                detail = $"idempotency endpoint length must not exceed {MaxEndpointLength} characters"
            }, cancellationToken: context.RequestAborted);
            return;
        }

        var body = await ReadRequestBodyAsync(context);
        var requestHash = ComputeHash($"{endpoint}\n{body}");
        var nowUtc = DateTime.UtcNow;

        var acquireResult = await TryAcquireAsync(
            key,
            endpoint,
            requestHash,
            nowUtc,
            nowUtc.Add(PendingLeaseTtl),
            context.RequestAborted);

        if (acquireResult.Kind == AcquireResultKind.ExistsPending)
        {
            acquireResult = await WaitUntilReadyOrAcquireAsync(
                key,
                endpoint,
                requestHash,
                context.RequestAborted);
        }

        if (acquireResult.Kind == AcquireResultKind.ExistsDifferentPayload)
        {
            _logger.LogWarning(
                "Обнаружен конфликт idempotency ключа {IdempotencyKey} для endpoint {Endpoint}",
                key,
                endpoint);
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            await context.Response.WriteAsJsonAsync(new
            {
                title = "Conflict",
                detail = "Idempotency key was already used with another payload"
            }, cancellationToken: context.RequestAborted);
            return;
        }

        if (acquireResult.Kind == AcquireResultKind.ExistsPending)
        {
            throw new InvalidOperationException(
                "Idempotency state resolution reached unexpected pending state after wait");
        }

        if (acquireResult.Kind == AcquireResultKind.ExistsCompleted)
        {
            var existing = acquireResult.Record;

            if (existing is null)
            {
                _logger.LogWarning(
                    "Не удалось вернуть сохраненный ответ idempotency ключа {IdempotencyKey} для endpoint {Endpoint}",
                    key,
                    endpoint);
                context.Response.StatusCode = StatusCodes.Status409Conflict;
                await context.Response.WriteAsJsonAsync(new
                {
                    title = "Conflict",
                    detail = "Unable to resolve idempotent response for this key"
                }, cancellationToken: context.RequestAborted);
                return;
            }

            context.Response.StatusCode = existing.ResponseStatusCode;
            if (!string.IsNullOrWhiteSpace(existing.ResponseLocation))
            {
                context.Response.Headers.Location = existing.ResponseLocation;
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponseContentType))
            {
                context.Response.ContentType = existing.ResponseContentType;
            }

            if (!string.IsNullOrEmpty(existing.ResponseBody))
            {
                await context.Response.WriteAsync(existing.ResponseBody, context.RequestAborted);
            }

            _logger.LogInformation(
                "Возвращен сохраненный ответ по idempotency ключу {IdempotencyKey} для endpoint {Endpoint}",
                key,
                endpoint);
            return;
        }

        if (acquireResult.Kind != AcquireResultKind.Acquired)
        {
            _logger.LogWarning(
                "Не удалось получить состояние idempotency ключа {IdempotencyKey} для endpoint {Endpoint} текущее состояние {AcquireKind}",
                key,
                endpoint,
                acquireResult.Kind);
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            await context.Response.WriteAsJsonAsync(new
            {
                title = "Conflict",
                detail = "Unable to process request with provided idempotency key"
            }, cancellationToken: context.RequestAborted);
            return;
        }

        _logger.LogInformation("Получена блокировка idempotency ключа {IdempotencyKey} для endpoint {Endpoint}",
            key,
            endpoint);
        var originalBodyStream = context.Response.Body;
        await using var responseBuffer = new MemoryStream();
        context.Response.Body = responseBuffer;
        var previousContext = _idempotencyContextAccessor.Current;
        var requestState = new IdempotencyRequestState();
        _idempotencyContextAccessor.Current = new IdempotencyRequestContext(
            key,
            endpoint,
            requestHash,
            context.Request.PathBase.ToString(),
            requestState);
        var originalRequestAborted = context.RequestAborted;
        using var processingCts = CancellationTokenSource.CreateLinkedTokenSource(originalRequestAborted);
        context.RequestAborted = processingCts.Token;
        using var leaseRenewalCts = CancellationTokenSource.CreateLinkedTokenSource(processingCts.Token);
        var leaseRenewalTask = RenewPendingLeaseLoopAsync(key, endpoint, requestHash, requestState, leaseRenewalCts.Token);

        try
        {
            var pipelineException = await ExecutePipelineWithLeaseGuardAsync(
                context,
                processingCts,
                originalRequestAborted,
                requestState,
                leaseRenewalTask);

            if (pipelineException is not null)
            {
                if (!ApiExceptionMapper.TryMap(pipelineException, out var exceptionMapping))
                {
                    try
                    {
                        await DeleteAsync(key, endpoint, requestHash, CancellationToken.None);
                    }
                    catch (Exception cleanupException)
                    {
                        _logger.LogWarning(
                            cleanupException,
                            "Не удалось очистить pending запись idempotency ключа {IdempotencyKey} для endpoint {Endpoint}",
                            key,
                            endpoint);
                    }

                    ExceptionDispatchInfo.Capture(pipelineException).Throw();
                }

                _logger.LogInformation(
                    "Обработано доменное исключение по idempotency ключу {IdempotencyKey} для endpoint {Endpoint} статус {StatusCode}",
                    key,
                    endpoint,
                    exceptionMapping.StatusCode);

                responseBuffer.SetLength(0);
                responseBuffer.Position = 0;

                var problemDetails = new ProblemDetails
                {
                    Status = exceptionMapping.StatusCode,
                    Title = exceptionMapping.Title,
                    Detail = pipelineException.Message,
                    Instance = context.Request.Path
                };

                if (exceptionMapping.ValidationErrors is not null)
                {
                    problemDetails.Extensions["errors"] = exceptionMapping.ValidationErrors;
                }

                context.Response.StatusCode = exceptionMapping.StatusCode;
                await context.Response.WriteAsJsonAsync(problemDetails, cancellationToken: context.RequestAborted);
            }

            responseBuffer.Position = 0;
            var responseBody = await new StreamReader(responseBuffer).ReadToEndAsync(context.RequestAborted);
            responseBuffer.Position = 0;
            var responseLocation = context.Response.Headers.Location.ToString();
            var responseContentType = string.IsNullOrWhiteSpace(context.Response.ContentType)
                ? null
                : context.Response.ContentType;
            var isCompletedInRepository = requestState.IsCompleted;

            try
            {
                if (!isCompletedInRepository)
                {
                    if (context.Response.StatusCode < 500)
                    {
                        await CompleteAsync(
                            key,
                            endpoint,
                            requestHash,
                            context.Response.StatusCode,
                            responseBody,
                            string.IsNullOrWhiteSpace(responseLocation) ? null : responseLocation,
                            responseContentType,
                            DateTime.UtcNow.Add(CompletedRecordTtl),
                            context.RequestAborted);
                    }
                    else
                    {
                        await DeleteAsync(key, endpoint, requestHash, context.RequestAborted);
                    }
                }
                else
                {
                    await UpdateCompletedMetadataAsync(
                        key,
                        endpoint,
                        requestHash,
                        string.IsNullOrWhiteSpace(responseLocation) ? null : responseLocation,
                        responseContentType,
                        context.RequestAborted);
                }
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception,
                    "Не удалось завершить состояние idempotency ключа {IdempotencyKey} для endpoint {Endpoint}",
                    key,
                    endpoint);
            }

            responseBuffer.Position = 0;
            await responseBuffer.CopyToAsync(originalBodyStream, context.RequestAborted);
        }
        finally
        {
            _idempotencyContextAccessor.Current = previousContext;
            context.RequestAborted = originalRequestAborted;
            leaseRenewalCts.Cancel();
            try
            {
                await leaseRenewalTask;
            }
            catch (OperationCanceledException) when (leaseRenewalCts.IsCancellationRequested)
            {
            }
            catch (Exception)
            {
            }

            context.Response.Body = originalBodyStream;
        }
    }

    private async Task<Exception?> ExecutePipelineWithLeaseGuardAsync(
        HttpContext context,
        CancellationTokenSource processingCts,
        CancellationToken originalRequestAborted,
        IdempotencyRequestState requestState,
        Task leaseRenewalTask)
    {
        Task pipelineTask;
        try
        {
            pipelineTask = _next(context);
        }
        catch (Exception exception)
        {
            return exception;
        }

        while (!pipelineTask.IsCompleted)
        {
            var completedTask = await Task.WhenAny(pipelineTask, leaseRenewalTask);
            if (completedTask == pipelineTask)
            {
                break;
            }

            if (requestState.IsCompleted)
            {
                break;
            }

            if (leaseRenewalTask.IsCanceled && originalRequestAborted.IsCancellationRequested)
            {
                try
                {
                    await pipelineTask;
                    return null;
                }
                catch (Exception pipelineException)
                {
                    return pipelineException;
                }
            }

            processingCts.Cancel();

            Exception? canceledPipelineException = null;
            try
            {
                await pipelineTask;
            }
            catch (Exception pipelineException)
            {
                canceledPipelineException = pipelineException;
            }

            if (leaseRenewalTask.IsFaulted)
            {
                if (canceledPipelineException is not null)
                {
                    return canceledPipelineException;
                }

                return new InvalidOperationException(
                    "Idempotency lease renewal failed during request processing",
                    leaseRenewalTask.Exception?.GetBaseException());
            }

            if (canceledPipelineException is not null)
            {
                return canceledPipelineException;
            }

            return new InvalidOperationException(
                "Idempotency lease was lost before request processing completed");
        }

        try
        {
            await pipelineTask;
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    private async Task<AcquireResult> WaitUntilReadyOrAcquireAsync(string key, string endpoint, string requestHash,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var existing = await GetActiveAsync(key, endpoint, DateTime.UtcNow, cancellationToken);
            if (existing is null)
            {
                var reacquire = await TryAcquireAsync(
                    key,
                    endpoint,
                    requestHash,
                    DateTime.UtcNow,
                    DateTime.UtcNow.Add(PendingLeaseTtl),
                    cancellationToken);

                if (reacquire.Kind is AcquireResultKind.Acquired or AcquireResultKind.ExistsCompleted
                    or AcquireResultKind.ExistsDifferentPayload)
                {
                    return reacquire;
                }

                await Task.Delay(WaitDelay, cancellationToken);
                continue;
            }

            if (!string.Equals(existing.RequestHash, requestHash, StringComparison.Ordinal))
            {
                return new AcquireResult(AcquireResultKind.ExistsDifferentPayload, null);
            }

            if (existing.ResponseStatusCode != PendingStatusCode)
            {
                return new AcquireResult(AcquireResultKind.ExistsCompleted, existing);
            }

            await Task.Delay(WaitDelay, cancellationToken);
        }
    }

    private async Task<AcquireResult> TryAcquireAsync(string key, string endpoint, string requestHash, DateTime createdAtUtc,
        DateTime expiresAtUtc, CancellationToken cancellationToken, bool allowRetry = true)
    {
        try
        {
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync(cancellationToken);

            await connection.ExecuteAsync(new CommandDefinition(
                IdempotencySqlQueries.InsertPending,
                new
                {
                    Id = Guid.NewGuid(),
                    Key = key,
                    Endpoint = endpoint,
                    RequestHash = requestHash,
                    ResponseStatusCode = PendingStatusCode,
                    CreatedAtUtc = createdAtUtc,
                    ExpiresAtUtc = expiresAtUtc
                },
                cancellationToken: cancellationToken));

            return new AcquireResult(AcquireResultKind.Acquired, null);
        }
        catch (SqlException exception) when (exception.Number is 2601 or 2627)
        {
            var existing = await GetAnyAsync(key, endpoint, cancellationToken);
            if (existing is null)
            {
                return new AcquireResult(AcquireResultKind.ExistsPending, null);
            }

            if (existing.ExpiresAtUtc <= DateTime.UtcNow)
            {
                await DeleteExpiredByKeyAndEndpointAsync(key, endpoint, DateTime.UtcNow, cancellationToken);

                if (allowRetry)
                {
                    return await TryAcquireAsync(
                        key,
                        endpoint,
                        requestHash,
                        createdAtUtc,
                        expiresAtUtc,
                        cancellationToken,
                        false);
                }

                return new AcquireResult(AcquireResultKind.ExistsPending, null);
            }

            if (!string.Equals(existing.RequestHash, requestHash, StringComparison.Ordinal))
            {
                return new AcquireResult(AcquireResultKind.ExistsDifferentPayload, null);
            }

            return existing.ResponseStatusCode == PendingStatusCode
                ? new AcquireResult(AcquireResultKind.ExistsPending, existing)
                : new AcquireResult(AcquireResultKind.ExistsCompleted, existing);
        }
    }

    private async Task RenewPendingLeaseLoopAsync(
        string key,
        string endpoint,
        string requestHash,
        IdempotencyRequestState requestState,
        CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(PendingLeaseRenewInterval);
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            if (requestState.IsCompleted)
            {
                return;
            }

            try
            {
                using var connection = _connectionFactory.CreateConnection();
                await connection.OpenAsync(cancellationToken);

                var affectedRows = await connection.ExecuteAsync(new CommandDefinition(
                    IdempotencySqlQueries.RenewPendingLease,
                    new
                    {
                        Key = key,
                        Endpoint = endpoint,
                        RequestHash = requestHash,
                        PendingStatusCode,
                        ExpiresAtUtc = DateTime.UtcNow.Add(PendingLeaseTtl)
                    },
                    cancellationToken: cancellationToken));

                if (affectedRows == 0)
                {
                    if (requestState.IsCompleted)
                    {
                        return;
                    }

                    throw new InvalidOperationException(
                        "Idempotency pending lease update did not affect any rows");
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception,
                    "Не удалось продлить lease idempotency ключа {IdempotencyKey} для endpoint {Endpoint}",
                    key,
                    endpoint);
                throw new InvalidOperationException(
                    "Idempotency lease renewal failed",
                    exception);
            }
        }
    }

    private async Task<IdempotencyRecord?> GetActiveAsync(string key, string endpoint, DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        return await connection.QuerySingleOrDefaultAsync<IdempotencyRecord>(new CommandDefinition(
            IdempotencySqlQueries.SelectActiveByKeyAndEndpoint,
            new
            {
                Key = key,
                Endpoint = endpoint,
                NowUtc = nowUtc
            },
            cancellationToken: cancellationToken));
    }

    private async Task<IdempotencyRecord?> GetAnyAsync(string key, string endpoint, CancellationToken cancellationToken)
    {
        using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        return await connection.QuerySingleOrDefaultAsync<IdempotencyRecord>(new CommandDefinition(
            IdempotencySqlQueries.SelectAnyByKeyAndEndpoint,
            new
            {
                Key = key,
                Endpoint = endpoint
            },
            cancellationToken: cancellationToken));
    }

    private async Task CompleteAsync(string key, string endpoint, string requestHash, int responseStatusCode, string responseBody,
        string? responseLocation,
        string? responseContentType,
        DateTime expiresAtUtc,
        CancellationToken cancellationToken)
    {
        using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await connection.ExecuteAsync(new CommandDefinition(
            IdempotencySqlQueries.Complete,
            new
            {
                Key = key,
                Endpoint = endpoint,
                RequestHash = requestHash,
                ResponseStatusCode = responseStatusCode,
                ResponseBody = string.IsNullOrWhiteSpace(responseBody) ? null : responseBody,
                ResponseLocation = responseLocation,
                ResponseContentType = responseContentType,
                ExpiresAtUtc = expiresAtUtc
            },
            cancellationToken: cancellationToken));
    }

    private async Task UpdateCompletedMetadataAsync(
        string key,
        string endpoint,
        string requestHash,
        string? responseLocation,
        string? responseContentType,
        CancellationToken cancellationToken)
    {
        using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await connection.ExecuteAsync(new CommandDefinition(
            IdempotencySqlQueries.UpdateCompletedMetadata,
            new
            {
                Key = key,
                Endpoint = endpoint,
                RequestHash = requestHash,
                ResponseLocation = responseLocation,
                ResponseContentType = responseContentType,
                PendingStatusCode
            },
            cancellationToken: cancellationToken));
    }

    private async Task DeleteAsync(string key, string endpoint, string requestHash, CancellationToken cancellationToken)
    {
        using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await connection.ExecuteAsync(new CommandDefinition(
            IdempotencySqlQueries.DeletePendingByKeyEndpointAndHash,
            new
            {
                Key = key,
                Endpoint = endpoint,
                RequestHash = requestHash,
                PendingStatusCode
            },
            cancellationToken: cancellationToken));
    }

    private async Task DeleteExpiredByKeyAndEndpointAsync(string key, string endpoint, DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await connection.ExecuteAsync(new CommandDefinition(
            IdempotencySqlQueries.DeleteExpiredByKeyAndEndpoint,
            new
            {
                Key = key,
                Endpoint = endpoint,
                NowUtc = nowUtc
            },
            cancellationToken: cancellationToken));
    }

    private static async Task<string> ReadRequestBodyAsync(HttpContext context)
    {
        context.Request.EnableBuffering();
        context.Request.Body.Position = 0;

        using var reader = new StreamReader(context.Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false,
            leaveOpen: true);
        var body = await reader.ReadToEndAsync(context.RequestAborted);

        context.Request.Body.Position = 0;
        return body;
    }

    private static string ComputeHash(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash);
    }

    private sealed class IdempotencyRecord
    {
        public string Key { get; init; } = string.Empty;

        public string Endpoint { get; init; } = string.Empty;

        public string RequestHash { get; init; } = string.Empty;

        public int ResponseStatusCode { get; init; }

        public string? ResponseBody { get; init; }

        public string? ResponseLocation { get; init; }

        public string? ResponseContentType { get; init; }

        public DateTime ExpiresAtUtc { get; init; }
    }

    private enum AcquireResultKind
    {
        Acquired = 0,
        ExistsPending = 1,
        ExistsCompleted = 2,
        ExistsDifferentPayload = 3
    }

    private sealed class AcquireResult
    {
        public AcquireResult(AcquireResultKind kind, IdempotencyRecord? record)
        {
            Kind = kind;
            Record = record;
        }

        public AcquireResultKind Kind { get; }

        public IdempotencyRecord? Record { get; }
    }
}
