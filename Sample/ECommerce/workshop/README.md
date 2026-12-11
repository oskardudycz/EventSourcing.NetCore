# Light and dark side of event-driven architecture: the self-paced kit

The e-commerce sample shows what event-driven architecture gives you: correlation and causation ids, idempotent handlers, at-least-once delivery, dead letters, long polling, compensation, deadlines, traces, metrics and logs. This kit makes it go wrong on purpose, while it runs, so you can see what each of those does when it matters.

Each exercise starts the shop with a *scenario*. A scenario switches on faults at the edges of the system (the message bus, the event store's database, the payment provider and the warehouse) for a few *named customers*. A program called the shopper keeps buying in the shop, as people do, and plays the named customers at fixed moments. So the faults happen the same way on every machine, and the dashboards and alerts have real traffic to show.

You then find out what happened: by hand in the browser tools, and with an AI agent that reads the same data through MCP servers.

- [Light and dark side of event-driven architecture: the self-paced kit](#light-and-dark-side-of-event-driven-architecture-the-self-paced-kit)
  - [Exercises](#exercises)
  - [Working through an exercise](#working-through-an-exercise)
    - [Working on an incident](#working-on-an-incident)
  - [What you need](#what-you-need)
  - [Start the workshop](#start-the-workshop)
  - [Clean up](#clean-up)
  - [The browser tools](#the-browser-tools)
  - [Finding a purchase](#finding-a-purchase)
  - [The agent and its MCP servers](#the-agent-and-its-mcp-servers)
  - [Named customers](#named-customers)
  - [Words we use](#words-we-use)

## Exercises

Do them in this order. Each folder has a `README.md` with the exercise, and a `SOLUTION.md` with the answers and the evidence. The exercises use the same words for the same ideas; [Words we use](#words-we-use) defines them.

- **1. [Tools](./e01_tools/):** find one purchase in every tool, answer questions from the documentation only, and check what an agent tells you.
- **2. [Integration](./e02_integration/):** what each module keeps to itself and what it publishes for the others, who builds the published events and from what, and how a message and its answer find their way between modules.
- **3. [Observability](./e03_observability/):** what the dashboards, the alerts and the traces tell you about a purchase, how its messages are linked, and a purchase whose trace falls apart.
- **4. [Idempotency](./e04_idempotency/):** send duplicates and late messages yourself, and find out from evidence whether duplicates nobody noticed changed anything.
- **5. [Delivery guarantees](./e05_delivery-guarantees/):** a message that comes twice, a broker that is down while customers shop, an order that stays in Processing, and order pages that stop updating.
- **6. [Concurrency and consistency](./e06_concurrency-and-consistency/):** two tabs on one cart, and an order page that is behind what was just written.
- **7. [Ordering](./e07_ordering/):** answers that arrive in either order, a customer who cancels while answers are on their way, two consumers on one queue, and a package delivered before it was sent.
- **8. [Compensation and deadlines](./e08_compensation-and-deadlines/):** a step that fails after others succeeded, a charge refused after the package left, and a warehouse that never answers.
- **9. Events versioning** comes in a later version of the kit.
- **10. [Incidents](./e10_incidents/):** a ticket with a symptom only, for a case from the exercises above: [incident-01](./e10_incidents/incident-01/), [incident-02](./e10_incidents/incident-02/), [incident-03](./e10_incidents/incident-03/), [incident-04](./e10_incidents/incident-04/), [incident-05](./e10_incidents/incident-05/), [incident-06](./e10_incidents/incident-06/). You check the agent's answer against the evidence, with one MCP server and with all of them.
- **11. [Test-driven instrumentation](./e11_test-driven-instrumentation/):** tests that check a purchase's trace and its ids, and why one check isn't enough.

## Working through an exercise

Work in a group of two to four people if you can. Everyone runs the shop on their own machine, and the group goes through the tasks together. You can also work alone.

For each case, you answer two questions: what happened, and does anything need to change? Sometimes the shop handled the fault as it was designed to, and you explain what handled it. Sometimes something has to change, in the code, in the outside world or in what a person does, and you say what, and what it costs. Either way, you say what shows your answer: a span, a stored event, a message on the broker, a log line or a panel.

Each exercise has the same parts:

- **From your own work:** a question about a system you work on. In a group, each person answers it in a sentence or two.
- **Why:** the problem, the goal and the background. It doesn't give the answers: you find them.
- **Start:** the scenario to start, and the named customers it plays.
- **Tasks:** what to look at, and questions to answer from what you see. Each task has a hint that says where to look, if you get stuck.
- **The ticket:** a question from support or finance, answered from what you found.
- **Ask the agent:** the agent gets the same questions, and you check its answers against your evidence.
- **Wrap up:** the group agrees on its answers, and on what shows each one. If other groups did the same exercise, compare answers, and ask each other what shows them. On your own, write your answers down.
- **Solution:** read it last. It explains what happened and why, with links to the code and to the articles.

### Working on an incident

An incident has only a ticket: a symptom, a customer and a question, with no tasks and no hints. Work from the symptom inward. Find the customer's purchase in the traces, narrow it down with what the spans carry, and look at the stored events, the logs and the broker where the traces stop. A failure the shop records as an event, such as a refused payment, leaves the spans green; its error shows only in the logs. Set the time range in Grafana to include the moment the README names; if you start later, the default range shows nothing. Compare it with another customer's purchase from the same time, so you know what a normal one looks like. Before you answer, check whether it's this customer only or others too, and which alerts fire and whether they follow from the same cause. Your own requests to a customer's pages show up in the traces and logs under that customer, for you and for the agent, so don't count them as evidence. [When Logs and metrics are not enough](https://event-driven.io/en/when-logs-and-metrics-arent-enough/) walks through the same steps for a call at 2 a.m.

## What you need

- Docker, with Docker Compose. Nothing else: the shop, the shopper, the brokers, the databases, the browser tools and the MCP servers all run in containers.
- A browser.
- For the "Ask the agent" parts: Claude Code, Codex, OpenCode or Antigravity.
- Optional: the .NET 10 SDK and the [Aspire CLI](https://get.aspire.dev) (matching the AppHost's Aspire version, currently 17.0.1), if you want to run the shop from your own code with Aspire (see below) or run the tests. If the AppHost fails to build with `ASPIRE009`, update the Aspire CLI as shown in [HOWTO.md](../HOWTO.md#1-start-the-application).

Open only this sample's folder, `Sample/ECommerce`, in your terminal and in your agent. Everything the kit needs is there.

## Start the workshop

If you ran this sample before, remove its data once before the first exercise, in `Sample/ECommerce`:

```shell
docker compose -f docker/docker-compose.yml --profile all --profile workshop down -v
```

If you ran it with Aspire before, also remove the Aspire PostgreSQL volume: `docker volume ls` lists it with `postgres-db` in its name, and `docker volume rm <name>` removes it.

Each exercise names its scenario. Start it with Docker only:

```shell
WORKSHOP_SCENARIO=observability docker compose -f docker/docker-compose.yml --profile workshop up
```

Or, with the .NET SDK, run the shop and the shopper from your local code with Aspire. The AppHost starts the same services, the browser tools and the MCP servers, on the same ports, and its `workshop` launch profile runs the apps in the `Workshop` environment, with the short deadlines:

```shell
dotnet run --project ECommerce.AppHost --launch-profile workshop -- --Parameters:workshop-scenario=observability
```

Both ways use Kafka. Add `MESSAGING_BUS=rabbitmq` (Docker) or `--Parameters:messaging-bus=rabbitmq` (Aspire) to use RabbitMQ; every scenario works on both. The shop uses one broker at a time: both start, so you can switch, but only the one you chose carries the messages. The event store is PostgreSQL. The deadlines are short, so they pass within a session: a payment times out after 5 minutes, the provider holds the money for 10 minutes, a customer whose payment failed has 10 minutes to pay again, and the workers look for what is due every 15 seconds.

To switch to another scenario, stop the workshop and start it again with the new name. To start from empty databases and topics, remove the data in between:

```shell
docker compose -f docker/docker-compose.yml --profile workshop down -v
```

The first start pulls the images, which takes a few minutes. The tag of the images is in [docker/.env](../docker/.env): put a commit SHA there to run a fixed version. To build the images from your local code instead, run `docker compose -f docker/docker-compose.yml --profile workshop build` before `up`. Each published port has a variable, such as `SHOP_PORT` or `GRAFANA_PORT`, listed in [docker/docker-compose.yml](../docker/docker-compose.yml).

## Clean up

To stop the workshop, press Ctrl+C in the terminal where it runs. That stops the containers but keeps them, with their data, so the next start is quick.

To remove the containers and their network as well, keeping the images, run this in `Sample/ECommerce`:

```shell
docker compose -f docker/docker-compose.yml --profile all --profile workshop down -v --remove-orphans
```

`-v` also removes the data: the stored events, the views, the topics and the queues.

When you're done with the workshop, also remove the images it pulled and built, about 3 GB:

```shell
docker compose -f docker/docker-compose.yml --profile all --profile workshop down -v --remove-orphans --rmi all
```

If you started the shop with Aspire, stopping the AppHost with Ctrl+C stops its containers too. Aspire keeps the PostgreSQL and Kafka volumes; `docker volume ls` lists them.

Check that nothing is left with `docker compose -f docker/docker-compose.yml --profile all --profile workshop ps -a`: it should list no containers.

## The browser tools

| Tool | Address | What you find there |
| --- | --- | --- |
| The shop | <http://localhost:8080/shop> | Log in, buy, pay, cancel. **Developer tools** in the menu links to everything below |
| Developer tools: scenario and faults | <http://localhost:8080/developer-tools> | The running scenario, and the switches of the faults an exercise turns on or off. A fault that's always on, as in the incidents, has no switch |
| Sandbox payment provider | <http://localhost:8080/sandbox/payments> | Each payment's calls, and faults you switch on for one payment |
| Sandbox warehouse | <http://localhost:8080/sandbox/warehouse> | Send or reject packages, change the stock |
| Scalar | <http://localhost:8080/carts/scalar/>, <http://localhost:8080/orders/scalar/>, <http://localhost:8080/payments/scalar/>, <http://localhost:8080/shipments/scalar/> | Each module's web API, with `ETag`, `If-Match` and `If-None-Match`, and its channels and messages |
| EventCatalog | <http://localhost:3001> | Who sends and receives what, the teams, the flows and each module's language |
| Grafana | <http://localhost:3000> | Traces in Tempo, metrics in Prometheus, logs in Loki, the dashboards and the alerts |
| Tempo | [Grafana › Explore › Tempo][tempo] | Traces: search them with TraceQL, open one, read a span's attributes |
| Loki | [Grafana › Explore › Loki][loki] | The shop's log lines |
| Dashboards and alerts | [Purchases](http://localhost:3000/d/purchases), [Commands and event store](http://localhost:3000/d/eventdriven-internals), [Purchase flow](http://localhost:3000/d/purchase-flow), [alert rules](http://localhost:3000/alerting/list) | What the shop counts, and which alerts fire |
| Kafbat UI | <http://localhost:8090> | Kafka topics, messages with their headers, consumer groups and their lag |
| RabbitMQ management UI | <http://localhost:15672>, user `guest`, password `guest` | Queues, their depths, and their dead-letter queues |
| pgweb | <http://localhost:8081> | The stored events, the views and the subscriptions' checkpoints, read-only, with saved queries under **Query** › **Template** |

## Finding a purchase

Most tasks start from one purchase. These steps take you from the order page to each tool.

### The ids

Open the order page: **Orders** in the top bar, then the order; a checkout takes you there too. Under the **Order status** title, next to **Order #1**, click **Show ids**. It opens the order's ids, each with a **Copy** button; **Hide ids** closes them. Right after a checkout, while the page says "Your order is being placed", it shows the order and the customer only; once the order status shows, the payment is there too.

- **Order:** `urn:ecommerce:order:<customer id>-1`. Its end, `<customer id>-1`, also names the purchase's four streams: `urn:ecommerce:cart:<customer id>-1`, `Order-<customer id>-1`, `urn:ecommerce:payment:<customer id>-1` and `urn:ecommerce:shipment:<customer id>-1`. A payment made again with **Retry payment** adds the attempt: `urn:ecommerce:payment:<customer id>-1-2`.
- **Customer:** the id of the customer who bought. It's also in the shop's address after you log in.
- **Payment:** the id of the order's current payment.

For a named customer, the exercise gives the customer id, and the first order is `<customer id>-1`.

### Traces: Tempo

Open [Tempo][tempo]. It's Grafana's **Explore**, with Tempo and **TraceQL** already picked. Paste a query, put your id in it, and press **Run query** (or Shift+Enter).

| To find | TraceQL |
| --- | --- |
| The traces of one order | `{ span.eventdriven.stream.name = "Order-<customer id>-1" }` |
| Every trace of one customer | `{ span.customerId = "<customer id>" }` |
| Every span of one flow | `{ span.messaging.message.correlation_id = "<correlation id>" }` |
| The spans that handled one message | `{ span.messaging.message.id = "<message id>" }` |

The result is a table of traces, newest first. Click a trace id to open the trace: a tree of spans, each with its duration. Click a span to see its attributes. The time picker at the top limits the search; the links in the exercises search the last 6 hours.

![Tempo with a TraceQL query and the traces it found](../assets/workshop/tempo-search.png)

### Stored events, views and checkpoints: pgweb

[pgweb](http://localhost:8081) shows the event store's database, read-only. Each module keeps its events in its own schema: `carts_management_write`, `orders_management_write`, `payments_management_write` and `shipments_write`. Every stored event is one row of that schema's table `mt_events`:

| Column | What it holds |
| --- | --- |
| `stream_id` | the stream, such as `Order-<customer id>-1` or `urn:ecommerce:payment:<customer id>-1` |
| `version` | the event's place in its stream, from 1 |
| `seq_id` | its place among all events stored by that module |
| `type` | the event's name, such as `order_placed` |
| `id` | the event's own id. A message that this event caused has it as its `causationId` |
| `data` | what the event says, as JSON |
| `correlation_id` and `causation_id` | the ids that link it to its flow and to the message that caused it |
| `headers` | the other ids it carries, as JSON: `customerId`, `traceparent` and `baggage` |
| `timestamp` | when it was stored. Each module counts `seq_id` on its own, so the saved queries put the events of several modules in order by `timestamp` |

The views are documents in the read schemas, such as `orders_management_read`: one table per view, each row with the view's document in `data`.

You don't need to write SQL. pgweb has saved queries: open the **Query** tab, click **Template**, and pick one. It fills the editor; press **Run Query**.

![pgweb's saved queries under Template](../assets/workshop/pgweb-saved-queries.png)

Each saved query shows the newest purchase, stream, flow or order. To see yours, change one part of it, as its first comment shows with an example:

| Saved query | Shows | To see yours, replace |
| --- | --- | --- |
| Events of one purchase | the events of the cart, the order, its payments and the shipment, in the order they were stored | in the line that starts with `picked`, the `(select … limit 1)` with `(values ('<customer id>-1'))` |
| Events of one stream, with their metadata | the events of one stream | after `where stream_id =`, the `(select … limit 1)` with `'Order-<customer id>-1'` |
| Events of one correlation id | the events of one flow, from every module | after `where correlation_id =`, the `(select … limit 1)` with `'<correlation id>'` |
| Views of one order | the order's documents in the views order status, customer order, pending order and order awaiting payment | in the line that starts with `with`, the `(select … limit 1)` with `(values ('Order-<customer id>-1'))` |
| Subscription checkpoints | how far each module's [store subscriptions](#store-subscription-and-checkpoint) have read, next to the last event in that module's store | nothing |

To see all rows of a table, such as `orders_management_write.mt_doc_deadletterevent`, click it in the list on the left: pgweb opens it in **Rows**.

### Messages: Kafbat UI and the RabbitMQ management UI

On Kafka, open [Kafbat UI](http://localhost:8090) › **Topics**, click a topic, such as `payments-responses`, and open **Messages**. Type an id, such as the end of the order id, in **Search**. Click **+** next to a message to see its headers and its value. **Consumers** lists the queues, as consumer groups, with how far each is behind. The address of a topic's messages is `http://localhost:8090/ui/clusters/e-commerce/all-topics/<topic>/messages`.

On RabbitMQ, open the [management UI](http://localhost:15672), user `guest`, password `guest` › **Queues and Streams**, and click a queue. **Get messages** shows the messages still in it; keep **Ack Mode** at **Nack message requeue true**, so they stay in the queue. RabbitMQ keeps no message it already delivered.

### Logs: Loki

Open [Loki][loki]. It's Grafana's **Explore**, with Loki. Each app logs under its own service name, the same under Docker Compose and Aspire: `carts`, `orders`, `payments`, `shipments` and `gateway`. So `{service_name="orders"}` shows every log line of the orders module. To keep only the lines with some text, add a filter, such as `{service_name="orders"} |= "Subscription"`, and press **Run query**.

## The agent and its MCP servers

The workshop starts four MCP servers next to the shop. They are read-only: an agent can read, but not change anything.

| Server | What the agent reads with it | Address |
| --- | --- | --- |
| `grafana`: [Grafana MCP](https://github.com/grafana/mcp-grafana) | Traces, metrics, logs and alert rules | <http://localhost:8091/mcp> |
| `postgres`: [Postgres MCP Pro](https://github.com/crystaldba/postgres-mcp) | The stored events with their data and metadata, the views and the checkpoints, with SQL, as a read-only database user | <http://localhost:8092/sse>, and <http://localhost:8093/mcp> through a bridge |
| `kafbat`: [Kafbat UI](https://github.com/kafbat/kafka-ui)'s MCP | Kafka messages with their headers, dead-letter topics and consumer lag | <http://localhost:8090/mcp/sse>, and <http://localhost:8094/mcp> through a bridge |
| `rabbitmq`: [the RabbitMQ MCP server](https://github.com/amazon-mq/mcp-server-rabbitmq) | Queue depths and the messages still in a queue, such as dead letters | <http://localhost:8095/mcp> |

The configs also name a fifth server, `aspire`, which the agent starts with the Aspire CLI's `aspire agent mcp`. It works only when you run the shop with Aspire. It reads the AppHost's resources, their console and structured logs, and the traces. Under Docker Compose it is absent, and the agent works with the four above. The agent uses only its reading tools: the configs deny `execute_resource_command`, which changes a resource.

The sample ships a config file for each agent, so the agent connects to all of them when you open it in `Sample/ECommerce`:

- Claude Code reads [.mcp.json](../.mcp.json) and asks you to approve the project's servers. Check them with `/mcp`.
- Codex reads [.codex/config.toml](../.codex/config.toml), but only after you trust the folder. Check the servers with `/mcp`.
- OpenCode reads [opencode.json](../opencode.json). Check the servers with `opencode mcp list`.
- Antigravity discovers the workspace plugin in [.agents/plugins/ecommerce-workshop/mcp_config.json](../.agents/plugins/ecommerce-workshop/mcp_config.json). Check the servers under **Additional Options (...) > MCP Servers**.

Codex, OpenCode and Antigravity speak only Streamable HTTP, and Postgres MCP Pro and Kafbat UI only SSE, so their configs go through the two bridges. Claude Code connects to both directly.

The agent also reads the sample's instructions, `AGENTS.md` in `Sample/ECommerce` (Claude Code through `CLAUDE.md`): what the sample is, where the documentation is, and how to use each server. You don't need to explain the sample to it.

The agent reads the same data as you, from all four servers. Its answers can still contain claims that no data backs. So each exercise works in this order:

1. Find the evidence yourself first, in the browser tools. You then know what the answer looks like and where it lives.
2. Ask the agent the exercise's question. Don't tell it what you found.
3. Check each of its claims: which span, row, record or log line backs it? A claim without evidence is a guess, however well written.
4. Read `SOLUTION.md` last. For each question, it says what each server can show, and the facts to check the agent's answer against.

If you changed a port with its variable, for example `GRAFANA_MCP_PORT`, change it in your agent's config file too. Run your agent on your machine, next to the browser: the configs connect to `localhost`, which inside a dev container is the container itself.

## Named customers

A scenario's faults hit only its named customers. Each exercise lists its named customers with their ids, which are the same on every machine, and when the shopper plays them after it starts. Everybody else, you included, shops normally. A customer's first order is `urn:ecommerce:order:<customer id>-1`, its payment `urn:ecommerce:payment:<customer id>-1` and its shipment `urn:ecommerce:shipment:<customer id>-1`. Their streams in the event store are `Order-<customer id>-1`, `urn:ecommerce:payment:<customer id>-1` and `urn:ecommerce:shipment:<customer id>-1`. A customer who buys again gets `-2`, `-3` and so on. In the paths of the shop and the web API, an order is `<customer id>-1`, without `urn:ecommerce:order:`, for example `/customers/<customer id>/orders/<customer id>-1`.

Your own customer id is in the shop's address after you log in, for example `/shop/customers/<your customer id>/products`. Each login gets a new random id.

## Words we use

The exercises use these words, each in one meaning. When an exercise uses one, it links here.

### At-least-once delivery

The broker or a forwarder delivers a message again until it knows it was handled, so a message is never lost and sometimes comes twice. "Duplication in distributed systems is not a bug; it is an expected side effect of ensuring reliability and fault tolerance." Exactly-once *delivery* isn't on offer; exactly-once *processing* is what you build from at-least-once delivery and [idempotent handling](#idempotent-handling). Read [Deduplication in Distributed Systems](https://event-driven.io/en/deduplication-in-distributed-systems/) and [Outbox, Inbox patterns and delivery guarantees explained](https://event-driven.io/en/outbox_inbox_patterns_and_delivery_guarantees_explained/).

### Idempotent handling

Handling the same message again leaves the same state, so a copy changes nothing: a payment authorization that arrives twice still holds the money once. Read [Idempotent Command Handling](https://event-driven.io/en/idempotent_command_handling/) and the [Idempotency guide](https://event-driven.io/en/guides/idempotency/).

### Predictable ids

Ids that a module can compute from what it already knows, before the record exists, instead of drawing a random one. Every module that knows the inputs gets the same id. Read [Predictable Identifiers: Enabling True Module Autonomy](https://event-driven.io/en/predictable-identifiers-enabling/).

### Correlation id and causation id

Every message carries its own id, a *correlation id* shared by everything one action caused, such as one click on **Check out**, and a *causation id*, the id of the message that caused it. Read [Set up OpenTelemetry with Event Sourcing and Marten](https://event-driven.io/en/set_up_opentelemetry_wtih_event_sourcing_and_marten/).

### Trace context

The `traceparent` header that OpenTelemetry passes along with a request or a message, so the spans of one request across modules join one trace in Tempo. In the shop, every HTTP request starts a new trace, so a purchase has at least two: the cart's checkout and **Pay now**. A command from outside the shop, such as the provider's or the warehouse's answer or a worker's timeout, joins the trace of the last event in the stream it changes. The request that brought it has a trace of its own, with only that request in it. Read [Set up OpenTelemetry with Event Sourcing and Marten](https://event-driven.io/en/set_up_opentelemetry_wtih_event_sourcing_and_marten/) and [When Logs and metrics are not enough](https://event-driven.io/en/when-logs-and-metrics-arent-enough/).

### Outbox pattern

The outbox pattern stores the state change and the message to publish in one transaction, and publishes later, so an unreachable broker loses nothing. Read [Outbox, Inbox patterns and delivery guarantees explained](https://event-driven.io/en/outbox_inbox_patterns_and_delivery_guarantees_explained/).

### Store subscription and checkpoint

A store subscription is a named reader of a module's event store, run by Marten's async daemon, such as `MartenEventPublisher:All`, which hands each stored event to the module's handlers and forwarders, or `shopping-carts-external:All` in the carts module. Its *checkpoint* is a row in that module's `mt_event_progression`: the subscription's `name` and the `seq_id` of the last event it handled, in `last_seq_id`. A subscription whose handler fails tries the event again. If the failure may go away, such as a lost connection or an unreachable broker, it keeps trying; if it happens the same way every time, such as data the database refuses or an event that can't be read, it sets the event aside as a [dead letter](#dead-letter) after three attempts. Each try has its own `handle <event type>` span in [Tempo][tempo].

A *view* is a document that the pages and the web API read, such as the order status behind an order's page and the customer order behind a customer's list of orders. In this sample, Marten updates most views *inline*: in the same transaction that appends the events, not in a store subscription. So such a view is never behind its own module's events, and a change to it that the database refuses also undoes the append. The order status is different: the store subscription `order-statuses` updates it after the events are stored. It can be a moment behind, and an event it can't write is set aside as a [dead letter](#dead-letter) while the order's events stay stored. Read [Checkpointing the message processing](https://event-driven.io/en/checkpointing_message_processing/).

### Retry policy

What the shop does when handling fails: whether it tries again, how many times, how long it waits between tries, and what happens after the last one. Each place that can fail has its own policy, picked by what a failure there means.

| What fails | Tries | Wait between tries | After the last try | Where you see it |
| --- | --- | --- | --- | --- |
| A command's append, because another writer appended to the stream first | 3 | none | the conflict goes back to the caller: `412 Precondition Failed` for a web request, a failed handler for a message | one `command.handle` span per try in [Tempo][tempo]; **Append conflicts** on the [Purchases](http://localhost:3000/d/purchases) dashboard |
| A command sent with the version the client read, in `If-Match` | 1 | none | `412 Precondition Failed`; the client reads again | the `command.handle` span; **Append conflicts** |
| A message handler on a queue | 3 | 1 to 1.5 seconds, then 2 to 2.5 seconds | the message goes to the queue's [dead letters](#dead-letter), `<queue>-dlt` on Kafka, `<queue>-dlq` on RabbitMQ | one `handle` span per try; **Dead letters** on the dashboard and in the [alert rules](http://localhost:3000/alerting/list) |
| A message that can't be read | 1 | none | the dead letters, at once | **Dead letters** |
| A [store subscription](#store-subscription-and-checkpoint)'s handler, with a failure that may go away, such as a lost connection or an unreachable broker | until it works | about 1 second, growing to at most 2 seconds, with jitter | none: after 3 attempts, `eventdriven.subscription.failed` is 1 and the log says "is failed after 3 attempts; it keeps retrying the event" | **Subscription lag** on the dashboard and the **Views falling behind** alert, both from the subscriptions' lag; [Loki][loki] |
| A store subscription's handler, with a failure that happens the same way every time, such as data the database refuses or an event that can't be read | 3 | as above | the event goes to the module's `mt_doc_deadletterevent`, and the subscription goes on with the next one | **Dead letters**; the table in [pgweb](http://localhost:8081) |
| A web API read of a view that doesn't have the order yet | for up to 1 second | 10 milliseconds, growing to 50, with jitter | `404 Not Found`; the client asks again | the time each call takes |

The wait grows with each try, and the *jitter*, a random part of the wait, keeps many failing readers from trying again at the same moment. A conflict has no wait: it already says that the stream has changed, so reading it again at once gets the new state. A command sent with `If-Match` isn't retried, because the person decided on the version they saw; trying again on a newer one would decide for them. A message on a queue goes to the dead letters after its tries, so the messages behind it get through. An event of a store subscription keeps its order, so skipping it would break that order; the subscription keeps trying, unless the failure happens the same way every time.

Two policies can stack. A command from a message that still conflicts after its 3 tries fails the message handler, and the queue's policy tries the whole message again, after its wait.

The numbers are settings: `Messaging:Retry:InitialInterval` for the queues, read in [KafkaMessageBusOptions.cs](../../../Core.Kafka/Messaging/KafkaMessageBusOptions.cs) and [RabbitMQMessageBusOptions.cs](../../../Core.RabbitMQ/Messaging/RabbitMQMessageBusOptions.cs), `SubscriptionRetryInterval` in [MartenConfig.cs](../../../Core.Marten/MartenConfig.cs), and `LongPolling:Deadline` in each module's `appsettings.json`, such as [Orders.Api/appsettings.json](../Orders/Orders.Api/appsettings.json). All retries use [Polly](https://www.pollydocs.org/strategies/retry.html). In the code:

- the command handler's retry on conflicts is in [CommandHandler.cs](../../../Core.Marten/Commands/CommandHandler.cs);
- the waits of the queues are in [RetryBackOff.cs](../../../Core/Messaging/RetryBackOff.cs), and the choice between trying again and the dead letters at once in [MessageFailureStrategy.cs](../../../Core/Messaging/MessageFailureStrategy.cs);
- on Kafka, the retries and the dead-letter topic are in [KafkaMessageBus.cs](../../../Core.Kafka/Messaging/KafkaMessageBus.cs), and on RabbitMQ the retries and the dead-letter queue in [RabbitMQMessageBus.cs](../../../Core.RabbitMQ/Messaging/RabbitMQMessageBus.cs);
- a store subscription decides between trying again and the dead letters, and waits, in [MartenEventPublisher.cs](../../../Core.Marten/Subscriptions/MartenEventPublisher.cs);
- the web API's reads of a view retry in [LongPolling.cs](../../../Core/Projections/LongPolling.cs).

Read [Requeuing Roulette in Event-Driven Architecture and Messaging](https://event-driven.io/en/requeuing_roulette_in_messaging/) and [Long-polling, how to make our async API synchronous](https://event-driven.io/en/long_polling_and_eventual_consistency/).

### Channel, queue and routing key

A *channel* is where a module publishes messages, such as `payments-responses`. A *queue* is where a module receives them, such as `orders-payments-responses`: it is bound to a channel with a pattern of routing keys. Each message gets a *routing key*, a dotted text such as `ecommerce.order.<customer id>-1`, and a queue gets the messages whose key matches its pattern: `*` matches one word, `#` any number of words. On Kafka, a channel is a topic and a queue a consumer group; on RabbitMQ, a channel is a topic exchange and a queue a queue bound to it. Read [Predictable Identifiers: Enabling True Module Autonomy](https://event-driven.io/en/predictable-identifiers-enabling/).

### Dead letter

A message that failed every retry, moved aside to its own queue or topic, `<queue>-dlt` on Kafka and `<queue>-dlq` on RabbitMQ. A store subscription sets aside an event that fails the same way on every attempt, such as data the database refuses, as a document in its module's `mt_doc_deadletterevent`, and goes on. It's only useful if someone watches it and handles what lands there. Read [On rebuilding read models, Dead-Letter Queues and Why Letting Go is Sometimes the Answer](https://event-driven.io/en/rebuilding_read_models_skipping_events/) and [Requeuing Roulette in Event-Driven Architecture and Messaging](https://event-driven.io/en/requeuing_roulette_in_messaging/).

### Our facts and their rumours

An event a module stored itself is a fact for it: an *internal event*. What another module or an outside system tells it is a rumour: "The events from external systems are rumours at best. We need to interpret them to make them (our) facts." What a module publishes for the others is an *external event*. Read [Dealing with Race Conditions in Event-Driven Architecture with Read Models](https://event-driven.io/en/dealing_with_race_conditions_in_eda_using_read_models/) and [Internal and external events, or how to design event-driven API](https://event-driven.io/en/internal_external_events/).

### Summary event

An external event that carries the result of many internal ones, so readers don't have to rebuild it from the steps: one `PaymentFailed` for the several ways a payment can fail. Read [Internal and external events, or how to design event-driven API](https://event-driven.io/en/internal_external_events/) and [Events should be as small as possible, right?](https://event-driven.io/en/events_should_be_as_small_as_possible/).

### Revision and global position

The *revision* of a record is a number that grows by one with each change of that record, such as the version of one order's stream. The *global position* orders events across all streams of one store: in this sample, the `seq_id` of `mt_events`, counted by each module on its own. Global positions are "useful for knowing the order of things", but "they're monotonic but may have gaps". Read [Handling Events Coming in an Unknown Order](https://event-driven.io/en/strict_ordering_in_event_handling/) and [Let's talk about positions in event stores](https://event-driven.io/en/lets_talk_about_positions_in_event_stores/).

### Queue order and processing order

"We actually have two orders in messaging systems": the order in which messages were put into a queue, and the order in which they were processed. With one consumer per queue they are the same. With more consumers, or when a failed message is put back, they differ. Between two queues there is no order at all: "you won't get any ordering guarantee between different queues" ([Dealing with Race Conditions in Event-Driven Architecture with Read Models](https://event-driven.io/en/dealing_with_race_conditions_in_eda_using_read_models/)). Read [Requeuing Roulette in Event-Driven Architecture and Messaging](https://event-driven.io/en/requeuing_roulette_in_messaging/) and the [Events Ordering guide](https://event-driven.io/en/guides/events-ordering/).

### Causally related messages

Messages where one only makes sense after the other: a deposit only after the account was opened, a payment's capture only after its authorization. The article calls them *causally correlated*. Messages that aren't causally related can be processed in any order and in parallel. Read [Requeuing Roulette in Event-Driven Architecture and Messaging](https://event-driven.io/en/requeuing_roulette_in_messaging/).

### Grouping key

The value that keeps causally related messages together and in order, while different groups run in parallel, such as an order id: the message group id in SQS FIFO, the session in Azure Service Bus, the record key in Kafka. Grouping costs throughput: "A slow task in one group delays all subsequent tasks in that group." Read [Ordering, Grouping and Consistency in Messaging systems](https://event-driven.io/en/ordering-grouping-and-consistency/).

[tempo]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[loki]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22loki%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22loki%22%2C%22uid%22%3A%22loki%22%7D%2C%22query%22%3A%22%7Bservice_name%3D%5C%22orders%5C%22%7D%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
