# Exercise 7: Ordering, the solution

Words from the kit's list used here: [our facts and their rumours](../README.md#our-facts-and-their-rumours), [summary event](../README.md#summary-event), [revision and global position](../README.md#revision-and-global-position), [queue order and processing order](../README.md#queue-order-and-processing-order), [causally related messages](../README.md#causally-related-messages), [grouping key](../README.md#grouping-key), [dead letter](../README.md#dead-letter), [predictable ids](../README.md#predictable-ids), [store subscription and checkpoint](../README.md#store-subscription-and-checkpoint).

## 1. Gaby's payment and stock answers

**What you find**

- The orders module handled Gaby's `PaymentAuthorized`, found with [`{ span.customerId = "b6f6dfed-a0fc-4fb6-aaad-599ecb433e33" && (name = "handle PaymentAuthorized" || name = "handle StockReserved") }`][gaby], under the `send payments-responses` span, so from the queue `orders-payments-responses`, about 20 seconds before her `StockReserved`, under `send shipments-responses`, so from `orders-shipments-responses`.
- Gaby's order stream, read with the [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one stream, with their metadata" and `'Order-b6f6dfed-a0fc-4fb6-aaad-599ecb433e33-1'`, has `OrderPaymentAuthorized` before `OrderStockReserved`, by `version`, and `OrderConfirmed` after both.

**Why the order was still confirmed**

The order asks for the payment and the stock at the same time. The two answers come back on two different channels, `payments-responses` and `shipments-responses`, so nobody knows which comes first. It's like two cash registers in a department store: each line moves in order, but nobody can say which line finishes first.

For the order, each answer from another module is a rumour, until the order records it as its own fact: `OrderPaymentAuthorized` and `OrderStockReserved`. The order keeps track of where the payment and the stock stand, and confirms once both are in, whichever came first. The order of the order's own stream, its `version`, is the order in which it learned things: "We're making a chaotic outside world linear based on the order of our observations."

Sorting by timestamps wouldn't help. The two answers come from different modules, whose clocks can differ, and a timestamp can't tell you that something is still missing. The order doesn't need the answers in a particular order. It needs both.

Nothing needs to change.

In the code: the order asks for both at once in [OrderSaga.cs:40-53](../../Orders/Orders/OrderSaga.cs#L40-L53), records each answer in [OrderDecider.RecordPaymentAuthorization and RecordStockReservation](../../Orders/Orders/OrderDecider.cs#L44-L81), keeps where each stands in [Order.cs:11-12](../../Orders/Orders/Order.cs#L11-L12), and confirms once both are in, in [OrderDecider.cs:203-206](../../Orders/Orders/OrderDecider.cs#L203-L206).

Read more: [Dealing with Race Conditions in Event-Driven Architecture with Read Models](https://event-driven.io/en/dealing_with_race_conditions_in_eda_using_read_models/) ("The events from external systems are rumours at best") and [Handling Events Coming in an Unknown Order](https://event-driven.io/en/strict_ordering_in_event_handling/).

## 2. Hugo cancels, then pays

**What you find**

- In Hugo's order stream, `'Order-b771d6a4-b683-4363-ab75-ae7b91f6ee07-1'`, `OrderCanceled` says `PaymentStatus` `NotAuthorized`: when Hugo canceled, the payment hadn't been authorized yet. It also says `ShipmentStatus` `NotReserved`: the stock was reserved, but its answer hadn't reached the order yet. When it arrives, right after the cancel, the order releases the stock with `OrderStockReleaseRequested`, appended by `RecordOrderStockReservation`, as in Ivy's case in task 3.
- Then the authorization arrives. [`{ span.eventdriven.stream.name = "Order-b771d6a4-b683-4363-ab75-ae7b91f6ee07-1" }`][hugo] shows the orders module handle `RecordOrderPaymentAuthorization` for the canceled order and record `OrderPaymentReleaseRequested`, which turns into the command `CancelPayment`.
- Hugo's payment stream, `'urn:ecommerce:payment:b771d6a4-b683-4363-ab75-ae7b91f6ee07-1'`, has the authorization, followed by the cancel. The [sandbox payments page](http://localhost:8080/sandbox/payments) shows the checkout session Hugo paid on, then `cancel`.
- No money is held for Hugo, and **Money lost** doesn't fire.

**Why**

The order decides what to do with an answer, also when the answer arrives after the order was canceled. A payment authorized for a canceled order holds money for nothing, so the order asks to release it. The ids are predictable, so the late answer finds the right order.

Nothing needs to change. The race article names when this works: "you have clear business rules for conflicts". Here the rule is clear, and releasing held money is cheap, unlike giving back money that was charged.

In the code: the late answer is handled in [OrderDecider.cs:51-55](../../Orders/Orders/OrderDecider.cs#L51-L55) and turned into `CancelPayment` in [OrderSaga.cs:109-110](../../Orders/Orders/OrderSaga.cs#L109-L110). The payment's id is made from the order's id in [OrderSaga.cs:46](../../Orders/Orders/OrderSaga.cs#L46), with [PaymentId.cs:9-16](../../Orders/Orders/Messaging/PaymentId.cs#L9-L16).

## 3. Ivy's stock arrives after the cancel

**What you find**

- The [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one purchase", with `ff6931a0-ff53-4a19-bd5d-fa442a513694-1`, shows Ivy's streams. `OrderCanceled` says `ShipmentStatus` `NotReserved`. Then the order records `OrderStockReleaseRequested`.
- Ivy's shipment stream has `StockReserved`, then `StockReleased`.

**Why**

It's the same rule as Hugo's, for the stock: an answer about something the order no longer wants is released, not ignored. If the order ignored it, Ivy's products would stay reserved for an order nobody will pay, and nothing would ever free them. The shop had exactly that bug until it was found while this exercise was written.

Nothing needs to change.

In the code: [OrderDecider.cs:71-72](../../Orders/Orders/OrderDecider.cs#L71-L72) and [OrderSaga.cs:112-113](../../Orders/Orders/OrderSaga.cs#L112-L113).

## 4. Your cart's changes

**What you find**

- The cart's stream has `ProductItemAddedToShoppingCart` twice, `ProductItemRemovedFromShoppingCart` once, and `ShoppingCartCheckedOut`.
- On Kafka, [`shopping_carts-external`](http://localhost:8090/ui/clusters/e-commerce/all-topics/shopping_carts-external/messages) has one message for your cart: `ShoppingCartCheckedOut`, with the final products and the total. On RabbitMQ, there is one `handle ShoppingCartCheckedOut` span on `orders-shopping_carts-external`.

**Why**

The cart sends the other modules one summary event at checkout, never each add and remove. So the order of the cart's own events can't get mixed up on the way to the orders module.

If the cart sent each add and remove, a remove could arrive before its add, and the orders module couldn't tell an add that is still on its way from a wrong remove. [Handling Events Coming in an Unknown Order](https://event-driven.io/en/strict_ordering_in_event_handling/) asks the same question, and answers: "Then don't bend it this way".

Nothing needs to change.

In the code: the summary event is [ShoppingCartCheckedOut.cs:58-64](../../Carts/Carts/Messaging/ShoppingCartCheckedOut.cs#L58-L64). The cart's forwarder, [ShoppingCartExternalEventForwarder](../../Carts/Carts/External/ShoppingCartExternalEventForwarder.cs#L9-L26), reads the cart's stored events and publishes this external event. It takes the customer, the products and the total from the cart's summary, which [ShoppingCartSummaryProjection](../../Carts/Carts/External/ShoppingCartSummaryProjection.cs) builds from the cart's stream up to the version of the event it forwards, in [ShoppingCartExternalEventForwarder.cs:15](../../Carts/Carts/External/ShoppingCartExternalEventForwarder.cs#L15).

Read more: [Internal and external events, or how to design event-driven API](https://event-driven.io/en/internal_external_events/).

## 5. Which number tells you something is missing

**What you find**

- `version` starts at 1 and goes 1, 2, 3, and so on, without gaps, within one stream.
- `seq_id` grows across all streams of the module's store, so within one stream it skips the numbers of other streams' events.
- `mt_event_progression` keeps one number for each subscription, `last_seq_id`, and one more row, `HighWaterMark`, which Marten keeps for itself.
- Some `seq_id` numbers belong to no event. Each is a number that a transaction took and then rolled back. In this scenario, a write fails once a minute on purpose, as failed writes do in production. A sequence doesn't give a number back when a transaction rolls back. No tool shows that write: it takes its number and rolls back without a span or a log line, so the gaps are the only trace of it, about a minute apart.

**Why**

`version` is the stream's revision: it grows by exactly one with each event of that stream. The cart's `ETag` in exercise 6 is that number. `seq_id` comes from a PostgreSQL sequence, which Marten creates for each store as `mt_events_sequence`. A transaction takes its number before it commits, and doesn't give it back if it rolls back, so the numbers have gaps. Transactions can also commit in a different order from their numbers. That's why Marten's daemon reads only up to its high water mark: the `seq_id` below which no transaction is still running, the `HighWaterMark` row in `mt_event_progression`.

So only the revision can tell you that an event is missing: version 5 after version 3 means one is missing. A gap in `seq_id` means nothing.

Nothing needs to change.

Read more: [Handling Events Coming in an Unknown Order](https://event-driven.io/en/strict_ordering_in_event_handling/), [Let's talk about positions in event stores](https://event-driven.io/en/lets_talk_about_positions_in_event_stores/) and [How Postgres sequences issues can impact your messaging guarantees](https://event-driven.io/en/ordering_in_postgres_outbox/).

## 6. Two consumers per queue

**What you find**

- Each queue in the [RabbitMQ management UI](http://localhost:15672) shows two consumers, and every purchase still completes.

**Why the purchases don't break**

Two consumers can only mix up messages that are in one queue at the same time. The shop's own commands wait for the answer to the one before, and the cart sends one summary event. So the messages the shop sends itself that sit in a queue together belong to different orders, and messages of different orders don't depend on each other. The exception is messages from outside that don't wait for each other, such as the warehouse's in task 7.

**What happens to a message that fails**

Neither broker puts it back in its queue. On RabbitMQ, the bus tries it again inside the consumer, and then rejects it to its `-dlq` queue. On Kafka, the bus tries it again inside the consumer, and then sends it to `<queue>-dlt` and goes on. Putting a failed message back in its queue would be a gamble on where it lands: RabbitMQ puts it back "to its original position in its queue, if possible", and putting it back at once can make the same messages fail again and again while the rest wait. After a dead letter, the order for that key is broken anyway: the messages behind it are handled without it. [Retry policy](../README.md#retry-policy) has the numbers of tries and waits.

Nothing needs to change, for the shop's own flows.

In the code: the key on Kafka is the record's key in [KafkaMessageBus.cs:387-388](../../../../Core.Kafka/Messaging/KafkaMessageBus.cs#L387-L388), and the Kafka client picks the partition from it. The second consumer of each queue is started in [KafkaMessageBus.cs:58-80](../../../../Core.Kafka/Messaging/KafkaMessageBus.cs#L58-L80) and [RabbitMQMessageBus.cs:58-80](../../../../Core.RabbitMQ/Messaging/RabbitMQMessageBus.cs#L58-L80). On RabbitMQ, the bus retries a failed message in [RabbitMQMessageBus.cs:321-330](../../../../Core.RabbitMQ/Messaging/RabbitMQMessageBus.cs#L321-L330), then rejects it without putting it back in [RabbitMQMessageBus.cs:342](../../../../Core.RabbitMQ/Messaging/RabbitMQMessageBus.cs#L342), so RabbitMQ moves it to `<queue>-dlq`. On Kafka, the bus retries it and then publishes it to `<queue>-dlt` in [KafkaMessageBus.cs:303-348](../../../../Core.Kafka/Messaging/KafkaMessageBus.cs#L303-L348).

Read more: [Requeuing Roulette in Event-Driven Architecture and Messaging](https://event-driven.io/en/requeuing_roulette_in_messaging/) and [Ordering, Grouping and Consistency in Messaging systems](https://event-driven.io/en/ordering-grouping-and-consistency/).

## 7. Igor's package

**What you find**

- **Switch off:** Igor's shipment ends as `Delivered`, about 30 seconds late. Handling his `ConfirmPackageSent` is slow, and `shipments-internal` has one consumer, so every message behind it waits. The depth of [`shipments-internal`](http://localhost:15672/#/queues/%2F/shipments-internal) on RabbitMQ, or its consumer lag in [Kafbat UI](http://localhost:8090) › **Consumers**, goes up for that time. On RabbitMQ the waiting messages show as **Unacked**, not **Ready**: the one consumer has already taken them, up to 250 at a time, and handles them one by one. As the grouping article puts it: "A slow task in one group delays all subsequent tasks in that group."
- **Switch on, RabbitMQ:** the second consumer takes `DeliverPackage` while the first is still busy with `ConfirmPackageSent`. In [Tempo][tempo], `handle ConfirmPackageSent` starts first but takes about 30 seconds, and `handle DeliverPackage` starts a few milliseconds later and ends inside it. So the delivery is decided first, with `eventdriven.stream.version.before` equal to `.after`: nothing was stored. The warehouse page says the package was delivered, but Igor's shipment stream ends with `PackageWasSent`. Loki and the alerts show nothing: the delivery was lost without an error. The other shipments no longer wait.
- The order page and the order status view say the same for every one of Igor's orders, delivered or not: `Completed`, with the shipment `Sent`. The orders module doesn't follow the delivery. Only his shipment stream and the warehouse page tell the two apart.
- **Switch on, Kafka:** each consumer group has two members, and each reads its own partitions. All the messages of one key go to one partition, and one member reads them, in order: an order's messages have a key such as `ecommerce.order.<order id>`, and Igor's two messages have his shipment's. So Igor's shipment ends as `Delivered`; only his partition waits.

**Why**

The warehouse's `ConfirmPackageSent` and `DeliverPackage` are causally related: a delivery only makes sense after the package was sent. But nothing makes the warehouse wait for the shop to handle the first before it sends the second. Both go to `shipments-internal` with the shipment's id as their key. A shipment that isn't marked as sent ignores a delivery. With one consumer per queue, or with messages grouped by key, the two stay in order. With two consumers on one RabbitMQ queue, they don't: the order in the queue isn't the order of processing.

```mermaid
sequenceDiagram
    participant Warehouse
    participant Queue as shipments-internal
    participant C1 as Consumer 1
    participant C2 as Consumer 2
    participant Stream as Igor's shipment stream
    Warehouse->>Queue: ConfirmPackageSent
    Warehouse->>Queue: DeliverPackage
    Queue->>C1: ConfirmPackageSent
    Queue->>C2: DeliverPackage
    C2->>Stream: read: not sent yet
    Note over C2: decides no events:<br/>version after = version before
    C1->>Stream: append PackageWasSent, 30 seconds later
```

On Kafka, both messages have the shipment's key, so they land on one partition, which one consumer reads in order: `DeliverPackage` waits for `ConfirmPackageSent`.

**Does anything need to change?**

Yes, if the switch were on in production. Each fix has a cost:

- One consumer per queue, or grouping by shipment id: on RabbitMQ with a consistent-hash exchange or a queue per group; on Kafka the key already does it. That keeps the order, but costs throughput, and one slow message holds up its whole group.
- The shipment records a delivery that arrives before the send, and keeps it until the send arrives. It treats the warehouse's messages as rumours that can come in any order, at the cost of more states to handle.
- The warehouse puts a revision number on its messages, so the shop can see that one is missing and wait for it. The sender has to provide the numbers, and the receiver has to keep the messages that wait.

The sample's code stays as it is, because the switch is off by default.

In the code: the sandbox warehouse sends both messages in [SandboxWarehouse.cs:111-131](../../Shipments/Shipments/Sandbox/SandboxWarehouse.cs#L111-L131), both go to `shipments-internal` with the shipment's key in [ShipmentsMessaging.cs:33-38](../../Shipments/Shipments/ShipmentsMessaging.cs#L33-L38), and the shipment ignores a delivery before the send in [ShipmentDecider.cs:65-68](../../Shipments/Shipments/ShipmentDecider.cs#L65-L68).

Read more: the [Events Ordering guide](https://event-driven.io/en/guides/events-ordering/), [Requeuing Roulette in Event-Driven Architecture and Messaging](https://event-driven.io/en/requeuing_roulette_in_messaging/), [Ordering, Grouping and Consistency in Messaging systems](https://event-driven.io/en/ordering-grouping-and-consistency/) and [The Order of Things: Why You Can't Have Both Speed and Ordering in Distributed Systems](https://event-driven.io/en/the-order-of-things-why-you-cant/).

## The ticket

The warehouse sent Igor's package and then delivered it. With two consumers on the queue, the shop handled the delivery first. The shipment wasn't marked as sent yet, so it ignored the delivery, and then recorded the send. Nothing logged an error, because ignoring a message that comes too early is how the shipment says "not now". It needs a change if the switch stays on: pick one of the three fixes of task 7, and say what it costs.

## Asking the agent

For each question, the servers that show the answer:

- **Gaby's answers:** the `postgres` server shows her order stream by `version`, and the `grafana` server the two spans with their queues.
- **Hugo's money:** the `postgres` server shows his payment stream's last event, and the `grafana` server the **Money lost** alert.
- **Ivy's products:** the `postgres` server shows her shipment stream's last event, and the `grafana` server the `ReleaseStock` span.
- **Your cart:** the `postgres` server shows the cart's stream. On Kafka, the `kafbat` server shows the messages on `shopping_carts-external`. On RabbitMQ, only the span shows it, because consumed messages aren't kept.
- **A missing event:** the `postgres` server shows the stream's `version` values.
- **Two consumers:** the `rabbitmq` server shows the consumers of each queue, or the `kafbat` server the members of each consumer group. The `postgres` server shows each order's stream.
- **Igor's package:** the `grafana` server shows the two spans, their order and the equal versions, and the `postgres` server his shipment stream's last event. The warehouse's side is on the sandbox warehouse page, which no server reads.

Check its answers against these facts:

- Gaby's payment answer was handled before her stock answer, although the stock was asked for at the same time.
- A gap in `seq_id` doesn't mean an event is missing. Only `version` can show that.
- Two consumers don't break the order of every purchase. They can only mix up messages that are in one queue together.
- Igor's delivery wasn't recorded: its span stored nothing, and his shipment stream ends with `PackageWasSent`, although no error was logged.

[tempo]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[gaby]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%7B%20span.customerId%20%3D%20%5C%22b6f6dfed-a0fc-4fb6-aaad-599ecb433e33%5C%22%20%26%26%20%28name%20%3D%20%5C%22handle%20PaymentAuthorized%5C%22%20%7C%7C%20name%20%3D%20%5C%22handle%20StockReserved%5C%22%29%20%7D%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[hugo]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%7B%20span.eventdriven.stream.name%20%3D%20%5C%22Order-b771d6a4-b683-4363-ab75-ae7b91f6ee07-1%5C%22%20%7D%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
