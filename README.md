# TA9.HomeAssignment

Support ticket service with AI enrichment.

## Projects

| Project                              | Purpose                                                        |
|--------------------------------------|----------------------------------------------------------------|
| `TicketService.Api`                  | Accepts tickets, publishes events and returns tickets          |
| `TicketService.DB`                   | Postgres access: context, repository and table definitions     |
| `TicketService.Models`               | Entities, enums, interfaces, request/response and Kafka models |
| `TicketService.Api.UnitTests`        | Fast tests with no external services                           |
| `TicketService.Api.IntegrationTests` | Tests against real Postgres and Kafka containers               |

## Run everything in Docker

```bash
docker compose up --build
```

Swagger: http://localhost:8080/swagger

## See the published Kafka messages

```bash
docker compose exec kafka /opt/kafka/bin/kafka-console-consumer.sh --bootstrap-server localhost:9092 --topic tickets.new-ticket-arrived --from-beginning --formatter-property print.headers=true --formatter-property print.key=true
```

## Database

The tables are defined in `TicketService.DB/schema.sql`. Postgres runs the script only when its data volume is empty.
After changing it, recreate the database, which deletes all tickets:

```bash
docker compose down -v
```

## Run the API locally

```bash
docker compose up -d postgres kafka-topics
```

```bash
dotnet run --project TicketService.Api
```

Stop the `api` container first, because both use port 8080.

## Run the tests

```bash
dotnet test TicketService.Api.UnitTests
```

The integration tests need Docker running. They start their own temporary Postgres and Kafka containers:

```bash
dotnet test TicketService.Api.IntegrationTests
```
