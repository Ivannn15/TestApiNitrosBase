using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TestApiNitrosBase.Application.Abstractions;
using TestApiNitrosBase.Infrastructure.Data;
using TestApiNitrosBase.Infrastructure.Repositories;
using TestApiNitrosBase.Infrastructure.Services;

namespace TestApiNitrosBase.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IIdempotencyContextAccessor, IdempotencyContextAccessor>();
        services.AddSingleton<ISqlConnectionFactory, SqlConnectionFactory>();
        services.AddScoped<ITestRepository, TestRepository>();
        services.AddHostedService<IdempotencyCleanupHostedService>();
        return services;
    }
}
