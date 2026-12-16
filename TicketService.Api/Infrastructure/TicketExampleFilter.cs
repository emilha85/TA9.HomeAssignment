using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;
using TicketService.Models.Contracts;

namespace TicketService.Api.Infrastructure;

public class TicketExampleFilter : ISchemaFilter
{
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (context.Type == typeof(CreateTicketRequest) && schema is OpenApiSchema requestSchema)
        {
            requestSchema.Example = new JsonObject
            {
                ["id"] = "TCK-1001",
                ["subject"] = "Charged twice",
                ["message"] = "I see two charges for March on my card. Please refund one of them."
            };
        }
    }
}
