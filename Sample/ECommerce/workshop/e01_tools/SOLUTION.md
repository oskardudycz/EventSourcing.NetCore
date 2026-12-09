# Exercise 1: Tools, the solution

Words from the kit's list used here: [correlation id and causation id](../README.md#correlation-id-and-causation-id), [trace context](../README.md#trace-context), [store subscription and checkpoint](../README.md#store-subscription-and-checkpoint), [revision and global position](../README.md#revision-and-global-position).

## 1. One purchase in every tool

**What you find**

- **[Tempo][tempo]**, with `{ span.eventdriven.stream.name = "Order-<customer id>-1" }`: two traces, **Check out** and **Pay now**. Every click is its own request and starts its own trace, but the query finds only the traces with a span on your order's stream. The checkout trace goes from the cart's `ShoppingCartCheckedOut` to the orders module, which places the order, and on to the payment and shipment modules, which get `AuthorizePayment` and `ReserveStock`. The **Pay now** trace is the longer one. The payment on the sandbox page and **Send** on the warehouse page start short traces of their own, but each sends a command from outside the shop to a stream that already has events: the payment's and the shipment's. Such a command continues the trace and the correlation id of the last event in that stream. So the authorization, the confirmation, the package sent, the capture and the completed order are all in the **Pay now** trace. `{ span.customerId = "<customer id>" }` finds every trace of yours, the **Add to cart** ones too. A span named `send <channel>`, such as `send payments-responses`, is a module putting a message on the broker. The `handle <message type>` span under it, such as `handle PaymentAuthorized`, is the module that took the message from its queue and handled it. A `command.handle` span names the command in `eventdriven.command.type`, such as `PlaceOrder`, the stream in `eventdriven.stream.name`, the events it appended in `eventdriven.command.event_types`, and the stream's version in `eventdriven.stream.version.before` and `.after`, such as `0` and `1` for the first event of a new stream.
- **[pgweb](http://localhost:8081)**, with the [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one purchase": the events of the four streams from each module's `mt_events`, ordered by `timestamp`. First the products added to the cart and `ShoppingCartCheckedOut`. Then `OrderPlaced`, `PaymentAuthorizationRequested`, `StockReserved` and `OrderStockReserved`. After **Pay now**: `CheckoutSessionCreated`, `PaymentAuthorized`, `OrderPaymentAuthorized`, `OrderConfirmed` and `FulfillmentRequested`. After **Send**: the package sent, the payment captured, and the order completed. The two flows run side by side, so if you clicked **Pay now** right after the checkout, `CheckoutSessionCreated` can come before `OrderStockReserved`. Each event has its correlation id and causation id in columns of their own, and the customer id and the trace context in `headers`.
- **[Kafbat UI](http://localhost:8090)**, with `<customer id>-1` in **Search** on each topic's **Messages**: your messages on `shopping_carts-external` (the cart's `ShoppingCartCheckedOut` for the other modules), `orders-internal` (the commands the orders module sends to itself), `payments-requests`, `payments-responses`, `shipments-requests` and `shipments-responses`. Each message's headers carry its id in `messageId`, its type in `__TypeId__` and the trace context in `traceparent`. The correlation id, the causation id and the customer id are each in a header of their own, `correlationId`, `causationId` and `customerId`.
- **The views**, with the saved queries "Views of one order" and "Subscription checkpoints": your order is in the order status view, with `Progress` **Completed**, the carrier and the tracking number, and in the customer order view. Each module's `mt_event_progression` has one row per store subscription, such as `MartenEventPublisher:All` in every module, `shopping-carts-external:All` in carts and `order-statuses:All` in orders, with the `seq_id` of the last event it handled. On a quiet shop, each checkpoint is at the last event of its module's store. The other views have no checkpoint: Marten updates them in the same transaction as the append. The order status view has `order-statuses:All`, the store subscription that updates it.
- **The [Purchases](http://localhost:3000/d/purchases) dashboard:** the completed orders and the revenue grow, but they count every customer, the shopper's customers too. Nothing on it says which order is yours.
- **RabbitMQ:** the [RabbitMQ management UI](http://localhost:15672) › **Queues and Streams** shows the queues and how many messages wait in each. It doesn't show your purchase's messages: RabbitMQ deletes a message once it is consumed. Afterwards, only the spans show them.

**Why**

Each tool answers a different question. The dashboard tells you *how many* orders completed, across all customers. The traces tell you *how* each request went through the modules. The stored events tell you *what* the shop recorded, and in which order. The broker shows the messages between the modules. The checkpoints tell you how far each reader of the event store has got.

```mermaid
flowchart LR
    Shop["The shop's four modules"] -- "events" --> Store[("Event store, PostgreSQL with Marten:<br/>events, views, checkpoints")]
    Shop -- "messages" --> Broker[["Kafka or RabbitMQ"]]
    Shop -- "spans, metrics, logs over OTLP" --> LGTM["Grafana LGTM:<br/>Tempo, Prometheus, Loki"]
    Store --> pgweb
    Broker --> BrokerUI["Kafbat UI or<br/>RabbitMQ management UI"]
    LGTM --> Grafana["Grafana: Explore,<br/>dashboards, alerts"]
```

**Where the traces, metrics and logs come from.** The shop uses OpenTelemetry for .NET. Each step, such as an HTTP request, sending a message, handling a message or handling a command, runs inside one `Activity`, .NET's span, started from the sample's `ActivitySource`. When the step ends, it becomes a span with the step's attributes, and the sample's meters count and time it. Each log line written during the step carries the span's trace id. Each app sends all three over OTLP, OpenTelemetry's protocol, to Grafana LGTM: the spans to Tempo, the metrics to Prometheus and the logs to Loki. The ASP.NET Core and HttpClient instrumentation record the HTTP spans by themselves. The business details come from the sample: the stream name, the command type and the stream's version before and after each command, and the ids from each message. The dashboard counts orders when their events are stored, so the count doesn't go up again when a reader handles an event twice.

**What a `command.handle` span shows.** It shows one command handled by [CommandHandler](../../../../Core.Marten/Commands/CommandHandler.cs#L115-L165), the class every module uses for its commands. It reads the stream and rebuilds the current state from its events: that is the version before. It asks the module's *decider* which new events follow: a set of functions that take a command and the current state and return the new events, such as [OrderDecider](../../Orders/Orders/OrderDecider.cs). Then it appends them, but only if the stream is still at the version it read: that is the version after. When the decider answers with no events, nothing is appended, and the two versions are equal.

```mermaid
flowchart LR
    Command["A command, such as<br/>RecordOrderPaymentAuthorization"] --> Read["Read the stream:<br/>version before"]
    Read --> State["Rebuild the state<br/>from the events"]
    State --> Decide{"The decider:<br/>which new events?"}
    Decide -- "none" --> Nothing["Nothing is appended:<br/>version after = version before"]
    Decide -- "some" --> Append["Append them, if the stream<br/>is still at version before"]
```

In the code: a message handler's span starts in [MessageContext.cs:89-100](../../../../Core/Messaging/MessageContext.cs#L89-L100), the command's in [CommandObservation.cs:33-44](../../../../Core/OpenTelemetry/CommandObservation.cs#L33-L44), started from [CommandHandler.cs:115-165](../../../../Core.Marten/Commands/CommandHandler.cs#L115-L165). The HTTP instrumentation is set up in [TelemetryExtensions.cs:30-87](../../../../Core/OpenTelemetry/TelemetryExtensions.cs#L30-L87), and the export to Grafana LGTM, logs included, in [Extensions.cs:41-89](../../ECommerce.ServiceDefaults/Extensions.cs#L41-L89). The dashboard's order counts come from the events counted at each append in [EventStoreObservations.cs:137-138](../../../../Core/OpenTelemetry/EventStoreObservations.cs#L137-L138), and the revenue from [OrderMetrics.cs:47](../../Orders/Orders/OrderMetrics.cs#L47). The sample's README explains the spans, ids and metrics in [Seeing what happens: traces, metrics and logs](../../README.md#seeing-what-happens-traces-metrics-and-logs), and the deciders in [Cross-module processes with compensation](../../README.md#cross-module-processes-with-compensation). Docs: [.NET distributed tracing](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/distributed-tracing), [.NET metrics](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/metrics) and [OpenTelemetry .NET](https://opentelemetry.io/docs/languages/dotnet/).

Read more: [When Logs and metrics are not enough](https://event-driven.io/en/when-logs-and-metrics-arent-enough/) on metrics compared with traces, and [Why to measure and make our system observable?](https://event-driven.io/en/why-to-measure-and-make-our-system/) on measuring what answers a business question.

## 2. Answer from the documentation only

**What you find**

1. **Who reads `PaymentFailed`?** The orders module. In EventCatalog, the event's page lists the orders service as a consumer. In Scalar for orders, the orders messages document has `PaymentFailed` as a message it receives on `orders-payments-responses`.
2. **Which queue is bound to `payments-responses`, and with which pattern?** `orders-payments-responses`, with the pattern `ecommerce.order.*`. The orders messages document in Scalar says so in the channel's description: "Bound to `payments-responses` with `ecommerce.order.*`." EventCatalog's channel page says the same.
3. **Which team owns shipments?** The team `shipments`. In EventCatalog, the shipments service lists it as the owner, and **Teams** › **Shipments** describes it.
4. **What does *capture* mean in payments?** Taking the money that was held. The shop captures a payment only after the package has left, so it never charges for products it didn't send. It's in EventCatalog, in the payments domain's ubiquitous language.
5. **Which endpoint cancels an order, and what does it answer?** `POST /customers/{customerId}/orders/{orderId}/cancel`, which Scalar for orders lists as `CancelOrder`. It answers `202 Accepted`: the request was received, and the order decides later whether it can cancel. The order page shows the result.

**Why**

The messages between modules are a public API, like the web API, so they are documented where other teams can find them. The documents are generated from the code: each app writes an AsyncAPI document per module from attributes on the classes that describe its messages, and an OpenAPI document of its web API, and the `ECommerce.EventCatalog` tool turns both into EventCatalog. So the catalog says what the code does. The teams and the ubiquitous language are written by hand.

In the code: the documents are set up in [ApiDocumentation.cs:30-121](../../ECommerce.ServiceDefaults/ApiDocumentation.cs#L30-L121), and the tool that saves them and generates EventCatalog's pages is [ECommerce.EventCatalog/Program.cs:17-24](../../ECommerce.EventCatalog/Program.cs#L17-L24). The sample's README explains them in [Documenting the messages](../../README.md#documenting-the-messages).

Read more: [Documenting Event-Driven Architecture with EventCatalog](https://event-driven.io/en/documenting-event-driven-architecture/).

## 3. The agent can't change anything

**What you find**

- The Grafana server runs with `--disable-write`, so it has no tools that create or change dashboards, alerts or incidents.
- The Postgres server runs in restricted mode and logs in as a database user that can only read. "Add a table" ends with an error.
- Kafbat UI's cluster is read-only. Asking it to create a topic ends with "This cluster is in read-only mode."
- The RabbitMQ server runs without its tools that change anything, so it can't publish, create or delete. One way to change something is left: reading a message with the `ackmode` `ack_requeue_false` removes it from the queue. The agent's instructions in `AGENTS.md` tell it to use `ack_requeue_true`, which puts the message back.

## Asking the agent

**Finding your purchase in every server.** Each server shows one part:

- The `grafana` server finds the traces with the same TraceQL query you used in Tempo.
- The `postgres` server reads the events of the four streams from each module's `mt_events`, the views such as `orders_management_read.mt_doc_orderstatusdocument`, and each module's `mt_event_progression`. The payment and shipment ids are in the order's events.
- The `kafbat` server reads your messages, with their headers, on the six topics. On RabbitMQ, the `rabbitmq` server shows only the queues and how many messages wait in them, because your purchase's messages were consumed and deleted.

**The purchase flow, step by step.** Check its answer against these facts:

- The customer is charged when the payment is captured, after the package was sent. The payment stream has `PaymentAuthorized` after **Pay now**, which only holds the money, and `PaymentCaptured` after `PackageWasSent`. The sample's README explains why in [Reserve first, charge last](../../README.md#reserve-first-charge-last).
- The modules don't call each other. Every step between them goes through the broker, and the spans show the message in between.
- On RabbitMQ, no server can list the purchase's messages afterwards. Only the spans show them.
- Every step should name the call that showed it. For a step without one, ask "which call showed you that?".

[tempo]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
