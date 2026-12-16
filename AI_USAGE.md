# AI Usage

## Tools

I used **Claude Code** for the whole project: discussing the design, writing the code and tests, and running
Docker. I made the design decisions, and Claude wrote most of the code.

## What worked best

- **Design before code.** I asked for a plan first and described the flow myself: save the ticket, publish it to
  Kafka, enrich it in a consumer. We agreed on it before any code was written.
- **Small steps.** I asked for the API first, then the consumer: *"Let's first start with the happy flow, then
  we will add error handling, and then the tests."* Each step was committed separately.
- **Asking "why do I need this?"** I asked Claude to explain code I wasn't sure about, and simplified it when
  the answer didn't convince me. This removed a correlation ID, database migrations and text length limits.
- **Giving the AI real context.** The first prompt sent to OpenAI was generic. Choosing a payments app as the
  domain gave us a closed list of categories, clear priority rules and useful examples.
- **Standing rules.** No code comments, controllers instead of minimal APIs, and no unneeded classes.

## What the AI got wrong

**A queue that would not handle high load.** Claude's first plan had no message broker: a background worker would
take waiting tickets from a Postgres table. I answered: *"Using Postgres as the queue is not good enough for high
load"*, and moved the design to Kafka. The API only saves and publishes, and the consumer reads from Kafka.

**A design that could process the same ticket twice.** For retries, Claude suggested a background job that
republishes every ticket still marked `pending`. I noticed that a ticket being processed at that moment is also
`pending`, so the job would send it again for nothing. Claude agreed and suggested an extra database column to
work around it. I chose a Kafka retry topic instead, because a ticket gets there only after it has failed.

**Too much complexity.** Claude built the consumer as a separate service. I moved it into the API
process, which is simpler to run and enough for this size.

## How I checked the code

- **Reading it myself.** I read every file before it was committed, and asked Claude to explain anything that
  wasn't clear to me.
- **Automated tests.** Unit tests, and integration tests with real Postgres and Kafka and a mock OpenAI.
- **Breaking the code on purpose.** Claude removed important lines, such as publishing to the retry topic, to
  confirm that the tests fail when they should.
- **Causing real failures.** We stopped Postgres during an AI call, restarted Kafka, and made the mock OpenAI
  slow, unavailable and wrong, then checked that no ticket was lost.
- **Questioning the design.** I asked what happens with duplicates, race conditions and AI failures before
  accepting it.
