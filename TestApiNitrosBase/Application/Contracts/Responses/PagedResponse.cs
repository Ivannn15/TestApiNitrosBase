namespace TestApiNitrosBase.Application.Contracts.Responses;

public sealed class PagedResponse<TItem>
{
    public int PageNumber { get; init; }

    public int PageSize { get; init; }

    public int TotalCount { get; init; }

    public IReadOnlyCollection<TItem> Items { get; init; } = Array.Empty<TItem>();
}
