using System.Text.Json;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace TicketService.DB;

public class SnakeCaseEnumConverter<TEnum>() : ValueConverter<TEnum, string>(
    value => ToSnakeCase(value),
    text => FromSnakeCase(text))
    where TEnum : struct, Enum
{
    private static string ToSnakeCase(TEnum value) =>
        JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());

    private static TEnum FromSnakeCase(string text) =>
        Enum.Parse<TEnum>(text.Replace("_", ""), ignoreCase: true);
}
