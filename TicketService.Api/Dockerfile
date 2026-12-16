FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY TicketService.Models/TicketService.Models.csproj TicketService.Models/
COPY TicketService.DB/TicketService.DB.csproj TicketService.DB/
COPY TicketService.EnrichmentConsumer/TicketService.EnrichmentConsumer.csproj TicketService.EnrichmentConsumer/
COPY TicketService.Api/TicketService.Api.csproj TicketService.Api/
RUN dotnet restore TicketService.Api
COPY TicketService.Models TicketService.Models
COPY TicketService.DB TicketService.DB
COPY TicketService.EnrichmentConsumer TicketService.EnrichmentConsumer
COPY TicketService.Api TicketService.Api
RUN dotnet publish TicketService.Api --no-restore -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "TicketService.Api.dll"]
