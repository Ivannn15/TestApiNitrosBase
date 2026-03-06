using System.ComponentModel.DataAnnotations;

namespace TestApiNitrosBase.Application.Contracts.Requests;

public sealed class GetTestsQuery
{
    public int PageNumber { get; init; } = 1;

    public int PageSize { get; init; } = 20;

    [StringLength(200)]
    public string? Name { get; init; }

    public List<Guid> ThemeIds { get; init; } = [];
}
