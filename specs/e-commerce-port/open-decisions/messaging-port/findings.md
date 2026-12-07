# Porting the Java messaging to .NET: findings

What the Java e-commerce sample does with messaging, what the .NET sample has today, and what each open note in `to-discuss.md` means once the goal is to port the Java solution the .NET way rather than patch the current .NET code.

Sources read: the Java `samples/e-commerce` messaging core (`core/messaging`, its `inmemory`, `kafka` and `versioning` packages), the four module configurations, the list of messaging tests; the .NET `Core/Events`, `Core.Kafka`, the four ECommerce modules, their `Program.cs` files, the AppHost, the purchase tests and the spec's scope.

## The Java design

The messaging core lives inside the e-commerce sample (`io.eventdriven.core.messaging`), not in a library shared with other samples.

- One `MessageBus` interface for commands and events: `publish(messages)`, `subscribe(queue, types, handler)`, `use(middleware)` and `whenCaughtUp(timeout, which)`, which tests use to wait until queues have handled what was published.
- Three implementations: in-memory, Kafka and RabbitMQ. Configuration picks one; the app creates one bus.
- Declarations, provided by each module as Spring beans and handed to the bus when it is created:
  - `MessageChannel(name)`: a channel the module publishes to.
  - `MessageQueue(name, channel, routingPattern)`: a queue the module consumes, bound to a channel with a topic-exchange pattern (`*` one word, `#` any number).
  - `MessageRoutes`: for each message type (or every type in a package), the channel and the routing key. Keys come from entity ids, as `ecommerce.order.<id>`.
  - `MessageMapping`: the type names a module writes and reads (class name by default, explicit names, old names with transformers), and which packages it trusts.
- Publishing: the router finds the channel and key; a message with no route, or routed to an undeclared channel, fails. Middleware sees every published message first. Message ids, correlation and causation ids come from `MessageContext`, which keeps them in tracing baggage. A message published while handling another gets an id derived from the handled one, so redelivery republishes the same ids.
- The Kafka bus:
  - sends through Spring's `KafkaTemplate`, with the key from the route, the type name in a header (`__TypeId__`, written by Spring's JSON serializer) and the message id in a `messageId` header;
  - declares every channel and queue as a topic, with 3 partitions, at creation, plus a dead-letter topic (`<queue>-dlt`) per queue;
  - consumes a queue bound with `#` straight from the channel's topic, in a consumer group named after the queue;
  - for a queue bound with a narrower pattern, runs a routing consumer that copies matching records from the channel's topic into the queue's own topic, and consumes that topic;
  - retries failed handling with back-off, then dead-letters it; an unreadable message is dead-lettered at once (`MessageFailureStrategy`);
  - implements `whenCaughtUp` by comparing consumer group offsets with topic end offsets;
  - can run several consumers per queue.
- Fault injection for tests (`FaultyMessageBus`, `MessageFaults`) wraps any bus.
- The purchase tests run on each bus: `PurchaseInMemoryTests`, `PurchaseOnKafkaTests`, `PurchaseOnRabbitMQTests`. `ECommerceMessagingTests` checks that each module declares its own channels, queues and type mappings.

Module wiring in Java:

- Shopping carts: channel `shopping_carts-external`; `ShoppingCartCheckedOut` routed there, keyed by the cart. A forwarder turns the internal checkout event into the external one and calls `publish`.
- Orders: channel `orders-internal`; queues `orders-internal` (`#`), `orders-shopping_carts-external` on the shopping carts channel (`#`), `orders-payments-responses` and `orders-shipments-responses` on the payments and shipments response channels with `ecommerce.order.*`. Commands of its own package go to `orders-internal`. The facade and the saga subscribe per message type.
- Payments: channels `payments-requests`, `payments-responses`, `payments-internal`; requests from Orders go to `payments-requests`; responses go to `payments-responses`, keyed by the order the payment belongs to.
- Shipments: the same shape as Payments.

## The .NET side today

- `Core.Events`: `IEventBus` dispatches in process to `IEventHandler<T>` from DI. `EventBusDecoratorWithExternalProducer` forwards events marked `IExternalEvent` to `IExternalEventProducer`.
- `Core.Kafka`: `KafkaProducer` sends everything to one configured topic. `KafkaConsumer` reads configured topics and republishes into `IEventBus`; it finds types by short name across referenced assemblies. Both declare their topics now.
- `Core.Events.EventTypeMapper`: maps types to full names and back, with custom names.
- Shopping carts: ported. Its own `MessageBus` class sends the checkout to `shopping_carts-external`, keyed by cart, through `KafkaProducer`.
- Orders, Payments, Shipments: the old .NET domain (Orders calls Payments and Shipments over HTTP, old Kafka topics `Orders`, `Payments`, `Shipments`, `Carts`), plus the ported Java message types and handler stubs that throw `NotImplementedException`, used only for the AsyncAPI documents.
- The four modules run as four apps. `ECommerce.Tests` hosts all four in one test process.
- The spec puts real buses out of scope for the first milestone: "Kafka, RabbitMQ and in-memory are a later milestone (eventually the same stuff as in JVM)". The per-bus purchase test runs are out of scope for the same reason.

## What porting means, and where it differs from Java

The Java pieces map to .NET as follows.

- `KafkaTemplate` → `KafkaProducer`: sends a record to the topic and key it is given, with headers. It declares nothing and knows no routes.
- Spring bean lists → DI registrations collected by the bus (`IEnumerable<...>`) or a builder per module (`services.AddMessaging(...)`).
- `SmartLifecycle` start and stop → a hosted service; declaring topics happens at host start, before the app takes requests.
- `ConcurrentMessageListenerContainer` → a background consumer loop per queue over Confluent's consumer.
- Spring's error handler, back-off and dead-letter recoverer → own retry loop and dead-letter send.
- Micrometer tracing baggage → `System.Diagnostics` `Activity` and `Baggage`, which `Core.OpenTelemetry` already uses.
- Jackson type mapper → System.Text.Json with a type mapper.

Differences that need a decision because .NET is not one app:

- In Java all modules share one bus in one process. In .NET each app has its own bus with only its module's declarations. Kafka connects them. The in-memory bus can only connect messages within one app, so an in-memory purchase across Orders, Payments and Shipments has nothing to carry it between apps, unless the tests give all four hosts one shared in-memory broker.
- In Java Orders reads the shopping carts' own class for `ShoppingCartCheckedOut`. In .NET Orders has its own copy of the type, so the type name on the wire must be an explicit name both sides map, not a class name.
- Where the ported messaging core lives: the Java one sits inside the e-commerce sample; the .NET repo keeps shared infrastructure in root `Core.*` projects used by many samples.

## The open notes, reread

- **Type header name** (`__TypeId__`). In Java this name comes from Spring's serializer. A .NET bus writes its own header, so the name is ours to choose. What goes in it is decided by the ported type mapping.
- **When the producer declares its topic** (the `declared` flag). In Java the bus declares at creation, not the template. Ported, the bus declares channels and queues at host start and `KafkaProducer` declares nothing, so the flag goes.
- **Carts references Core.Kafka.** In Java modules depend on the messaging abstractions (bus, routes, channels), not on Kafka. Ported, modules reference the messaging core only and the app picks the transport. The Carts `MessageBus` class becomes route and channel declarations.
- **Unkeyed messages from the other modules.** Settled by each module's routes when it is ported.
- **The Aspire AppHost auto-creates topics.** Once the bus declares every topic it needs, the AppHost can turn auto-creation off like the Compose file. Its health check produces with auto-create allowed; to look at with the Aspire discussion.
- **`init-kafka` and the old `Carts` topic.** They belong to the old .NET Orders, Payments and Shipments code, and go when each module is ported.
- **Ogooreck cannot check a record's key or headers.** Unchanged by the port; still an Ogooreck issue to file.
- **Two `ShoppingCartCheckedOut` types.** Settled by the ported type mapping with explicit names.
- **Helpdesk samples changed.** Their own producer copies declare their topic, because the test broker no longer creates topics. Unaffected by the port.
- **Test naming rule in the plan, renaming the remaining tests, the Java cookie issue, the `DockerCompose.PortAsync` issue, closing the Java long-polling issue, flaky Java tests.** Not about messaging; unchanged.
- **Payments, Orders and Shipments are not planned.** They need the ported messaging first: their flow is commands and responses between apps.
- **The Aspire discussion.** Unchanged.

## Decisions this leaves for Oskar

- Where the ported messaging core lives: root `Core` projects shared with other samples, or inside the e-commerce sample as in Java.
- Which transports and how far: in-memory, Kafka, RabbitMQ; and which Kafka features first (routing patterns with routing consumers, dead letters, retries, several consumers per queue, catch-up waiting, fault injection).
- How the in-memory bus works across four apps, or whether in-memory stays inside one app.
- How modules subscribe: explicit `Subscribe<T>(queue, handler)` at startup as in Java, or handlers found through DI.
- What happens to `IEventBus`, `IExternalEventProducer`, `KafkaConsumer` and their other users in the repo.
- The type header name, and the type names on the wire.
- Whether this goes into the open Kafka pull request or a new one, and whether the spec gets a new milestone for it.

## Java bus and envelope against .NET `IEventBus`, `ICommandBus` and `EventEnvelope`

Bus:

- Java has one `publish(List<Message>)` for commands and events; the difference is intent. It routes every message of the list before sending any, and derives ids of messages published while handling another from the handled message id and the position in the list.
- .NET `IEventBus.Publish(IEventEnvelope, ct)` publishes one event in process to every `IEventHandler<T>` and `IEventHandler<EventEnvelope<T>>` from DI, with a Polly retry. No channels, queues, routes or keys.
- .NET `ICommandBus.Send<T>(command, ct)` calls the one `ICommandHandler<T>` from DI in process and throws when there is none; `TrySend` returns false instead. The caller waits for the handling and gets its exception. Controllers in MeetingsManagement, SmartHome, KurrentDB ECommerce, ECommerce Orders and Payments, and Tickets use it, as does the old ECommerce `OrderSaga`.
- .NET `IAsyncCommandBus.Schedule<T>` stores a command to be handled later (Marten and KurrentDB implementations, used by HotelManagement). That is the closest .NET has to Java sending a command through a channel.
- Java subscribes handlers explicitly per queue and type (`subscribe(queue, type, handler)`, or processors that list what they handle). .NET finds handlers in DI by type, with no queue.
- Java's in-memory bus handles a message inside `publish`, so a handler failure reaches the publisher, like `ICommandBus.Send`. Over Kafka, `publish` returns once the broker has the record; handling happens later in the consumer.

Envelope and metadata:

- Java `MessageEnvelope<Message>(message, metadata)` is used for commands and events, and for events read from the event store.
- .NET `EventEnvelope<T>(Data, Metadata)` with the non-generic `IEventEnvelope` is used for events only; commands travel bare.
- Java `MessageMetadata`: `messageId`, `correlationId`, `causationId`, `customerId` (optional), `traceId` and `spanId` (optional), and `source`: in a stream (stream id, stream position, log position, transaction id, appended at), in a queue, on a channel, or unrouted.
- .NET `EventMetadata`: `EventId`, `StreamPosition`, `LogPosition`, `PropagationContext` (trace context and baggage).
- `EventEnvelope` and `EventMetadata` are used in 76 files outside the workshops (Core and samples). The workshops define their own envelope types and do not use `Core.Events`.
