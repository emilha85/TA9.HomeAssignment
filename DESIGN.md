# Design

## How it works

```mermaid
flowchart LR
    Client -->|POST / GET| API
    API -->|publish| Kafka
    Kafka -->|read| Consumer
    Consumer -->|ask| OpenAI
    API -->|save ticket| Postgres[(Postgres)]
    Consumer -->|save result| Postgres
```

**API.** `POST /v1/tickets` saves the ticket as `pending`, publishes `NewTicketArrived` to Kafka and answers without
waiting for the AI. `GET /v1/tickets/{id}` returns the ticket. Its enrichment is empty until the AI has answered.

**Why Kafka.** We expect a high volume of tickets with busy periods. Kafka holds the waiting tickets, so a slow AI
doesn't slow down customers. A Postgres table as the queue would be simpler, but not good enough for high load.

**Kafka message.** The key and a header hold the ticket identifier, and the payload holds the subject and message.

**Consumer.** The enrichment runs in a Kafka consumer, which is a .NET `BackgroundService` inside the API process, so
there is only one service to run. There are two of them, with the same code:

- one reads new tickets from `tickets.new-ticket-arrived`
- one reads failed tickets from `tickets.enrichment-retry`, and waits until each one is due

The consumer tells Kafka that a message is done only after the result is saved or the message is moved to another topic.
If the service stops in the middle, Kafka delivers the message again. The consumer skips tickets that are no longer
`pending`, so a message that arrives twice is safe.

**OpenAI.** The request includes a JSON schema with the allowed categories and priorities. The answer is still checked
before it is saved.

## Error handling

The customer never gets an error because of the AI. Each OpenAI call has a 30-second limit and up to 3 quick attempts.
After that:

| Problem                             | What happens                               |
|-------------------------------------|--------------------------------------------|
| OpenAI is slow, down or limiting us | Retry topic, tried again every 5 minutes   |
| OpenAI gives an invalid answer      | Marked as `failed`                         |
| Still failing after about a day     | Marked as `failed`                         |
| Message can't be read               | Dead-letter topic                          |
| Postgres is down                    | The message stays in Kafka until it's back |

## Questions and assumptions

### 1. What kind of tickets are these?

- **Assumption:** tickets of a payments app. I chose nine fixed categories, such as payments, cards and fraud, and
  four priorities based on the impact on the customer and not on the tone.
- **If different:** another business needs only a new list and new instructions for the AI. If support managers must
  change categories themselves, I would move the list to the database.

### 2. Can a ticket be updated after it was created?

- **Assumption:** no. Sending the same identifier again returns 200 and keeps the original ticket. This also means I
  don't need to process events of the same ticket in order.
- **If different:** the main question is what to show between the update and its new enrichment: the old enrichment,
  which may be wrong, or nothing. I would show the old one marked as outdated. Each update would get a version number,
  and a result would be saved only if it belongs to the latest version. Otherwise a late retry could overwrite a newer
  result.

### 3. Is the cost or the latency of the enrichment more important?

This is a business decision, because calling the AI for every ticket can be expensive at high volume.

- **Assumption:** low latency. Each ticket gets its own call, and I use a low-cost model.
- **If different:** I would send several tickets in one call. It costs less, because the instructions are sent only
  once, but the enrichment latency grows, because each ticket waits for its batch to fill. One bad answer could also
  affect the whole batch. Urgent tickets would suffer most, and we don't know which ones are urgent before the AI
  reads them.

### 4. What should happen when the AI keeps failing?

- **Assumption:** a late enrichment is better than none. I retry every 5 minutes for about a day, then mark the
  ticket as failed. An invalid answer is tried three times and then marked as failed.
- **If different:** if the support team can't wait, I would send the ticket to a person sooner, or use a second AI
  provider as a backup.

### 5. How does the client learn that the enrichment is ready?

- **Assumption:** the client fetches the ticket again. Until then the enrichment is empty, and the client can't see
  whether it is pending or failed. The status is only in the database.
- **If different:** I would add the status to the response, which is a small change, or notify the client with a
  webhook.

### 6. Must every ticket be enriched, even if Kafka is down when it is created?

- **Assumption:** the ticket itself must never be lost, but a rare missing enrichment is acceptable. The ticket is
  saved first, and publishing is tried three times. If Kafka is still down, the ticket stays without enrichment.
- **If different:** I would add an outbox. The ticket and its event would be saved together in Postgres, and a
  background job would publish the event when Kafka is back.

## What is not implemented

**Described here, but not built:**

- Updating a ticket, with version numbers
- Sending several tickets to the AI in one call
- The enrichment status in the response, or a webhook when it is ready
- The outbox for when Kafka is down
- A second AI provider as a backup

**Left out on purpose, to keep the solution small:**

- A separate service for the consumer. It runs inside the API process.
- Login and permissions
- A limit on the length of a ticket

**Needed before production:**

- **Privacy:** remove card numbers and personal details before sending text to OpenAI.
- **Security:** authentication, encrypted connections and a proper place for secrets.
- **No missed enrichments:** the outbox, and a way to run failed and dead-letter tickets again.
- **Graceful shutdown:** finish the current ticket before stopping. Today its AI call is cancelled, and the ticket is
  processed again after the restart, so nothing is lost but we may pay for the call twice.
- **Monitoring:** alerts on failed tickets, waiting messages, OpenAI errors and cost.
- **Scale:** several Kafka brokers, a Postgres backup, and enriching more than one ticket at a time.
- **Delivery:** a pipeline that runs the tests and deploys, and database migrations.

## Next phase with three engineers

One engineer would work on reliability: the outbox and running failed tickets again. One would work on the AI: answer
quality, privacy and cost. One would work on the platform: login, deployment and monitoring. We would first agree on the
API and the Kafka message, because all three depend on them.
