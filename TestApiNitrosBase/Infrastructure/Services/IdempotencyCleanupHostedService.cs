using Dapper;
using Microsoft.Extensions.Hosting;
using TestApiNitrosBase.Infrastructure.Data;
using TestApiNitrosBase.Infrastructure.Sql;

namespace TestApiNitrosBase.Infrastructure.Services;

public sealed class IdempotencyCleanupHostedService : BackgroundService
{
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);

    private readonly ISqlConnectionFactory _connectionFactory;
    private readonly ILogger<IdempotencyCleanupHostedService> _logger;

    public IdempotencyCleanupHostedService(
        ISqlConnectionFactory connectionFactory,
        ILogger<IdempotencyCleanupHostedService> logger)
    {
        _connectionFactory = connectionFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await CleanupAsync(stoppingToken);

        using var timer = new PeriodicTimer(CleanupInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await CleanupAsync(stoppingToken);
        }
    }

    private async Task CleanupAsync(CancellationToken cancellationToken)
    {
        try
        {
            _logger.LogInformation("Запущена фоновая очистка просроченных записей idempotency");
            using var connection = _connectionFactory.CreateConnection();
            await connection.OpenAsync(cancellationToken);

            var deletedRows = await connection.ExecuteAsync(new CommandDefinition(
                IdempotencySqlQueries.DeleteAllExpired,
                new { NowUtc = DateTime.UtcNow },
                cancellationToken: cancellationToken));

            if (deletedRows > 0)
            {
                _logger.LogInformation("Удалено {DeletedRows} просроченных записей idempotency", deletedRows);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogInformation("Остановка фоновой очистки просроченных записей idempotency");
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Не удалось очистить просроченные записи idempotency");
        }
    }

}
