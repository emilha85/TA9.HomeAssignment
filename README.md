# Support Ticket Service

Accepts support tickets and uses OpenAI to add a category, a priority and a one-sentence summary.

## Run the service

```bash
docker compose up --build
```

Open http://localhost:8080/swagger, create a ticket, and fetch it a few seconds later. You only need Docker. Without an
OpenAI key, a mock gives the answers.

## Run the tests

```bash
dotnet test
```

You need the .NET 10 SDK and a running Docker. The tests never use the real OpenAI.

## Use the real OpenAI

Set the `OPENAI_API_KEY` environment variable, or put it in a `.env` file, which Git ignores:

```
OPENAI_API_KEY=your-key
```
