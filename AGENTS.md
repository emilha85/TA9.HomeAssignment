# Guide for AI agents

A .NET 10 service that accepts support tickets and enriches them with OpenAI. Read `DESIGN.md` before changing how it
works.

## Commands

| Task                         | Command                                                  |
|------------------------------|----------------------------------------------------------|
| Run everything               | `docker compose up --build`                              |
| Run all tests (needs Docker) | `dotnet test`                                            |
| Run fast tests only          | `dotnet test TicketService.Api.UnitTests`                |
|                              | `dotnet test TicketService.EnrichmentConsumer.UnitTests` |

A change is done when the build has no warnings and all tests pass.

## Where things go

- `TicketService.Api`: controllers and publishing to Kafka
- `TicketService.EnrichmentConsumer`: the Kafka consumer, the OpenAI call and its error handling, all running inside
  the API process
- `TicketService.DB`: everything that touches Postgres
- `TicketService.Models`: entities, enums, interfaces, and the API and Kafka contracts

## Safety

- An AI failure must never lose a ticket or show the customer an error.
- Never log ticket text, and never commit a key.
- Enrich only `pending` tickets, because Kafka can deliver a message twice.

## Tests

- Every behaviour change needs a test. For a bug, first write a test that fails because of it.
- Name tests by situation and result, for example `FinishedTicket_IsSkipped`.
- Mock interfaces in unit tests. Use real Postgres and Kafka containers in integration tests, never an in-memory
  database.
- Don't delete or weaken a test to make it pass.
- Say clearly what you didn't test.

## Logs and alerts

- Write logs that help someone act: what happened, to which ticket ID, why, and what happens next.
- Use `Information` for a success, `Warning` for a problem that is retried, and `Error` when someone must look at it.
- Use named values, such as `{TicketId}`, so logs can be searched.
- There are no alerts yet. When you add a new kind of failure, log it clearly and suggest an alert for it. The most
  important ones are failed tickets, messages in `tickets.dead-letter`, and tickets that stay `pending` too long.

## When you change something

- **Categories:** change `TicketCategory` and describe the value in `EnrichmentPrompt`. Don't rename existing values,
  because they are saved in the database.
- **Kafka topics:** add them to `docker-compose.yml` and `TicketApiFixture`. They are not created automatically.
- **Projects:** add a new project that the API uses to its `Dockerfile` too.
- **AI failures:** add a case to `openai-mock/mappings` and a test in `EnrichmentTests`. Docker and the tests share this
  mock. Tests must never call the real OpenAI.

## Git

Write short, clear commit messages. Commit or push only when asked. Ask before changing the API or the Kafka message.
