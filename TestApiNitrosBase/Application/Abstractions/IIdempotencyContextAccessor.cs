using TestApiNitrosBase.Application.Common.Idempotency;

namespace TestApiNitrosBase.Application.Abstractions;

public interface IIdempotencyContextAccessor
{
    IdempotencyRequestContext? Current { get; set; }
}
