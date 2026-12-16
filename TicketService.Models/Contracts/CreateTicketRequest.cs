using System.ComponentModel.DataAnnotations;

namespace TicketService.Models.Contracts;

public record CreateTicketRequest
{
    private const int MaxIdLength = 128;

    [Required]
    [StringLength(MaxIdLength)]
    public string Id { get; init; } = "";

    [Required]
    public string Subject { get; init; } = "";

    [Required]
    public string Message { get; init; } = "";
}
