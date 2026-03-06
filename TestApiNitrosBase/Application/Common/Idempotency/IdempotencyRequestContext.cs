namespace TestApiNitrosBase.Application.Common.Idempotency;

public sealed record IdempotencyRequestContext(
    string Key,
    string Endpoint,
    string RequestHash,
    string PathBase,
    IdempotencyRequestState State);

public sealed class IdempotencyRequestState
{
    private int _isCompleted;

    public bool IsCompleted
    {
        get => Interlocked.CompareExchange(ref _isCompleted, 0, 0) == 1;
    }

    public void MarkCompleted()
    {
        Interlocked.Exchange(ref _isCompleted, 1);
    }
}
