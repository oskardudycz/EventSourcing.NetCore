# Exercise 5: Delivery guarantees, the solution

Words from the kit's list used here: [at-least-once delivery](../README.md#at-least-once-delivery), [idempotent handling](../README.md#idempotent-handling), [outbox pattern](../README.md#outbox-pattern), [store subscription and checkpoint](../README.md#store-subscription-and-checkpoint), [dead letter](../README.md#dead-letter), [revision and global position](../README.md#revision-and-global-position), [correlation id and causation id](../README.md#correlation-id-and-causation-id).

## 1. Dan's authorization comes twice

**What you find**

- [`payments-responses`](http://localhost:8090/ui/clusters/e-commerce/all-topics/payments-responses/messages), searched for `91f764fc-d6d1-4d77-8778-cea8806936de-1`, has **two** messages of Dan's `PaymentAuthorized`, with the **same** `messageId`.
- [Loki][loki-failed] shows "Subscription 'MartenEventPublisher' failed; it continues from its checkpoint in … ms", with the error "The database connection was lost before the commit". The store subscription `MartenEventPublisher` of the payments module reads the module's events and hands them to `PaymentExternalEventForwarder`, which sends the answers to the other modules. It had already sent Dan's `PaymentAuthorized` when its transaction failed, before it could save its checkpoint. So about a second later it handled the same event again, and sent it again.
- Both `process PaymentExternalEventForwarder` spans, found with [`{ name = "process PaymentExternalEventForwarder" && span.customerId = "91f764fc-d6d1-4d77-8778-cea8806936de" }`][dan], succeeded. The failure came after the handler, when the transaction was committed. The store subscription's `handle PaymentAuthorized` span, the parent of the first `process` span, has the error, and the log says what the subscription did next.
- The orders module handled two `RecordOrderPaymentAuthorization` commands: [`{ span.customerId = "91f764fc-d6d1-4d77-8778-cea8806936de" && span.eventdriven.command.type = "RecordOrderPaymentAuthorization" }`][dan-record]. The first stored `OrderPaymentAuthorized`, and `OrderConfirmed` too if his stock was already reserved: for example from version `1` to `2`, or from `2` to `4`. The second has the same version before and after, and stored nothing.

**Why it did no harm**

The subscription sends the message first and saves its checkpoint after. If it fails in between, it sends the message again rather than lose it: that is at-least-once delivery.

```mermaid
sequenceDiagram
    participant Sub as MartenEventPublisher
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

In the code: the subscription handles each event inside a Polly retry, and logs each failed attempt, in [MartenEventPublisher.cs:26-57](../../../../Core.Marten/Subscriptions/MartenEventPublisher.cs#L26-L57) and [:66-81](../../../../Core.Marten/Subscriptions/MartenEventPublisher.cs#L66-L81). Marten saves the checkpoint only after the subscription has handled its events. The handled event's id becomes the metadata's message id in [MartenEventPublisher.cs:108-117](../../../../Core.Marten/Subscriptions/MartenEventPublisher.cs#L108-L117), and the published message's id is derived from it in [MessageContext.cs:267-274](../../../../Core/Messaging/MessageContext.cs#L267-L274).

Read more: [Checkpointing the message processing](https://event-driven.io/en/checkpointing_message_processing/), on why a crash between the work and the checkpoint repeats the work, and [Outbox, Inbox patterns and delivery guarantees explained](https://event-driven.io/en/outbox_inbox_patterns_and_delivery_guarantees_explained/), on the three guarantees.

## 2. Eva's order stays in Processing

**What you find**

- The `ReserveStock` of Eva's order was handled **three times**, as [`{ name = "handle ReserveStock" && span.customerId = "3226d3c1-81d0-41bf-b7af-72f0adbfef2b" }`][eva] shows: once, then again 1 to 1.5 seconds later, then again 2 to 2.5 seconds later. The wait doubles each time, from 1 second, and a random part of up to half a second, the jitter, keeps many failing messages from retrying at the same moment. Each try failed, because the warehouse's stock check failed for her.
- After the last try, it went to [`shipments-requests-dlt`](http://localhost:8090/ui/clusters/e-commerce/all-topics/shipments-requests-dlt/messages) on Kafka, with the error message in the `kafka_dlt-exception-message` header, the exception's type in `kafka_dlt-exception-fqcn` and the number of tries in `kafka_deliveryAttempt`. The bus also logs "Message of type orders:reserve_stock:v1 moved to shipments-requests-dlt after 3 attempts". On RabbitMQ, it is in [`shipments-requests-dlq`](http://localhost:15672/#/queues/%2F/shipments-requests-dlq), and only its `x-death` header says what happened: rejected, from which queue, and how many times. RabbitMQ doesn't keep the error message.
- The alert **Dead letters** fired at once, in the [alert rules](http://localhost:3000/alerting/list). Eva's order stays in **Processing**: she paid, but nobody reserved her products.
- After you turn the fault off and publish the same `ReserveStock` again, the stock is reserved, and her order is confirmed. After you send her package, the payment is captured, and her order completes.
- The events that your publish caused carry Eva's correlation id and her customer id, taken from the headers you gave. The trace is a new one, started by your request to `POST /messages`. Without the headers, `POST /messages` publishes the message as a new request with a new correlation id and no customer. The events after it, up to her completed order, would take those over, so a search by her correlation id or her customer id wouldn't find the end of her purchase. Whoever sends a dead letter again is part of the flow, and has to give the message the ids of the flow it belongs to.
- If the 10 minutes after her payment pass first, the provider's hold ends. The payment records `PaymentAuthorizationExpired`, and the order records `OrderPaymentFailed`. Her stock was never reserved, so the order isn't canceled: it waits for a new payment, as after a declined card, and offers **Retry payment**. Your own order, whose stock was reserved and which was confirmed, records `OrderPaymentFailed` and `OrderCanceled` when nobody sends its package in time, and the shipment releases the stock.

**Does anything need to change?**

Not in the code. The failure outside the shop had to stop, and someone had to send the message again. A dead letter is the right place for a message like this reservation, which doesn't depend on the order of other messages: setting it aside lets the other customers' messages through. A message that can't even be read goes to the dead letters at once, without retries, because retrying can't help. A dead letter has a deadline, though: the provider held Eva's money for 10 minutes only. A message set aside costs nothing only while someone handles it in time; after that, the sale is lost. For messages that must be handled in order, such as the events of one stream, a dead letter would break the order. That is why the store subscriptions don't have one: see task 4.

**How the brokers retry.** Both buses wait between tries with the same Polly retry: 1 second first, doubled each time, plus the jitter, and two retries after the first try. On Kafka, the bus retries the record inside the consumer, then publishes it to `<queue>-dlt`, with its headers and the exception in headers of its own, and commits its offset. On RabbitMQ, the bus retries the message inside the consumer too. After the last try, it rejects the message without putting it back, and RabbitMQ moves it to the queue's dead-letter queue, `<queue>-dlq`. A message that can't be read skips the retries on both. [Retry policy](../README.md#retry-policy) compares them with the shop's other retries: the command handler's, the store subscriptions' and the web API's.

In the code: the back-off is [RetryBackOff.cs](../../../../Core/Messaging/RetryBackOff.cs#L9-L16), with the 1 second from `Messaging:Retry:InitialInterval` in [KafkaMessageBusOptions.cs:17](../../../../Core.Kafka/Messaging/KafkaMessageBusOptions.cs#L17). [MessageFailureStrategy.cs](../../../../Core/Messaging/MessageFailureStrategy.cs#L11-L18) sends an unreadable message to the dead letters at once. The retries and the dead letters are in [KafkaMessageBus.cs:303-348](../../../../Core.Kafka/Messaging/KafkaMessageBus.cs#L303-L348) and [RabbitMQMessageBus.cs:321-346](../../../../Core.RabbitMQ/Messaging/RabbitMQMessageBus.cs#L321-L346). On RabbitMQ, the message is rejected without being put back in its queue, in [RabbitMQMessageBus.cs:342](../../../../Core.RabbitMQ/Messaging/RabbitMQMessageBus.cs#L342). Docs: Polly's [retry strategy](https://www.pollydocs.org/strategies/retry.html), and RabbitMQ's [Dead Letter Exchanges](https://www.rabbitmq.com/docs/dlx).

Read more: [Requeuing Roulette in Event-Driven Architecture and Messaging](https://event-driven.io/en/requeuing_roulette_in_messaging/), on why putting a message back in its queue breaks the order and can block the messages behind it, and [On rebuilding read models, Dead-Letter Queues and Why Letting Go is Sometimes the Answer](https://event-driven.io/en/rebuilding_read_models_skipping_events/), which builds the same kind of place for events that couldn't be handled: "essentially a Dead Letter Queue (DLQ)".

## 3. The broker is unreachable

**What you find**

- **You can check out.** The cart stores `ShoppingCartCheckedOut` in the event store, which doesn't need the broker. But the order doesn't appear: the store subscription `shopping-carts-external` can't send the event to the orders module. Paying on the sandbox page fails, because the provider's confirmation, `ConfirmPaymentAuthorization`, goes over the broker, and its publish throws "The message broker is unreachable".
- **Subscription lag**, on the [Purchases](http://localhost:3000/d/purchases) dashboard, grows for `shopping-carts-external`, the store subscription that sends the carts' events to the broker. The other modules' `MartenEventPublisher` subscriptions have little to send: while no checkout reaches the orders module, no order is placed, and no payment or shipment starts. After a minute, the alert **Views falling behind** fires and names them.
- [Loki][loki] shows "Subscription 'shopping-carts-external' failed; it continues from its checkpoint in … ms", with the error "The message broker is unreachable", once for each attempt. The bus itself logs nothing: the error goes up to the subscription.
- The carts module's `mt_events` has your `ShoppingCartCheckedOut`: the [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one purchase" shows it. When you run "Subscription checkpoints" twice, a minute apart, the `last_processed_seq_id` of `shopping-carts-external:All` stays the same, while `last_seq_id_in_store` grows with every checkout.
- When the outage ends, the subscriptions continue from their checkpoints and send everything that waited. The waiting orders are placed, and the lag goes down. An order's `placedAt` is when the orders module placed it, after the outage, not when you checked out: the checkout is in the cart's `ShoppingCartCheckedOut`.
- If you stop the real broker with `docker compose stop kafka`, the Kafka client's own error shows in the subscription's log line instead: sending fails after 4 seconds, two fifths of the 10 seconds of `Messaging:Kafka:PublishTimeout`. When the broker is back, the orders are placed the same way.

**Why nothing was lost**

A subscription moves its checkpoint only after it sent the message. While the broker is down, the events stay in the event store and wait. That is the outbox pattern, with the event store as the outbox: the shop stores the change and the message to send in one write, and sends later. Nothing needs to change.

The sample's README explains it in [Delivering messages reliably](../../README.md#delivering-messages-reliably). Read more: [Outbox, Inbox patterns and delivery guarantees explained](https://event-driven.io/en/outbox_inbox_patterns_and_delivery_guarantees_explained/).

## 4. Finn's package and the order statuses

**What you find**

- Finn's order status doesn't show his package or its tracking number, though his order's stream has `OrderPackageSent`, with a tracking number of 313 characters. His order's later events reach the view.
- Your own order's page keeps updating: the subscription went on.
- [Loki][loki-order-statuses] shows `order-statuses` failing twice with "value too long for type character varying(255)", from PostgreSQL. The third time, it logs "Subscription 'order-statuses' dead-lettered the event at <sequence> after 3 attempts; it goes on with the next one". **Dead letters** fires. **Views falling behind** doesn't: the lag stays short.
- In [pgweb](http://localhost:8081), the table `orders_management_write.mt_doc_deadletterevent` has Finn's `OrderPackageSent`, with its sequence and the exception in `data`: the type `MartenCommandException` and the message "Failure to apply event #<sequence> …". PostgreSQL's reason is in the exception of the log lines in Loki. The `order-statuses` checkpoint is past it.
- Turning the fault off doesn't change Finn's order status. His event is stored, and so is the dead letter. Only his next packages are fine.

**Does anything need to change?**

Yes, two things. The view has to hold what the warehouse sends: `tracking_number` is a `varchar(255)`, and the warehouse sent more. Or the shipments module checks the warehouse's data before it records it as its own fact: what an outside system sends is [a rumour](../README.md#our-facts-and-their-rumours). Then Finn's dead-lettered event has to be handled again. The shop can't do that yet: the dead letter only says which event and why.

Why the subscription set the event aside: this failure happens the same way on every attempt. Retrying it forever would stop the order statuses of every customer after Finn, for good, and the alert would say only that the view is behind. So after three attempts, the subscription records the event with the reason and goes on. It keeps retrying only a failure that may go away, such as a lost connection or the unreachable broker of task 3: setting a forwarder's event aside there would lose the message.

Setting an event aside has a cost: Finn's order status is wrong until someone handles his event again. "A DLQ is only helpful if it's monitored, processed, and understood why messages end up there. Otherwise, it's just a fancy way to lose data slowly rather than immediately." ([On rebuilding read models, Dead-Letter Queues and Why Letting Go is Sometimes the Answer](https://event-driven.io/en/rebuilding_read_models_skipping_events/)) Skipping it with no record would be worse: the view would miss Finn's package, and nothing would say so.

In the code: the subscription decides in [MartenEventPublisher.cs:32](../../../../Core.Marten/Subscriptions/MartenEventPublisher.cs#L32) and [MartenEventPublisher.cs:142](../../../../Core.Marten/Subscriptions/MartenEventPublisher.cs#L142), and stores the dead letter in [MartenEventPublisher.cs:93](../../../../Core.Marten/Subscriptions/MartenEventPublisher.cs#L93). The order statuses are that subscription, [OrderStatusesSubscription](../../Orders/Orders/OrderStatuses/OrderStatusesSubscription.cs), and `tracking_number` is set in the orders module's [Config](../../Orders/Orders/Config.cs).

Read more: [Checkpointing the message processing](https://event-driven.io/en/checkpointing_message_processing/).

## The ticket

Finn's page doesn't show his package because the warehouse sent a tracking number longer than the order status view stores. PostgreSQL refused it on every attempt, so the store subscription `order-statuses` set his `OrderPackageSent` aside as a dead letter and went on with the other customers. His page is right only after the view can hold the tracking number and his event is handled again.

For the four tasks: Dan's copy, Eva's dead letter and the outage need no change in the code, although Eva's message had to be sent again by hand, within her payment's 10 minutes. Finn's case needs the view or the check of the warehouse's data fixed, and his event handled again.

## Asking the agent

**Why Dan's `PaymentAuthorized` came twice.** The `grafana` server shows the `MartenEventPublisher` error in the payments module's logs in Loki. The `postgres` server shows that subscription's checkpoint, `MartenEventPublisher:All` in `payments_management_write.mt_event_progression`. On Kafka, the `kafbat` server shows the two messages with one `messageId`. On RabbitMQ, the `grafana` server shows two spans that took the same message from the queue.

Check its answer against these facts:

- Both `process PaymentExternalEventForwarder` spans succeeded.
- The failure came after them, when the transaction was committed. The `handle PaymentAuthorized` span around the first `process` span shows it.

**What happened to Eva's order.** On Kafka, the `kafbat` server reads the dead letter on `shipments-requests-dlt`, with the error message in its header. On RabbitMQ, the `rabbitmq` server reads it from `shipments-requests-dlq`, where only `x-death` says it was rejected, not why.

Check its answer against these facts:

- The servers can't send anything, so the agent can't send the message again.
- You send it again with `POST /messages` in the orders module's Scalar API reference, after the fault is off.

**Why orders don't appear during the outage.** The `postgres` server shows the subscriptions' checkpoints in `mt_event_progression` against the highest `seq_id` in `mt_events`, twice, a minute apart. The `grafana` server shows the lag and the errors. After the outage, the `kafbat` server shows the consumer lag, and the `rabbitmq` server the queue depths.

Check its answer against these facts:

- No event was lost.
- The highest `seq_id` in `carts_management_write.mt_events` kept growing while the checkpoint of `shopping-carts-external:All` in `mt_event_progression` stood still, so the events were stored and waited.

**Why Finn's order page doesn't show his package.** The `grafana` server shows the `order-statuses` errors and the dead-letter line in Loki, and the **Dead letters** alert. The `postgres` server reads `orders_management_write.mt_doc_deadletterevent`, Finn's order stream and his row in `orders_management_read.mt_doc_orderstatusdocument`.

Check its answer against these facts:

- The order statuses didn't stop: only Finn's package is missing from his row in `mt_doc_orderstatusdocument`.
- Turning the fault off doesn't fix his page. His event is in `mt_doc_deadletterevent`, and it has to be handled again once the view can store it.

[loki-failed]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22loki%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22loki%22%2C%22uid%22%3A%22loki%22%7D%2C%22query%22%3A%22%7Bservice_name%3D%5C%22payments%5C%22%7D%20%7C%3D%20%5C%22failed%5C%22%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[loki]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22loki%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22loki%22%2C%22uid%22%3A%22loki%22%7D%2C%22query%22%3A%22%7Bservice_name%3D%5C%22carts%5C%22%7D%20%7C%3D%20%5C%22failed%5C%22%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[loki-order-statuses]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22loki%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22loki%22%2C%22uid%22%3A%22loki%22%7D%2C%22query%22%3A%22%7Bservice_name%3D%5C%22orders%5C%22%7D%20%7C%3D%20%5C%22order-statuses%5C%22%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[dan]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%7B%20name%20%3D%20%5C%22process%20PaymentExternalEventForwarder%5C%22%20%26%26%20span.customerId%20%3D%20%5C%2291f764fc-d6d1-4d77-8778-cea8806936de%5C%22%20%7D%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[dan-record]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%7B%20span.customerId%20%3D%20%5C%2291f764fc-d6d1-4d77-8778-cea8806936de%5C%22%20%26%26%20span.eventdriven.command.type%20%3D%20%5C%22RecordOrderPaymentAuthorization%5C%22%20%7D%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[eva]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%7B%20name%20%3D%20%5C%22handle%20ReserveStock%5C%22%20%26%26%20span.customerId%20%3D%20%5C%223226d3c1-81d0-41bf-b7af-72f0adbfef2b%5C%22%20%7D%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
