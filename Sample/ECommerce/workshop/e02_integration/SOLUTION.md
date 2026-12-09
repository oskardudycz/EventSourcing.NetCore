# Exercise 2: Integration, the solution

Words from the kit's list used here: [our facts and their rumours](../README.md#our-facts-and-their-rumours), [summary event](../README.md#summary-event), [store subscription and checkpoint](../README.md#store-subscription-and-checkpoint), [outbox pattern](../README.md#outbox-pattern), [channel, queue and routing key](../README.md#channel-queue-and-routing-key), [predictable ids](../README.md#predictable-ids), [correlation id and causation id](../README.md#correlation-id-and-causation-id).

## 1. What stays inside, what goes out

**What you find**

- Your payment stream, `Payment-<customer id>-1`, in [pgweb](http://localhost:8081), has five events: `PaymentAuthorizationRequested`, `CheckoutSessionCreated`, `PaymentAuthorized`, `PaymentCaptureRequested` and `PaymentCaptured`. Their `message_type` is `io.eventdriven.ecommerce.payments.PaymentEvent$…`.
- [`payments-responses`](http://localhost:8090/ui/clusters/e-commerce/all-topics/payments-responses/messages), searched for your `<customer id>-1`, has two of them: `PaymentAuthorized` and `PaymentCaptured`. Their `__TypeId__` is `io.eventdriven.ecommerce.payments.external.PaymentExternalEvent$…`: another class with the same name, in a package named `external`.
- The stored `PaymentAuthorized` has `paymentId`, `authorizedAt` and `captureBefore`. The published one has `referenceId`, `paymentId` and `authorizedAt`. `referenceId`, your order's id, `urn:ecommerce:order:<customer id>-1`, is only in the published one. `captureBefore`, the provider's deadline for the charge, is only in the stored one.
- The stored `ShoppingCartCheckedOut` has only `shoppingCartId` and `checkedOutAt`. The one on [`shopping_carts-external`](http://localhost:8090/ui/clusters/e-commerce/all-topics/shopping_carts-external/messages) has `cartId`, `customerId`, `productItems`, `totalPrice` and `checkedOutAt`: everything the orders module needs to place the order.

**Why**

A module stores and publishes messages, and they fall into two groups, like the private and the public part of any API. Its *internal*, or private, messages are for itself: the events it stores, which name each step its own rules need, with the data those rules need, such as `captureBefore`, which only the payment's decider and its expiry worker use; and the commands on its `-internal` channel, which only it reads, such as `ConfirmPaymentAuthorization`. It can change them whenever its rules change. Its *external*, or public, messages are for the others: the commands it accepts on its `-requests` channel, such as `AuthorizePayment`, and the events it publishes, a separate set of classes. They are the module's contract with the other modules: they change rarely and on purpose, and they carry what a reader needs to act, no more.

Publishing the internal events instead would make every other module depend on how payments works inside. Renaming `CheckoutSessionCreated`, splitting `PaymentCaptured` in two or adding a step would break the readers. And readers would have to rebuild state they don't own, as the cart's case shows: from the cart's internal events, orders would have to add up the products and the total itself, and miss a removed product or a changed price. So the cart publishes one event with the result. The article calls this a *summary event*: "We should provide the Summary Event that will provide the complete information needed for other modules." Totals and prices stay computed in one place, the module that owns them.

Some internal events have no external event at all: nobody outside needs `PaymentAuthorizationRequested`, `CheckoutSessionCreated` or `PaymentCaptureRequested`. The orders module publishes no external events either: no other module reacts to an order, and "an external event that nobody reads is only a guess at what someone might need", as the sample's README puts it.

In the code: the internal events are [PaymentEvent.java](../../src/main/java/io/eventdriven/ecommerce/payments/PaymentEvent.java) and [ShoppingCartEvent.java](../../src/main/java/io/eventdriven/ecommerce/shoppingcarts/ShoppingCartEvent.java); the external ones are [PaymentExternalEvent.java](../../src/main/java/io/eventdriven/ecommerce/payments/external/PaymentExternalEvent.java) and [ShoppingCartExternalEvent.java](../../src/main/java/io/eventdriven/ecommerce/shoppingcarts/external/ShoppingCartExternalEvent.java). Each module declares its external events as a sealed interface, so a reader can switch over all of them. The sample's README explains it in [Internal and external events](../../README.md#internal-and-external-events).

Read more: [Internal and external events, or how to design event-driven API](https://event-driven.io/en/internal_external_events/) and [Events should be as small as possible, right?](https://event-driven.io/en/events_should_be_as_small_as_possible/).

## 2. Who builds the public event

**What you find**

- The spans `forward PaymentExternalEventForwarder` and `forward ShoppingCartExternalEventForwarder` published your payment's answers and your cart's checkout. Each sits under the `handle` span of one stored event, such as `handle PaymentAuthorized`. The cart's `project ShoppingCartSummaries` runs first under the same parent as its forward span, because the summary is updated from `ShoppingCartCheckedOut` too. The payment's `project PaymentSummaries` runs only under `handle PaymentAuthorizationRequested`, in the checkout's trace, long before the forward spans: that event is the only one with the `referenceId`, so it's the only one the summary needs. The `PaymentAuthorized` itself gets one `handle` span for each subscription that reads it, such as `project AuthorizedPayments` under one and the forward under another. "Subscription checkpoints" lists `payments-external` and `shopping-carts-external`: the store subscriptions that run both. The spans don't carry the subscription's name; the code below does.
- `referenceId` is in the table `payment_summary`: one row per payment, with its `payment_id_value` and its `reference_id`. The cart's customer, products and total are in `shopping_cart_summary`.
- A declined card's payment ends with `PaymentTimedOut` in its stream, and its answer on `payments-responses` is `PaymentFailed`, with `referenceId`, `paymentId` and `failedAt`. `PaymentAuthorizationExpired`, when the provider's hold runs out before the charge, and `PaymentCaptureFailed`, when the provider refuses the charge, become the same `PaymentFailed`.
- The sold-out product's shipment stores `ProductWasOutOfStock`, and the rejected one stores `FulfillmentRejected`. Both are published as `ShipmentFailed`, with a `reason`: `ProductsOutOfStock` or `FulfillmentRejected`. The first order says **Out of stock** and offers to cancel; the second is canceled, and its stock released.

**Why**

A module turns its internal events into external ones in a *forwarder*: a class that reads the module's stored events, builds the external event, and publishes it. Each module that others read has one:

```mermaid
flowchart LR
    Store[("messages:<br/>PaymentAuthorized<br/>paymentId, authorizedAt, captureBefore")]
    subgraph Sub["store subscription payments-external"]
        Summaries["PaymentSummaries<br/>(projection)"]
        Forwarder["PaymentExternalEventForwarder"]
    end
    View[("payment_summary<br/>payment_id → reference_id")]
    Channel[["payments-responses:<br/>PaymentAuthorized<br/>referenceId, paymentId, authorizedAt"]]
    Store --> Summaries --> View
    Store --> Forwarder
    View -. "referenceId" .-> Forwarder
    Forwarder --> Channel
```

1. **The events are stored first.** The facade only appends events; it never publishes. That makes the event store the module's [outbox](../README.md#outbox-pattern): the event and the fact that it has to be published are written in one append.
2. **One store subscription runs a summary projection and the forwarder, in that order.** For payments it's `payments-external`, set up in [PaymentsConfig.java:156](../../src/main/java/io/eventdriven/ecommerce/payments/PaymentsConfig.java#L156) as `eventStore.subscribe("payments-external", paymentSummaries, forwarder)`. Both get each event, so the summary is up to date when the forwarder reads it.
3. **The summary keeps what the external event needs and the internal one lacks.** The internal `PaymentAuthorized` has no `referenceId`, because the payment's rules never use it once the payment is requested. [PaymentSummaries](../../src/main/java/io/eventdriven/ecommerce/payments/external/PaymentSummaries.java#L33) stores it from `PaymentAuthorizationRequested`. The cart's [ShoppingCartSummaries](../../src/main/java/io/eventdriven/ecommerce/shoppingcarts/external/ShoppingCartSummaries.java) keeps the customer, the products and the total. The entity keeps only what its decider needs; the summary keeps what the module tells others.
4. **The forwarder maps and publishes.** [PaymentExternalEventForwarder.java:56-60](../../src/main/java/io/eventdriven/ecommerce/payments/external/PaymentExternalEventForwarder.java#L56-L60) turns the internal `PaymentAuthorized` into the external one, with the `referenceId` from the summary ([:110-115](../../src/main/java/io/eventdriven/ecommerce/payments/external/PaymentExternalEventForwarder.java#L110-L115)). Three internal failures go through one method, [publishFailure](../../src/main/java/io/eventdriven/ecommerce/payments/external/PaymentExternalEventForwarder.java#L106-L108), to one `PaymentFailed`. The cart's forwarder, [ShoppingCartExternalEventForwarder.java:42-54](../../src/main/java/io/eventdriven/ecommerce/shoppingcarts/external/ShoppingCartExternalEventForwarder.java#L42-L54), checks first that the summary has reached the event it forwards ([:56-63](../../src/main/java/io/eventdriven/ecommerce/shoppingcarts/external/ShoppingCartExternalEventForwarder.java#L56-L63)), so it never sends a total from before the last change. The shipments' is [ShipmentExternalEventForwarder.java:81-108](../../src/main/java/io/eventdriven/ecommerce/shipments/external/ShipmentExternalEventForwarder.java#L81-L108).
5. **The checkpoint is saved after the publish.** A crash in between sends the event again rather than losing it, so the reader gets each external event at least once.

Why `PaymentFailed` carries no reason and `ShipmentFailed` does: the external event carries what the reader needs to decide. The order handles a timed-out, an expired and a refused payment the same way, so a reason would only invite readers to depend on payments' internals. A shipment that failed for lack of stock and one the warehouse rejected need different handling: the order cancels with a different reason, and after a rejection it still has stock reserved to release. Inside each module, the failures stay separate events, because the module itself does need to tell them apart.

In the code: the subscriptions are set up in [ShoppingCartsConfig.java:93](../../src/main/java/io/eventdriven/ecommerce/shoppingcarts/ShoppingCartsConfig.java#L93), [PaymentsConfig.java:156](../../src/main/java/io/eventdriven/ecommerce/payments/PaymentsConfig.java#L156) and [ShipmentsConfig.java:124](../../src/main/java/io/eventdriven/ecommerce/shipments/ShipmentsConfig.java#L124). The sample's README explains the summaries in [The projections behind the external events](../../README.md#the-projections-behind-the-external-events) and the outbox in [Delivering messages reliably](../../README.md#delivering-messages-reliably).

Read more: [Internal and external events, or how to design event-driven API](https://event-driven.io/en/internal_external_events/), which builds the same handler: "Takes the internal event. Loads additional data. Builds enriched external events from internal events and loaded data. Forwards it to messaging tooling."

## 3. How a message finds its queue

**What you find**

- Your payment's answers on `payments-responses` have the **Key** `ecommerce.order.<customer id>-1`: your order id, `urn:ecommerce:order:<customer id>-1`, without `urn:` and with dots.
- `orders-payments-responses` holds copies of the records on `payments-responses` whose key starts with `ecommerce.order.`, your two among them. The consumer group `orders-payments-responses-payments-responses-routing` reads `payments-responses` and writes the copies; the group `orders-payments-responses` reads the copies and hands them to the orders module.
- `payments-requests` has your order's `AuthorizePayment` and, later, its `CapturePayment`, both with the key `ecommerce.payment.<customer id>-1`, made from the payment's id: payments' commands are routed by the payment they are about. Its queue has no topic of its own: the group `payments-requests` reads the channel's topic directly.
- `payments-internal` has `ConfirmPaymentAuthorization` and `ConfirmPaymentCapture`, sent by the sandbox payment provider. The provider runs inside the shop and confirms a capture right away, so the `ConfirmPaymentCapture` send span sits under `react CaptureGatewayClient`, the payments module's call to the provider; and, for other payments, `TimeOutPayment` from the payments module's workers. They are commands to the payments module from outside the shop or from its own workers, not its internal events.
- On RabbitMQ, the exchange `payments-responses` has one binding: the queue `orders-payments-responses`, with the routing key `ecommerce.order.*`. The exchange `payments-requests` binds the queue `payments-requests` with `#`.
- For a refunds module, payments would change nothing. Refunds would send its requests with its own URN as `referenceId`, such as `urn:ecommerce:refund:42`, and bind its own queue to `payments-responses` with `ecommerce.refund.*`.

**Why**

A module publishes to a *channel*, which it owns, and reads from a *queue*, which it owns too, bound to a channel with a pattern of routing keys. The sender doesn't know who reads; each reader decides what it wants. A module declares its channels and queues as beans in its configuration: a [MessageChannel](../../src/main/java/io/eventdriven/core/messaging/MessageChannel.java) names a channel, and a [MessageQueue](../../src/main/java/io/eventdriven/core/messaging/MessageQueue.java) names a queue, the channel it's bound to and its pattern, as in [PaymentsConfig.java:64-87](../../src/main/java/io/eventdriven/ecommerce/payments/PaymentsConfig.java#L64-L87) and [OrdersConfig.java:74-97](../../src/main/java/io/eventdriven/ecommerce/orders/OrdersConfig.java#L74-L97). The modules never talk to Kafka or RabbitMQ: the bus builds the same channels and queues on the broker that runs.

**Which channels a module has.** [Internal and external events](https://event-driven.io/en/internal_external_events/) splits what a module says by who listens. Its internal events are its own facts, which it may change whenever its rules change. Its external events are a contract, "the events we publish to other modules", so they change rarely and on purpose. [Predictable Identifiers](https://event-driven.io/en/predictable-identifiers-enabling/) adds requests and responses: a module that does work for others takes requests on its own channel and answers on another, without knowing who asked. So each module of the shop has up to three channels:

- `<module>-requests` takes the commands other modules send it, such as `AuthorizePayment`. Payments owns it, because payments decides which requests it accepts.
- `<module>-responses` carries the external events of a module that answers requests, such as payments' `PaymentAuthorized`. A module that only tells what happened, as the carts module does with `ShoppingCartCheckedOut`, calls it `<module>-external`. Either way, the module publishes and doesn't know who reads.
- `<module>-internal` takes the commands that only the module itself reads: the answers of the outside system it wraps, such as the provider's `ConfirmPaymentAuthorization`, and its workers' commands, such as `TimeOutPayment`. The article's internal channel is something else: it carries a module's internal events to "modules that are part of our context or managed by our team". The shop has no such second module, so it publishes no internal events at all; a module's own projections, workers and saga read its internal events from its event store, through [store subscriptions](../README.md#store-subscription-and-checkpoint).

```mermaid
flowchart LR
    Saga["OrderSaga"] -- "AuthorizePayment<br/>key ecommerce.payment.C-1" --> Req[["payments-requests"]]
    Req -- "#" --> PQ["queue payments-requests"] --> Payments["payments module"]
    Provider["payment provider"] -- "ConfirmPaymentAuthorization" --> Int[["payments-internal"]]
    Int -- "#" --> PIQ["queue payments-internal"] --> Payments
    Payments -- "PaymentAuthorized<br/>key ecommerce.order.C-1" --> Resp[["payments-responses"]]
    Resp -- "ecommerce.order.*" --> OQ["queue orders-payments-responses"] --> Orders["orders module"]
```

**How an answer finds the module that asked.** Payments never knows that a payment is for an order. The request carries a `referenceId`, a URN of whatever asked: `urn:ecommerce:order:<customer id>-1`. Payments keeps it and puts it on every answer, and the bus makes the routing key from it: `ecommerce.order.<customer id>-1`, in [Urns.java:33-35](../../src/main/java/io/eventdriven/core/identifiers/Urns.java#L33-L35) and [PaymentsConfig.java:55-57](../../src/main/java/io/eventdriven/ecommerce/payments/PaymentsConfig.java#L55-L57). Orders binds its queue with `ecommerce.order.*`, in [OrdersConfig.java:89-97](../../src/main/java/io/eventdriven/ecommerce/orders/OrdersConfig.java#L89-L97), so it gets the answers about orders and nothing else. A new requester binds its own pattern; payments stays as it is. This is the article's point: "The payment module processes generic payment requests and publishes responses using the correlation ID for routing. It never needs to know whether a payment is for an order, reimbursement, or subscription." The sample calls that field `referenceId`, because its *correlation id* already means something else: the id of one flow. The ids are [predictable](../README.md#predictable-ids) too: the payment id is computed from the order id, `urn:ecommerce:payment:<customer id>-1`, in [Payment.java:106-113](../../src/main/java/io/eventdriven/ecommerce/payments/Payment.java#L106-L113), and the provider gets it as its session id, so its confirmation comes back with an id the shop already knows.

**RabbitMQ: exchanges, bindings and queues.** On RabbitMQ, a sender never writes to a queue. It publishes to an *exchange*, with a *routing key*. A *binding* is "a 'link' that you set up to bind a queue to an exchange", with a *binding key*. The exchange puts a copy of the message into each queue whose binding key matches the routing key, and drops a message that no binding matches ([CloudAMQP: Exchanges, routing keys and bindings](https://www.cloudamqp.com/blog/part4-rabbitmq-for-beginners-exchanges-routing-keys-bindings.html)). What "matches" means depends on the exchange's type:

- a **direct** exchange gives the message to the queues whose binding key equals the routing key, such as an exchange `pdf_events` with one queue bound with `pdf_create` and another with `pdf_log`;
- a **topic** exchange reads keys as words separated by dots, and binding keys as patterns of them: `*` stands for exactly one word, `#` for zero or more. A queue bound with `agreements.eu.berlin.#` gets every Berlin agreement, and one bound with `agreements.#` gets all of them;
- a **fanout** exchange ignores the key and gives the message to every queue bound to it, such as sport news to every phone that follows it;
- a **headers** exchange ignores the key too, and compares the message's headers with the values the binding names, all of them or any.

The shop's routing key does two jobs, and that decides the type. The key is the full id of what the message is about: `ecommerce.order.<customer id>-1` for an answer about an order, `ecommerce.payment.<customer id>-1` for a command about a payment. On Kafka it's the record's key, so all messages about one order go to one partition and keep their order. On RabbitMQ, a reader binds to the part of it that it needs: orders binds `ecommerce.order.*` to get the answers about every order, and a queue that takes everything binds `#`. Only a topic exchange matches a part of a key. With a direct, fanout or headers exchange, the routing would need a second, coarser value next to the id: `order` as the key, an exchange for each requester, or a header.

The bus uses three kinds of exchanges:

- **A topic exchange for each channel**, durable and named after the channel, in [RabbitMQMessageBus.java:507-513](../../src/main/java/io/eventdriven/core/messaging/rabbitmq/RabbitMQMessageBus.java#L507-L513). A publish sends the message to the channel's exchange with its routing key, in [RabbitMQMessageBus.java:515-529](../../src/main/java/io/eventdriven/core/messaging/rabbitmq/RabbitMQMessageBus.java#L515-L529). Each queue is a durable quorum queue, named after the queue and bound to its channel's exchange with its pattern as the binding key, in [RabbitMQMessageBus.java:339-356](../../src/main/java/io/eventdriven/core/messaging/rabbitmq/RabbitMQMessageBus.java#L339-L356). A quorum queue is replicated and keeps a message until a consumer acknowledges it.
- **A direct exchange for each queue's dead letters**, `<queue>-dlx`, with one queue bound to it, `<queue>-dlq`, by the queue's name, in [RabbitMQMessageBus.java:494-505](../../src/main/java/io/eventdriven/core/messaging/rabbitmq/RabbitMQMessageBus.java#L494-L505). After the last retry the bus rejects the message without putting it back, in [RabbitMQMessageBus.java:407-422](../../src/main/java/io/eventdriven/core/messaging/rabbitmq/RabbitMQMessageBus.java#L407-L422), and RabbitMQ moves it to the queue's [dead-letter](../README.md#dead-letter) exchange. With [at-least-once](../README.md#at-least-once-delivery) dead-lettering, the queue's `x-dead-letter-strategy`, the message leaves the queue only when the dead-letter queue has taken it.
- **The default exchange**, the nameless direct exchange to which every queue is bound by its own name. The bus uses it for one thing: to send a probe straight to one queue, when the shop waits for that queue to catch up, in [RabbitMQMessageBus.java:242](../../src/main/java/io/eventdriven/core/messaging/rabbitmq/RabbitMQMessageBus.java#L242).

**Why channels and routing keys, not an exchange per message type.** Many RabbitMQ setups route by message type instead. [MassTransit](https://masstransit.io/documentation/transports/rabbitmq) publishes each message to an exchange named after its type, a fanout exchange by default, "which in turn means that copies are routed to all the subscribers by the RabbitMQ exchange". Each consumer has an exchange of its own, bound to its queue, and bound to the exchanges of the message types it consumes: exchange-to-exchange bindings. A consumer asks for exactly the types it handles, and a new message type needs no routing key. A reply to a request goes straight to the address that the request carries.

The shop routes by channel and key because of what it needs:

- **One order's messages keep their order across types.** On Kafka, an exchange per type becomes a topic per type, so the `PaymentAuthorized` and the `PaymentCaptured` of one order would be in two topics, with nothing to keep them in order. On the channel's topic, keyed by the order, they are in one partition, in the order they were sent.
- **Answers stay public events.** The requester is named in the request in both designs: as a reply address there, as the `referenceId` here. A reply sent to an address reaches only that requester. Payments' answers are events on its own channel, so another reader, such as an audit, can bind its own queue to them, and payments doesn't change.
- **A module's API is its channels.** A channel carries many message types, and the type only picks the handler inside the queue. A new message type adds no exchange and no binding, and the readers keep theirs.

What it costs: a reader can't take a single message type from a channel. Its queue gets every message whose key matches its pattern, and skips the types it has no handler for. And the routing key has to be designed: it's the URN of what the message is about, set in each module's routes.

So the bus declares no exchange-to-exchange bindings: a `MessageQueue` names one channel and one pattern, and the bus turns it into one binding, from the channel's exchange to the queue.

Not every channel treats an unmatched message the same way. The `-requests` and `-internal` channels publish with `mandatory`, in [RabbitMQMessageBus.java:78](../../src/main/java/io/eventdriven/core/messaging/rabbitmq/RabbitMQMessageBus.java#L78) and [RabbitMQMessageBus.java:516](../../src/main/java/io/eventdriven/core/messaging/rabbitmq/RabbitMQMessageBus.java#L516): a command that no queue takes comes back to the sender, and the publish fails, because a command has to be handled. The `-responses` and `-external` channels don't: an event nobody has bound to yet is dropped, as RabbitMQ does with any unmatched message, and the publish succeeds.

**Kafka: topics, partitions and consumer groups.** Kafka has no exchanges and no bindings. A sender writes a record to a *topic*, and the record's key picks one of the topic's *partitions*, so the records with one key stay in order. A *consumer group* reads a whole topic, each group at its own offset, and Kafka splits the partitions among the group's consumers. Nothing on the broker picks records by key for a reader, so the bus does it:

- Each channel is a topic with 3 partitions, in [KafkaMessageBus.java:438-440](../../src/main/java/io/eventdriven/core/messaging/kafka/KafkaMessageBus.java#L438-L440) and [KafkaMessageBus.java:701-706](../../src/main/java/io/eventdriven/core/messaging/kafka/KafkaMessageBus.java#L701-L706). The Docker Compose Kafka creates no topic on its own (`KAFKA_AUTO_CREATE_TOPICS_ENABLE: 'false'`), so a publish to a channel that no module declared fails instead of making a topic.
- The routing key is the record's key, in [KafkaMessageBus.java:237](../../src/main/java/io/eventdriven/core/messaging/kafka/KafkaMessageBus.java#L237).
- A queue bound with `#` takes every record of its channel, so it's a consumer group named after the queue, reading the channel's topic: `payments-requests` reads `payments-requests`.
- A queue bound with a narrower pattern gets a topic of its own, named after the queue. A routing consumer group, `<queue>-<channel>-routing`, reads the channel's topic, matches each record's key against the pattern with the same rules as a topic exchange, in [RoutingPattern.java](../../src/main/java/io/eventdriven/core/messaging/RoutingPattern.java), and copies the matching records, with their key and headers, to the queue's topic. It waits until Kafka has taken each copy before it saves its offset, so a crash copies a record again rather than losing it. The queue's own consumer group reads the copies. All of it is in [KafkaMessageBus.java:443-454](../../src/main/java/io/eventdriven/core/messaging/kafka/KafkaMessageBus.java#L443-L454) and [KafkaMessageBus.java:474-506](../../src/main/java/io/eventdriven/core/messaging/kafka/KafkaMessageBus.java#L474-L506).
- Each queue's dead letters go to its own topic, `<queue>-dlt`.

The copy costs a hop and keeps each matching record twice. In return, a queue on Kafka works as a queue on RabbitMQ does: its topic holds only the records that match its pattern, and its lag in Kafbat UI counts only them. Kafka Streams offers the same routing of each record to a topic of its own, as [TopicNameExtractor](https://kafka.apache.org/42/javadoc/org/apache/kafka/streams/processor/TopicNameExtractor.html).

The shop uses one broker at a time, chosen with `messaging.bus`. The modules only see the `MessageBus` interface, so nothing in them changes with the broker.

**Where the topology is written down.** The code declares it, and two documents are written from the code, so they stay right when it changes:

- **Each module's configuration**, as above: its routes, channels and queues in [PaymentsConfig.java:50-87](../../src/main/java/io/eventdriven/ecommerce/payments/PaymentsConfig.java#L50-L87), [ShipmentsConfig.java:41-81](../../src/main/java/io/eventdriven/ecommerce/shipments/ShipmentsConfig.java#L41-L81) and [OrdersConfig.java:66-97](../../src/main/java/io/eventdriven/ecommerce/orders/OrdersConfig.java#L66-L97). The sample's README lists every channel, what it carries, who sends and which queue reads it, in [Channels and queues](../../README.md#channels-and-queues).
- **Springwolf's AsyncAPI document of each module**, at `/springwolf/docs/<module>`, such as [the orders module's](http://localhost:8080/springwolf/docs/orders). Springwolf finds the channels and their messages in the `@AsyncListener` and `@AsyncPublisher` annotations on the handlers and the forwarders. [QueueBindingDescriptions.java](../../src/main/java/io/eventdriven/core/documentation/QueueBindingDescriptions.java) adds the binding to the description of each queue that has its own name, such as "Bound to `payments-responses` with `ecommerce.order.*`." for `orders-payments-responses`. A queue named after its own channel, such as `payments-requests`, is bound with `#` and gets no description. [Springwolf UI](http://localhost:8080/springwolf/asyncapi-ui.html) shows the channels and their messages, but not this description.
- **EventCatalog**, which writes a page for each channel and each queue from the saved AsyncAPI documents, in [eventcatalog/channels](../../eventcatalog/channels/), and shows the description on it, as on [`orders-payments-responses`](http://localhost:3001/docs/channels/orders-payments-responses/1.0.0). On Kafka, where the broker keeps no binding, this page is the easiest place to see one. The sample's README explains how in [Writing the documents from the code](../../README.md#writing-the-documents-from-the-code).

Read more: [Predictable Identifiers: Enabling True Module Autonomy](https://event-driven.io/en/predictable-identifiers-enabling/), which builds the same routing with a RabbitMQ topic exchange; [CloudAMQP: Exchanges, routing keys and bindings](https://www.cloudamqp.com/blog/part4-rabbitmq-for-beginners-exchanges-routing-keys-bindings.html), for each exchange type with examples; RabbitMQ's [Topics tutorial](https://www.rabbitmq.com/tutorials/tutorial-five-java), for `*` and `#`; and Kafka's [main concepts and terminology](https://kafka.apache.org/intro#main-concepts-and-terminology), for topics, partitions and consumer groups.

## The ticket

Don't add the customer and the products to `PaymentCaptured`. Payments doesn't know them: it knows an amount and a `referenceId`, and that is what keeps it usable for any requester. Adding them would make payments depend on orders, and every new need of every reader would land in payments' event. Reading payments' internal events is worse: loyalty would depend on how payments works inside, break on every change, and still not find the customer or the products, because payments never stores them.

What loyalty needs is "an order was paid", with its customer and products. That fact belongs to the orders module, which records `OrderPaymentCaptured` and knows the customer and the products. Orders publishes no external events today, because nobody needed one. Loyalty is the first reader, so orders would add an external event, such as `OrderPaid`, with what loyalty needs, a forwarder with its summary, and a channel `orders-external` that loyalty binds its own queue to.

## Asking the agent

**Which events stayed in, which went out.** The `postgres` server reads the payment's stream in `messages`; the `kafbat` server reads `payments-responses` with the records' `__TypeId__` headers; the `grafana` server finds the `forward PaymentExternalEventForwarder` spans. On RabbitMQ, the `rabbitmq` server can't show delivered messages, so the agent has to use the spans.

Check its answer against these facts:

- `PaymentAuthorizationRequested`, `CheckoutSessionCreated` and `PaymentCaptureRequested` stayed in the payments module: they are in `messages`, and nothing on `payments-responses` has their `message_id` as its `causationId`.
- `PaymentAuthorized` and `PaymentCaptured` were published, each by a `forward PaymentExternalEventForwarder` span under the `handle` span of the stored event, and each record's `causationId` is that stored event's `message_id`.
- The published events are a different class, `PaymentExternalEvent`, in the `__TypeId__` header. They carry `referenceId`, which the stored `PaymentAuthorized` and `PaymentCaptured` don't, and the published `PaymentAuthorized` has no `captureBefore`.
- The forwarder takes `referenceId` from the `payment_summary` table. No span shows that read, so an answer that says so has to point at the table's row or the code, not at a span.

**How `PaymentAuthorized` got to orders.** The `kafbat` server shows the record's key on `payments-responses`, its copy on `orders-payments-responses`, and the two consumer groups; on RabbitMQ, the `rabbitmq` server shows the queue `orders-payments-responses` and its binding.

Check its answer against these facts:

- The channel is `payments-responses`.
- The queue is `orders-payments-responses`.
- The routing key is `ecommerce.order.<customer id>-1`, the record's key on Kafka. It is made from the `referenceId`, `urn:ecommerce:order:<customer id>-1`, not from the payment id.
- The binding is `ecommerce.order.*`.
- On Kafka, the consumer group `orders-payments-responses-payments-responses-routing` copies the record, with its key and headers, to the topic `orders-payments-responses`, and the consumer group `orders-payments-responses` reads it from there. On RabbitMQ, the exchange `payments-responses` puts the message into the queue, with no copy and no extra consumer.

## Wrap up

- A module keeps its internal events to itself and publishes external events, separate classes built for their readers. A forwarder builds them from the stored events and a summary, in a store subscription, after the events are stored.
- Payments and shipments never mention an order: they take a `referenceId` URN and route their answers by it. A new requester needs no change in them.
- The loyalty team gets an external event from the module that owns the fact, orders, not more fields in payments' events or payments' internal events.
