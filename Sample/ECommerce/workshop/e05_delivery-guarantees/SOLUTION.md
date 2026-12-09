# Exercise 5: Delivery guarantees, the solution

Words from the kit's list used here: [at-least-once delivery](../README.md#at-least-once-delivery), [idempotent handling](../README.md#idempotent-handling), [outbox pattern](../README.md#outbox-pattern), [store subscription and checkpoint](../README.md#store-subscription-and-checkpoint), [dead letter](../README.md#dead-letter), [revision and global position](../README.md#revision-and-global-position), [correlation id and causation id](../README.md#correlation-id-and-causation-id).

## 1. Dan's authorization comes twice

**What you find**

- [`payments-responses`](http://localhost:8090/ui/clusters/e-commerce/all-topics/payments-responses/messages), searched for `91f764fc-d6d1-4d77-8778-cea8806936de-1`, has **two** messages of Dan's `PaymentAuthorized`, with the **same** `messageId`.
- [Loki][loki-failed] shows "Subscription 'payments-external' failed; it continues from its checkpoint in … ms". The store subscription `payments-external` reads the payment module's events and sends its answers to the other modules. It had already sent Dan's `PaymentAuthorized` when its transaction failed, before it could save its checkpoint. So it read the same event again from its old checkpoint, and sent it again.
- Both `forward PaymentExternalEventForwarder` spans, found with [`{ name = "forward PaymentExternalEventForwarder" && span.customerId = "91f764fc-d6d1-4d77-8778-cea8806936de" }`][dan], succeeded. The failure came after the handler, when the transaction was committed. The store subscription's `handle PaymentAuthorized` span, the parent of the first forward span, has the error, and the log says what the subscription did next.
- The orders module handled two `RecordOrderPaymentAuthorization` commands: [`{ span.customerId = "91f764fc-d6d1-4d77-8778-cea8806936de" && span.eventdriven.command.type = "RecordOrderPaymentAuthorization" }`][dan-record]. The first stored `OrderPaymentAuthorized`, and `OrderConfirmed` too if his stock was already reserved: for example from version `0` to `1`, or from `1` to `3`. The second has the same version before and after, and stored nothing.

**Why it did no harm**

The subscription sends the message first and saves its checkpoint after. If it fails in between, it sends the message again rather than lose it: that is at-least-once delivery.

```mermaid
sequenceDiagram
    participant Sub as payments-external
    participant Broker as payments-responses
    participant Orders as Orders module
    Sub->>Broker: PaymentAuthorized, messageId m1
    Broker->>Orders: m1
    Note over Orders: appends OrderPaymentAuthorized
    Sub--xSub: committing the checkpoint fails
    Note over Sub: reads the same event again,<br/>from the old checkpoint
    Sub->>Broker: PaymentAuthorized, messageId m1
    Broker->>Orders: m1
    Note over Orders: appends nothing:<br/>version after = version before
    Sub->>Sub: commits the checkpoint
``` The message's id comes from the stored event, so the copy has the same id. And the orders module's handling is [idempotent](../README.md#idempotent-handling): for the second copy, the order already had the authorization, so its decider answered with no events, and nothing was stored. At-least-once delivery plus idempotent handling has the same effect as delivering exactly once. Nothing needs to change.

In the code: the handler and the checkpoint share one transaction in [SubscriptionCheckpoints.java:48-65](../../src/main/java/io/eventdriven/core/subscriptions/SubscriptionCheckpoints.java#L48-L65), the message id comes from the event's id in [MessageContext.java:78-85](../../src/main/java/io/eventdriven/core/messaging/MessageContext.java#L78-L85), and a failed subscription logs and continues from its checkpoint in [PostgreSQLSubscription.java:152-164](../../src/main/java/io/eventdriven/core/eventstore/postgresql/PostgreSQLSubscription.java#L152-L164).

Read more: [Checkpointing the message processing](https://event-driven.io/en/checkpointing_message_processing/), on why a crash between the work and the checkpoint repeats the work, and [Outbox, Inbox patterns and delivery guarantees explained](https://event-driven.io/en/outbox_inbox_patterns_and_delivery_guarantees_explained/), on the three guarantees.

## 2. Eva's order stays in Processing

**What you find**

- The `ReserveStock` of Eva's order was handled **three times**, as [`{ name = "handle ReserveStock" && span.customerId = "3226d3c1-81d0-41bf-b7af-72f0adbfef2b" }`][eva] shows: once, then again 1 to 1.5 seconds later, then again 1 to 3 seconds later. The wait doubles each time, from 1 second, and a random part, the jitter, keeps many failing messages from retrying at the same moment. Each try failed, because the warehouse's stock check failed for her.
- After the last try, it went to [`shipments-requests-dlt`](http://localhost:8090/ui/clusters/e-commerce/all-topics/shipments-requests-dlt/messages) on Kafka, with the error message in the `kafka_dlt-exception-message` header. On RabbitMQ, it is in [`shipments-requests-dlq`](http://localhost:15672/#/queues/%2F/shipments-requests-dlq), and only its `x-death` header says what happened: rejected, from which queue, and how many times. RabbitMQ doesn't keep the error message.
- The alert **Dead letters** fired at once, in the [alert rules](http://localhost:3000/alerting/list). Eva's order stays in **Processing**: she paid, but nobody reserved her products.
- After you turn the fault off and publish the same `ReserveStock` again, the stock is reserved, and her order is confirmed. After you send her package, the payment is captured, and her order completes.
- The events that your publish caused carry Eva's correlation id and her customer id, taken from the headers you gave. The trace is a new one, started by your request to Springwolf. Without the headers, Springwolf UI publishes the message as a new request with a new correlation id and no customer. The events after it, up to her completed order, would take those over, so a search by her correlation id or her customer id wouldn't find the end of her purchase. Whoever sends a dead letter again is part of the flow, and has to give the message the ids of the flow it belongs to.
- If the 10 minutes after her payment pass first, the provider's hold ends. The payment records `PaymentAuthorizationExpired`, the order records `OrderPaymentFailed` and `OrderCanceled`, and the shipment releases the stock. The same happens to your own order when nobody sends its package in time. Publishing `ReserveStock` after that changes nothing: the order is already canceled.

**Does anything need to change?**

Not in the code. The failure outside the shop had to stop, and someone had to send the message again. A dead letter is the right place for a message like this reservation, which doesn't depend on the order of other messages: setting it aside lets the other customers' messages through. A message that can't even be read goes to the dead letters at once, without retries, because retrying can't help. A dead letter has a deadline, though: the provider held Eva's money for 10 minutes only. A message set aside costs nothing only while someone handles it in time; after that, the sale is lost. For messages that must be handled in order, such as the events of one stream, a dead letter would break the order. That is why the store subscriptions don't have one: see task 4.

**How the brokers retry.** Both brokers wait between tries with the same Spring `ExponentialBackOff`: 1 second first, doubled each time, plus the jitter, and two retries after the first try. On Kafka, Spring Kafka's `DefaultErrorHandler` retries the record, and its `DeadLetterPublishingRecoverer` publishes it to `<queue>-dlt` with the exception in the headers. On RabbitMQ, Spring AMQP's retry interceptor retries the message inside the listener. After the last try, the listener rejects the message without putting it back, and RabbitMQ moves it to the queue's dead-letter queue, `<queue>-dlq`. A message that can't be read skips the retries on both. [Retry policy](../README.md#retry-policy) compares them with the shop's other retries: the command handler's, the store subscriptions' and the web API's.

In the code: the back-off is [RetryBackOff.java](../../src/main/java/io/eventdriven/core/processing/RetryBackOff.java#L10-L15), with the 1 second from `messaging.retry.initial-interval` in [application.properties:24](../../src/main/resources/application.properties#L24). The retries and the dead letters are in [KafkaMessageBus.java:520-544](../../src/main/java/io/eventdriven/core/messaging/kafka/KafkaMessageBus.java#L520-L544) and [RabbitMQMessageBus.java:454-462](../../src/main/java/io/eventdriven/core/messaging/rabbitmq/RabbitMQMessageBus.java#L454-L462). On RabbitMQ, the message is rejected without being put back in its queue, in [RabbitMQMessageBus.java:421](../../src/main/java/io/eventdriven/core/messaging/rabbitmq/RabbitMQMessageBus.java#L421). Docs: Spring Kafka's [DefaultErrorHandler](https://docs.spring.io/spring-kafka/reference/kafka/annotation-error-handling.html#default-eh) and [Publishing Dead-letter Records](https://docs.spring.io/spring-kafka/reference/kafka/annotation-error-handling.html#dead-letters), and Spring AMQP's [Message Listeners and the Asynchronous Case](https://docs.spring.io/spring-amqp/reference/amqp/resilience-recovering-from-errors-and-broker-failures.html#async-listeners).

Read more: [Requeuing Roulette in Event-Driven Architecture and Messaging](https://event-driven.io/en/requeuing_roulette_in_messaging/), on why putting a message back in its queue breaks the order and can block the messages behind it, and [On rebuilding read models, Dead-Letter Queues and Why Letting Go is Sometimes the Answer](https://event-driven.io/en/rebuilding_read_models_skipping_events/), which builds the same kind of place for events that couldn't be handled: "essentially a Dead Letter Queue (DLQ)".

## 3. The broker is unreachable

**What you find**

- **You can check out.** The cart stores `ShoppingCartCheckedOut` in the event store, which doesn't need the broker. But the order doesn't appear: the store subscription `shopping-carts-external` can't send the event to the orders module. Paying on the sandbox page fails, because the provider's confirmation goes over the broker, and the page shows an error.
- **Subscription lag**, on the [Purchases](http://localhost:3000/d/purchases) dashboard, grows for `shopping-carts-external`, the store subscription that sends the carts' events to the broker. The other `*-external` subscriptions have little to send: while no checkout reaches the orders module, no order is placed, and no payment or shipment starts. After a minute, the alert **Views falling behind** fires and names them.
- [Loki][loki] shows the errors from sending, and each subscription's "failed; it continues from its checkpoint".
- `messages` has your `ShoppingCartCheckedOut`: the [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one purchase" shows it. When you run "Subscription checkpoints" twice, a minute apart, those subscriptions' `last_processed_position` stays the same, while `last_position_in_store` grows with every checkout.
- When the outage ends, the subscriptions continue from their checkpoints and send everything that waited. The waiting orders are placed, and the lag goes down. An order's `placedAt` is when the orders module placed it, after the outage, not when you checked out: the checkout is in the cart's `ShoppingCartCheckedOut`.
- If you stop the real broker with `docker compose stop kafka`, the Kafka client's own error shows in the logs: sending fails after 4 seconds, with "Expiring 1 record(s) for <topic>-<partition>:4000 ms has passed since batch creation". The consumers losing their connection doesn't show, because the client logs it as a warning, and the shop logs only the errors of its libraries. When the broker is back, the orders are placed the same way.

**Why nothing was lost**

A subscription moves its checkpoint only after it sent the message. While the broker is down, the events stay in the event store and wait. That is the outbox pattern, with the event store as the outbox: the shop stores the change and the message to send in one write, and sends later. Nothing needs to change.

The sample's README explains it in [Delivering messages reliably](../../README.md#delivering-messages-reliably). Read more: [Outbox, Inbox patterns and delivery guarantees explained](https://event-driven.io/en/outbox_inbox_patterns_and_delivery_guarantees_explained/).

## 4. Finn's package and the order statuses

**What you find**

- Finn's order status doesn't show his package or its tracking number, though his order's stream has `OrderPackageSent`, with a tracking number of 313 characters. His order's later events reach the view.
- Your own order's page keeps updating: the subscription went on.
- [Loki][loki-order-statuses] shows `order-statuses` failing twice with "value too long for type character varying(255)", from PostgreSQL. The third time, it logs "Subscription 'order-statuses' dead-lettered the event at Checkpoint[…] after 3 attempts; it goes on with the next one". **Dead letters** fires. **Views falling behind** doesn't: the lag stays short.
- In [pgweb](http://localhost:8081), the table `subscription_dead_letters` has Finn's `OrderPackageSent`, with its position and the reason, `org.postgresql.util.PSQLException: ERROR: value too long for type character varying(255)`. The `order-statuses` checkpoint is past it.
- Turning the fault off doesn't change Finn's order status. His event is stored, and so is the dead letter. Only his next packages are fine.

**Does anything need to change?**

Yes, two things. The view has to hold what the warehouse sends: `tracking_number` is a `varchar(255)`, and the warehouse sent more. Or the shipments module checks the warehouse's data before it records it as its own fact: what an outside system sends is [a rumour](../README.md#our-facts-and-their-rumours). Then Finn's dead-lettered event has to be handled again. The shop can't do that yet: the dead letter only says which event and why.

Why the subscription set the event aside: this failure happens the same way on every attempt. Retrying it forever would stop the order statuses of every customer after Finn, for good, and the alert would say only that the view is behind. So after three attempts, the subscription records the event with the reason and goes on. It keeps retrying only a failure that may go away, such as a lost connection or the unreachable broker of task 3: setting a forwarder's event aside there would lose the message.

Setting an event aside has a cost: Finn's order status is wrong until someone handles his event again. "A DLQ is only helpful if it's monitored, processed, and understood why messages end up there. Otherwise, it's just a fancy way to lose data slowly rather than immediately." ([On rebuilding read models, Dead-Letter Queues and Why Letting Go is Sometimes the Answer](https://event-driven.io/en/rebuilding_read_models_skipping_events/)) Skipping it with no record would be worse: the view would miss Finn's package, and nothing would say so.

In the code: the subscription decides in [SubscriptionProgress.java:59](../../src/main/java/io/eventdriven/core/eventstore/SubscriptionProgress.java#L59) and [SubscriptionProgress.java:97](../../src/main/java/io/eventdriven/core/eventstore/SubscriptionProgress.java#L97), and stores the dead letter with its checkpoint in [SubscriptionCheckpoints.java:68](../../src/main/java/io/eventdriven/core/subscriptions/SubscriptionCheckpoints.java#L68).

Read more: [Checkpointing the message processing](https://event-driven.io/en/checkpointing_message_processing/).

## The ticket

Finn's page doesn't show his package because the warehouse sent a tracking number longer than the order status view stores. PostgreSQL refused it on every attempt, so the store subscription `order-statuses` set his `OrderPackageSent` aside as a dead letter and went on with the other customers. His page is right only after the view can hold the tracking number and his event is handled again.

For the four tasks: Dan's copy, Eva's dead letter and the outage need no change in the code, although Eva's message had to be sent again by hand, within her payment's 10 minutes. Finn's case needs the view or the check of the warehouse's data fixed, and his event handled again.

## Asking the agent

**Why Dan's `PaymentAuthorized` came twice.** The `grafana` server shows the `payments-external` error in Loki. The `postgres` server shows that subscription's checkpoint. On Kafka, the `kafbat` server shows the two messages with one `messageId`. On RabbitMQ, the `grafana` server shows two spans that took the same message from the queue.

Check its answer against these facts:

- Both forward spans succeeded.
- The failure came after them, when the transaction was committed. The `handle PaymentAuthorized` span around the first forward span shows it.

**What happened to Eva's order.** On Kafka, the `kafbat` server reads the dead letter on `shipments-requests-dlt`, with the error message in its header. On RabbitMQ, the `rabbitmq` server reads it from `shipments-requests-dlq`, where only `x-death` says it was rejected, not why.

Check its answer against these facts:

- The servers can't send anything, so the agent can't send the message again.
- You send it again in Springwolf UI, after the fault is off.

**Why orders don't appear during the outage.** The `postgres` server shows the subscriptions' checkpoints against the highest `global_position` in `messages`, twice, a minute apart. The `grafana` server shows the lag and the errors. After the outage, the `kafbat` server shows the consumer lag, and the `rabbitmq` server the queue depths.

Check its answer against these facts:

- No event was lost.
- The highest `global_position` in `messages` kept growing while the checkpoints in `processor_checkpoints` stood still, so the events were stored and waited.

**Why Finn's order page doesn't show his package.** The `grafana` server shows the `order-statuses` errors and the dead-letter line in Loki, and the **Dead letters** alert. The `postgres` server reads `subscription_dead_letters`, Finn's order stream and his row in `order_status`.

Check its answer against these facts:

- The order statuses didn't stop: only Finn's package is missing from his row in `order_status`.
- Turning the fault off doesn't fix his page. His event is in `subscription_dead_letters`, and it has to be handled again once the view can store it.

[loki-failed]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22loki%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22loki%22%2C%22uid%22%3A%22loki%22%7D%2C%22query%22%3A%22%7Bservice_name%3D%5C%22e-commerce%5C%22%7D%20%7C%3D%20%5C%22failed%5C%22%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[loki]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22loki%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22loki%22%2C%22uid%22%3A%22loki%22%7D%2C%22query%22%3A%22%7Bservice_name%3D%5C%22e-commerce%5C%22%7D%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[loki-order-statuses]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22loki%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22loki%22%2C%22uid%22%3A%22loki%22%7D%2C%22query%22%3A%22%7Bservice_name%3D%5C%22e-commerce%5C%22%7D%20%7C%3D%20%5C%22order-statuses%5C%22%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[dan]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%7B%20name%20%3D%20%5C%22forward%20PaymentExternalEventForwarder%5C%22%20%26%26%20span.customerId%20%3D%20%5C%2291f764fc-d6d1-4d77-8778-cea8806936de%5C%22%20%7D%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[dan-record]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%7B%20span.customerId%20%3D%20%5C%2291f764fc-d6d1-4d77-8778-cea8806936de%5C%22%20%26%26%20span.eventdriven.command.type%20%3D%20%5C%22RecordOrderPaymentAuthorization%5C%22%20%7D%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[eva]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%7B%20name%20%3D%20%5C%22handle%20ReserveStock%5C%22%20%26%26%20span.customerId%20%3D%20%5C%223226d3c1-81d0-41bf-b7af-72f0adbfef2b%5C%22%20%7D%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
