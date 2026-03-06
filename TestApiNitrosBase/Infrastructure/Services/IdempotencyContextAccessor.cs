using System.Threading;
using TestApiNitrosBase.Application.Abstractions;
using TestApiNitrosBase.Application.Common.Idempotency;

namespace TestApiNitrosBase.Infrastructure.Services;

public sealed class IdempotencyContextAccessor : IIdempotencyContextAccessor
{
    private static readonly AsyncLocal<IdempotencyRequestContext?> CurrentContext = new();

    public IdempotencyRequestContext? Current
    {
        get => CurrentContext.Value;
        set => CurrentContext.Value = value;
    }
}
