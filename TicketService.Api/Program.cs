using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using TicketService.Api.Infrastructure;
using TicketService.Api.Messaging;
using TicketService.DB;
using TicketService.EnrichmentConsumer;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddTicketDatabase(builder.Configuration);
builder.Services.AddTicketEventPublisher(builder.Configuration);
builder.Services.AddTicketEnrichment(builder.Configuration);
builder.Services.AddControllers().AddJsonOptions(options =>
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower)));
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks().AddDbContextCheck<TicketDbContext>();
builder.Services.AddSwaggerGen(options => options.SchemaFilter<TicketExampleFilter>());

var app = builder.Build();

app.StartTicketEventPublisher();
app.WarnIfEnrichmentIsDisabled();

app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = exception => exception switch
    {
        BadHttpRequestException badRequest => badRequest.StatusCode,
        _ when DatabaseErrors.IsUnavailable(exception) => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status500InternalServerError
    }
});
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready");

app.Run();
