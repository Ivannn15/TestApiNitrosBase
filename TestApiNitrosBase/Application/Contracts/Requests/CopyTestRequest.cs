using System.ComponentModel.DataAnnotations;

namespace TestApiNitrosBase.Application.Contracts.Requests;

public sealed class CopyTestRequest
{
    [Required]
    [StringLength(200, MinimumLength = 1)]
    public string NewName { get; init; } = string.Empty;
}
