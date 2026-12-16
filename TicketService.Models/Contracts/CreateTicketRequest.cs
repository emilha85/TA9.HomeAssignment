using System.ComponentModel.DataAnnotations;

namespace TicketService.Models.Contracts;

public record CreateTicketRequest
{
    private const string UrlSafeId = "^[A-Za-z0-9][A-Za-z0-9._-]*$";
    private const string NoNullCharacters = @"^[^\0]*$";

    [Required]
    [StringLength(TicketLimits.IdLength)]
    [RegularExpression(UrlSafeId, ErrorMessage = "The id must start with a letter or digit and contain only letters, digits, '.', '_' or '-'.")]
    public string Id { get; init; } = "";

    [Required]
    [StringLength(TicketLimits.SubjectLength)]
    [RegularExpression(NoNullCharacters, ErrorMessage = "The subject must not contain null characters.")]
    public string Subject { get; init; } = "";

    [Required]
    [StringLength(TicketLimits.MessageLength)]
    [RegularExpression(NoNullCharacters, ErrorMessage = "The message must not contain null characters.")]
    public string Message { get; init; } = "";
}
