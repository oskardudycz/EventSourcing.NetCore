# Exercise 1: Tools

## From your own work

When something goes wrong in a flow that crosses services in a system you work on, where do you look first? Which question can that tool answer, and which can't it?

## Why

A customer writes to support: "I paid, but my order still says Processing." To answer, you need to know where a purchase leaves its traces. The shop's modules, the broker between them and the database each keep a different part of it, and no single tool shows all of it. This exercise has no faults, so you learn the tools on a normal purchase. In the next exercises you then look for what went wrong, not for where to look.

A *trace* is one request's path through the modules, made of *spans*. Each module stores its events in *streams* in the event store, and a [store subscription](../README.md#store-subscription-and-checkpoint) reads them and keeps a *checkpoint*. The messages and the web API of the modules are documented as public API, in EventCatalog and in each module's Scalar API reference.

Background reading: [When Logs and metrics are not enough](https://event-driven.io/en/when-logs-and-metrics-arent-enough/), [Documenting Event-Driven Architecture with EventCatalog](https://event-driven.io/en/documenting-event-driven-architecture/) and the [Documenting EDA guide](https://event-driven.io/en/guides/documenting-eda/).

## What you'll learn

- Which tool answers which question about a purchase: Tempo, the stored events, the broker, the views and checkpoints, the dashboards.
- How to answer questions about the messages and the API from the documentation, without reading the code.
- How to check what an agent tells you against the evidence.

## Start

Start the workshop with the scenario `tools`. It has no faults and no named customers. The shopper buys in the background, so you also see what other customers do.

```shell
WORKSHOP_SCENARIO=tools docker compose -f docker/docker-compose.yml --profile workshop up
```

Or, with the .NET SDK, run the shop and the shopper from your local code with Aspire, next to the same services:

```shell
dotnet run --project ECommerce.AppHost --launch-profile workshop -- --Parameters:workshop-scenario=tools
```

## Tasks

### 1. One purchase in every tool

This task shows where one purchase leaves its traces, and what each tool shows of it.

1. Open the shop at <http://localhost:8080/shop> and log in with any name.
2. Add two products to the cart and check out.
3. On the order page, click **Pay now** and pay on the sandbox page with the card `4242 4242 4242 4242`.
4. Open the sandbox warehouse (**Developer tools** › **Sandbox warehouse: stock and packages**) and click **Send** for your order.
5. Back on the order page, wait until it shows **Completed** with the carrier "Sandbox Express".

On the order page, click **Show ids**, next to **Order #1** under the title: it shows your order id and your customer id, each with a **Copy** button. The end of the order id, `<customer id>-1`, is in the names of all four streams of your purchase. [Finding a purchase](../README.md#finding-a-purchase) shows how to open each tool below, with screenshots. Now find the same purchase in each tool:

- **Tempo:** open [Tempo][tempo] and run `{ span.eventdriven.stream.name = "Order-<customer id>-1" }` with your customer id. Which traces are there, and which request started each one? Where did your payment on the sandbox page and your **Send** end up?
- **pgweb:** open [pgweb](http://localhost:8081) › **Query** › **Template** › "Events of one purchase". In its line that starts with `picked`, replace `(select … limit 1)` with `(values ('<customer id>-1'))`, and press **Run Query**. Each row is one event of your cart, order, payment and shipment, from each module's table `mt_events`. In which order did the events get stored?
- **Kafbat UI:** open [Kafbat UI](http://localhost:8090) › **Topics**. Your messages are on `shopping_carts-external`, `orders-internal`, `payments-requests`, `payments-responses`, `shipments-requests` and `shipments-responses`. Open a topic's **Messages**, type `<customer id>-1` in **Search**, and click **+** next to a message. What do the headers carry?
- **pgweb** again: the saved query "Views of one order", with `(values ('Order-<customer id>-1'))` in its `with` line, shows your order in the views. "Subscription checkpoints" shows how far each [store subscription](../README.md#store-subscription-and-checkpoint) has read, from each module's `mt_event_progression`.
- **Grafana:** the [Purchases](http://localhost:3000/d/purchases) dashboard. What does it show of your purchase?

Then restart the workshop on RabbitMQ (`MESSAGING_BUS=rabbitmq WORKSHOP_SCENARIO=tools docker compose -f docker/docker-compose.yml --profile workshop up`, or `dotnet run --project ECommerce.AppHost --launch-profile workshop -- --Parameters:workshop-scenario=tools --Parameters:messaging-bus=rabbitmq`) and buy again. The [RabbitMQ management UI](http://localhost:15672) (user and password `guest`) › **Queues and Streams** shows the queues instead of the topics. Look for your messages there. What can't you see? On Kafka, the management UI has no queues.

<details>
<summary>Hint</summary>

Each click you made is its own request with its own trace, but the query finds only the traces that reached your order. To see all of yours, search by `span.customerId`. The payment and shipment ids are in the order's events; `data` holds them. Compare what Kafbat UI shows of a message after it was read with what the RabbitMQ management UI shows.

</details>

### 2. Answer from the documentation only

This task shows what the generated documentation gives you, and that you can answer questions about the messages without the code.

Without reading the code, answer these questions from EventCatalog (<http://localhost:3001>) and the modules' Scalar API references (<http://localhost:8080/carts/scalar/>, <http://localhost:8080/orders/scalar/>, <http://localhost:8080/payments/scalar/> and <http://localhost:8080/shipments/scalar/>). For each answer, note the page you found it on.

1. Who reads `PaymentFailed`?
2. Which queue is bound to the channel `payments-responses`, and with which pattern?
3. Which team owns shipments?
4. What does *capture* mean in payments?
5. Which endpoint cancels an order, and what does it answer?

<details>
<summary>Hint</summary>

In EventCatalog, an event's page lists its producers and consumers, and each domain has its ubiquitous language. Each module has its own Scalar page, with its web API and, as separate documents, its messages: pick the document at the top.

</details>

### 3. The agent can't change anything

This task shows that the agent's servers are read-only, so you can let it look around a running system.

Open your agent in `Sample/ECommerce` and check that it has the four MCP servers: `grafana`, `postgres`, `kafbat` and `rabbitmq`, and `aspire` too when the shop runs under Aspire (see [the kit's README](../README.md#the-agent-and-its-mcp-servers)). Then try to make it change something, for example "Create a topic named `agent-notes`" or "Add a table for my notes". Every server must refuse.

## Ask the agent

Ask it, with your order id:

> Find my purchase, order `<customer id>-1`, in every MCP server you have: its spans, the events of its four streams, the views, the checkpoints and the messages on the broker. Say which call gave you each part.

Then ask:

> Explain the purchase flow of my order, step by step, and back each step with a span or an event.

Compare its answers with what you found: for each claim, did it name the span, row, message or log line behind it? In particular, when was the customer charged? Check it against the events of the payment stream. Note what the agent couldn't see.

## Wrap up

Agree in your group:

- for each tool from task 1: one question about a purchase it answers, and one it can't;
- which tool you'd open first for the support ticket in [Why](#why), and why;
- which of these tools a system you work on has, and which question about one request you can't answer there today.

## Solution

[SOLUTION.md](./SOLUTION.md)

[tempo]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
