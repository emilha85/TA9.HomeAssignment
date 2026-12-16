using System.ComponentModel.DataAnnotations;
using TicketService.Models.Contracts;

namespace TicketService.Api.UnitTests;

public class CreateTicketRequestTests
{
    private static readonly CreateTicketRequest Valid = new() { Id = "TCK-1", Subject = "Subject", Message = "Message" };

    [Fact]
    public void CompleteRequest_IsValid() => Assert.Empty(InvalidFields(Valid));

    [Fact]
    public void LongSubjectAndMessage_AreValid() =>
        Assert.Empty(InvalidFields(Valid with { Subject = new string('s', 5_000), Message = new string('m', 100_000) }));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void BlankFields_AreInvalid(string? blank) =>
        Assert.Equal(
            ["Id", "Message", "Subject"],
            InvalidFields(new CreateTicketRequest { Id = blank!, Subject = blank!, Message = blank! }));

    [Theory]
    [InlineData(128, true)]
    [InlineData(129, false)]
    public void Id_IsLimitedTo128Characters(int length, bool isValid) =>
        Assert.Equal(isValid, InvalidFields(Valid with { Id = new string('x', length) }).Length == 0);

    private static string[] InvalidFields(CreateTicketRequest request)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);
        return results.SelectMany(result => result.MemberNames).Distinct().Order().ToArray();
    }
}
