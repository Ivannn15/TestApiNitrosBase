using System.ComponentModel.DataAnnotations;

namespace TestApiNitrosBase.Application.Contracts.Requests;

public sealed class CopyRandomQuestionsRequest
{
    [Required]
    public Guid SourceTestId { get; init; }

    [Required]
    public Guid DestinationTestId { get; init; }

    [Range(1, int.MaxValue)]
    public int QuestionsCount { get; init; }
}
