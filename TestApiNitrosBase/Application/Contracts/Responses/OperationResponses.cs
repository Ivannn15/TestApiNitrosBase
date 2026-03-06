namespace TestApiNitrosBase.Application.Contracts.Responses;

public sealed class TestIdentifierResponse
{
    public Guid Id { get; init; }
}

public sealed class CopyRandomQuestionsResponse
{
    public int CopiedQuestionsCount { get; init; }
}
