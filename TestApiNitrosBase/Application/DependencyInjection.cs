using Microsoft.Extensions.DependencyInjection;
using TestApiNitrosBase.Application.Abstractions;
using TestApiNitrosBase.Application.Services;

namespace TestApiNitrosBase.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ITestService, TestService>();
        return services;
    }
}
