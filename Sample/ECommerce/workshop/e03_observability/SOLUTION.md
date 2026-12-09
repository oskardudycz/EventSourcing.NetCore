# Exercise 3: Observability, the solution

Words from the kit's list used here: [correlation id and causation id](../README.md#correlation-id-and-causation-id), [trace context](../README.md#trace-context), [outbox pattern](../README.md#outbox-pattern), [store subscription](../README.md#store-subscription-and-checkpoint), [dead letter](../README.md#dead-letter).

## 1. What the dashboards and alerts say about Ben

**What you find**

Nothing. Ben's order completed, so the [Purchases](http://localhost:3000/d/purchases) dashboard counts it like any other, and none of the [alert rules](http://localhost:3000/alerting/list) fires. Every message was handled, and every number the dashboards and alerts watch is normal.

To catch Ben's case, an alert would have to watch for something like "a span that takes a message from `payments-responses` and has no parent". Nobody writes that alert before they have seen the problem.

**Why**

Dashboards and alerts answer questions you thought of in advance: the alerts in [observability/alerting/ecommerce.yaml](../../observability/alerting/ecommerce.yaml) watch for failing payments, refused captures, money lost, a broken checkout, views falling behind, dead letters, failing commands and HTTP errors. Ben's case isn't one of them. A question you didn't think of in advance needs the traces, where you can ask it after the fact. That is why support found Ben's case, and no alert did.

Read more: [Making your system observability predictable](https://event-driven.io/en/making-your-system-observability/), which says "Predefined dashboards showing metrics are great for tracking known unknowns", and [When Logs and metrics are not enough](https://event-driven.io/en/when-logs-and-metrics-arent-enough/).

## 2. Follow the ids of your purchase

**What you find**

- **Two correlation ids,** leaving out the products you added, because each **Add to cart** starts its own.
  - **Check out** starts the first. `ShoppingCartCheckedOut`, `OrderPlaced`, `PaymentAuthorizationRequested`, `StockReserved` and `OrderStockReserved` share it, and so do the commands between them: `PlaceOrder`, `AuthorizePayment` and `ReserveStock`.
  - **Pay now** starts the second, with `CheckoutSessionCreated`. `PaymentAuthorized`, `OrderPaymentAuthorized`, `OrderConfirmed` and everything after them share it.
  - The order is confirmed by whichever answer comes last, the payment's or the stock's, and `OrderConfirmed` and everything after it take that answer's id. If you paid before the stock was reserved, they carry the checkout's id instead. Ben's purchase shows that: his payment was authorized before his stock was reserved.
- **The causation ids:** each event's causation id is the id of the message that caused it, and none of those messages is in the database. An event stored by a handler points to the command it handled. Commands aren't stored: they only travel over the broker. You find their ids in [Tempo][tempo], as `messaging.message.id` on the span that handled them (`{ span.messaging.message.id = "<causation id>" }`), and on the broker, as `messageId`. A command in turn points to the message that caused it, often a record on another module's channel, such as the `ShoppingCartCheckedOut` on `shopping_carts-external` that caused `PlaceOrder`. That record has its own `messageId` and points to the stored event it was sent for. So a chain goes stored event, record on the broker, command, stored event. The first message of a flow, stored by an HTTP request, has the same causation id as its correlation id.
- **The id that is in none of your events:** when you pay on the sandbox page, the provider's page sends `ConfirmPaymentAuthorization` with a new correlation id, because it's a request from outside that knows nothing about your purchase. The `handle ConfirmPaymentAuthorization` span in the sandbox page's trace carries that id. The handler, [PaymentFacade.confirmPaymentAuthorization](../../src/main/java/io/eventdriven/ecommerce/payments/PaymentFacade.java#L101), then changes your payment's stream. A command from outside takes over the trace and the ids of the last event in the stream it changes, so the second `handle ConfirmPaymentAuthorization` span sits in the **Pay now** trace, under the span that stored `CheckoutSessionCreated`. It, and the events it stores, carry **Pay now**'s id. **Send** on the warehouse page works the same way: its span carries the request's own id, and the events it causes carry the id of the shipment stream's last event.

**Why**

Each message points back to the one that caused it, and all of them carry the correlation id of the click that started the flow. Nothing in a module sets these ids by hand: the event store, the message bus and Spring's tracing write them. Here is your checkout. The real ids are UUIDs; below, `C` is your customer id, `A` the correlation id, `E1` and `E2` the ids of two stored events, and `M1` and `M2` the ids of two broker records:

```mermaid
sequenceDiagram
    participant You as Your browser
    participant Cart as Cart module
    participant Store as messages table
    participant Broker
    participant Orders as Orders module
    You->>Cart: POST /shop/customers/C/cart/checkout
    Note over Cart: baggage: customerId C, no correlation id yet
    Cart->>Store: ShoppingCartCheckedOut
    Note over Store: message_id E1 (random)<br/>correlationId A (random), causationId A
    Store->>Cart: ShoppingCartExternalEventForwarder handles E1
    Note over Cart: baggage: correlationId A, causationId E1
    Cart->>Broker: ShoppingCartCheckedOut on shopping_carts-external
    Note over Broker: messageId M1 (computed from E1)<br/>correlationId A, causationId E1, customerId C
    Broker->>Orders: OrderSaga handles M1
    Note over Orders: baggage: correlationId A, causationId M1
    Orders->>Broker: PlaceOrder on orders-internal
    Note over Broker: messageId M2 (computed from M1)<br/>correlationId A, causationId M1
    Broker->>Orders: OrderFacade handles M2
    Orders->>Store: OrderPlaced
    Note over Store: message_id E2 (random)<br/>correlationId A, causationId M2
```

1. **The click.** **Check out** sends `POST /shop/customers/C/cart/checkout`, which [ShoppingCartPages.checkOut](../../src/main/java/io/eventdriven/ecommerce/shoppingcarts/ShoppingCartPages.java#L110-L111) handles. Before the request gets there, the servlet filter [CustomerOfTheRequest](../../src/main/java/io/eventdriven/ecommerce/CustomerOfTheRequest.java#L22-L34) takes `C` from the address and puts it in OpenTelemetry's *baggage* for as long as the request runs, with [MessageContext.forCustomer](../../src/main/java/io/eventdriven/core/messaging/MessageContext.java#L128-L130). Baggage is a set of values that travel with the trace: inside the application, and as headers between modules. There is no correlation id in it yet. A request without `/customers/<id>` in its address, such as the sandbox provider's confirmation, has no customer id.
2. **The cart stores `ShoppingCartCheckedOut`.** The page calls [ShoppingCartFacade.checkOut](../../src/main/java/io/eventdriven/ecommerce/shoppingcarts/ShoppingCartFacade.java#L59-L62), which appends the event to the cart's stream. The event store, in [PostgreSQLEventStore.appendIn](../../src/main/java/io/eventdriven/core/eventstore/postgresql/PostgreSQLEventStore.java#L282-L299), gets the ids from [MessageContext.inherit](../../src/main/java/io/eventdriven/core/messaging/MessageContext.java#L64-L76): it finds no correlation id in the baggage, so it makes a random one, `A`, and uses it as the causation id too, because only the click caused the event. The event gets its own random id, `E1`, in the `message_id` column. The store writes the ids as JSON into `message_metadata`, in [PostgreSQLEventStore.metadataOf](../../src/main/java/io/eventdriven/core/eventstore/postgresql/PostgreSQLEventStore.java#L363-L372): `{"correlationId": "A", "causationId": "A", "customerId": "C", "traceId": "…", "spanId": "…"}`.
3. **The cart's forwarder handles the event.** A *forwarder* reads its module's stored events and publishes the external events that other modules read. The cart's is [ShoppingCartExternalEventForwarder](../../src/main/java/io/eventdriven/ecommerce/shoppingcarts/external/ShoppingCartExternalEventForwarder.java#L42-L54). It runs in the [store subscription](../README.md#store-subscription-and-checkpoint) `shopping-carts-external`, set up in [ShoppingCartsConfig.java:93](../../src/main/java/io/eventdriven/ecommerce/shoppingcarts/ShoppingCartsConfig.java#L93). Before the subscription calls it, [PostgreSQLSubscription.handle](../../src/main/java/io/eventdriven/core/eventstore/postgresql/PostgreSQLSubscription.java#L121-L136) passes the event's metadata to [MessageContext.handle](../../src/main/java/io/eventdriven/core/messaging/MessageContext.java#L158-L172), which puts the correlation id `A` in the baggage, and the event's own id `E1` as the causation id.
4. **The forwarder publishes the external `ShoppingCartCheckedOut`.** It calls the message bus, [KafkaMessageBus.publish](../../src/main/java/io/eventdriven/core/messaging/kafka/KafkaMessageBus.java#L223-L247). The bus gives the record an id, `M1`, in [MessageContext.inheritForPublished](../../src/main/java/io/eventdriven/core/messaging/MessageContext.java#L78-L85). `M1` isn't random: it's a UUID computed from the id of the message being handled, `E1`, the record's type and its place among the records published for `E1`, in [MessageContext.java:256-260](../../src/main/java/io/eventdriven/core/messaging/MessageContext.java#L256-L260). If the forwarder handles `E1` again, for example after a crash before its checkpoint was saved, the copy gets the same `M1`, so both records on the broker show that they are one message sent twice. The bus adds `M1` as the `messageId` header, in [KafkaMessageBus.java:238](../../src/main/java/io/eventdriven/core/messaging/kafka/KafkaMessageBus.java#L238) ([RabbitMQMessageBus.java:468](../../src/main/java/io/eventdriven/core/messaging/rabbitmq/RabbitMQMessageBus.java#L468) on RabbitMQ). The other headers come from Spring's tracing, which the bus turns on for its sends in [KafkaMessageBus.java:169](../../src/main/java/io/eventdriven/core/messaging/kafka/KafkaMessageBus.java#L169) ([RabbitMQMessageBus.java:552](../../src/main/java/io/eventdriven/core/messaging/rabbitmq/RabbitMQMessageBus.java#L552)): like every traced call that leaves the application, the record gets the current trace in `traceparent`, so the receiver joins the same trace. The baggage goes too, but only the values listed in [application.properties:65](../../src/main/resources/application.properties#L65), `management.tracing.baggage.remote-fields=correlationId,causationId,customerId`. So the record carries `correlationId: A`, `causationId: E1` and `customerId: C`, each as its own header, and the same three together in the `baggage` header. The record's body holds only the event.
5. **The orders module receives it** on its queue `orders-shopping_carts-external`. Spring Kafka, or Spring AMQP on RabbitMQ, reads `traceparent` and `baggage` back from the headers, so the handler runs in the same trace, with correlation id `A`. The bus's listener, [KafkaMessageBus.java:455-470](../../src/main/java/io/eventdriven/core/messaging/kafka/KafkaMessageBus.java#L455-L470), reads `messageId`, builds the record's metadata with [MessageContext.received](../../src/main/java/io/eventdriven/core/messaging/MessageContext.java#L188-L200), and runs the handler inside [MessageContext.handle](../../src/main/java/io/eventdriven/core/messaging/MessageContext.java#L158-L172), which puts `M1` in the baggage as the causation id.
6. **The order saga sends `PlaceOrder`.** The order saga, [OrderSaga](../../src/main/java/io/eventdriven/ecommerce/orders/OrderSaga.java#L22), turns the other modules' external events into the order's commands, and decides nothing itself (see [The order decides, the saga only translates](../../README.md#the-order-decides-the-saga-only-translates)). [OrdersConfig.java:218](../../src/main/java/io/eventdriven/ecommerce/orders/OrdersConfig.java#L218) subscribes [OrderSaga.onShoppingCartCheckedOut](../../src/main/java/io/eventdriven/ecommerce/orders/OrderSaga.java#L41-L48) to the external `ShoppingCartCheckedOut`, and it publishes `PlaceOrder` on `orders-internal`, as in step 4: `messageId: M2`, computed from `M1`, `correlationId: A`, `causationId: M1`. Commands aren't stored, so `M2` exists only in these headers and on the spans.
7. **The order stores `OrderPlaced`.** [OrdersConfig.java:124](../../src/main/java/io/eventdriven/ecommerce/orders/OrdersConfig.java#L124) hands `PlaceOrder` from `orders-internal` to [OrderFacade.placeOrder](../../src/main/java/io/eventdriven/ecommerce/orders/OrderFacade.java#L32), which appends `OrderPlaced` to the order's stream, as in step 2. This time the baggage already has the ids, so the event gets a random `message_id`, `E2`, and `{"correlationId": "A", "causationId": "M2", "customerId": "C", …}`.

So the correlation id stays the same along the flow, and each causation id is the id of the message before. While code runs, the ids are in the baggage; while an event is stored, in its row; while a message travels, in its headers. A second setting, `management.tracing.baggage.tag-fields` in [application.properties:67](../../src/main/resources/application.properties#L67), lists the same three values to copy from the baggage onto every span as attributes. That is why Tempo finds a span by `span.customerId`. Each `handle` span also gets the handled message's ids as `messaging.message.id`, `messaging.message.correlation_id` and `messaging.message.causation_id`, in [MessageContext.java:158-162](../../src/main/java/io/eventdriven/core/messaging/MessageContext.java#L158-L162). In pgweb, the saved queries "Events of one purchase" and "Events of one stream, with their metadata" show each event's `message_id`, `correlation_id` and `causation_id` as columns, so you can follow the chain there.

A command from outside, such as the provider's confirmation, has no ids of your purchase in its baggage. It takes over the ids of the last event in the stream it changes, in [CommandHandler.java:178-183](../../src/main/java/io/eventdriven/core/commands/CommandHandler.java#L178-L183), so it joins your purchase's flow instead of starting a new one.

Docs: [Spring Boot: Baggage](https://docs.spring.io/spring-boot/reference/actuator/tracing.html#actuator.micrometer-tracing.baggage). The sample's README explains it in [Seeing what happens: traces, metrics and logs](../../README.md#seeing-what-happens-traces-metrics-and-logs).

Read more: [Set up OpenTelemetry with Event Sourcing and Marten](https://event-driven.io/en/set_up_opentelemetry_wtih_event_sourcing_and_marten/), which uses the same ids with another event store.

## 3. Ben's broken trace

**What you find**

- Ben's purchase, found with [`{ span.customerId = "de5ea32a-c6a2-45b7-8ad2-c8dec11c76d1" }`][ben], has **two traces that a normal one doesn't have**, and they don't start with an HTTP request. One starts at `orders-payments-responses process`, where the orders module took Ben's `PaymentAuthorized` from the broker. The other starts the same way, for `PaymentCaptured`. In a normal purchase, these spans sit under the `payments-responses send` span that put the message on the broker.
- **The ids are still there.** In `message_metadata`, `OrderPaymentAuthorized` has the same correlation id as `PaymentAuthorized`, and its causation id points to the command the answer caused. On the broker, in [Kafbat UI](http://localhost:8090), Ben's messages still have `messageId`, the `correlationId`, `causationId` and `customerId` headers, and `baggage` with the same ids.
- **What is missing:** Ben's messages on [`payments-responses`](http://localhost:8090/ui/clusters/e-commerce/all-topics/payments-responses/messages), found with `de5ea32a-c6a2-45b7-8ad2-c8dec11c76d1-1` in **Search**, have no `traceparent` header. Other customers' messages have it. Without it, the orders module can't join its span to the trace the message came from, so it starts a new trace.
- **On RabbitMQ:** the spans that took Ben's answers from the queue, named `orders-payments-responses receive`, have no parent and start the two extra traces. Another customer's have the `payments-responses send` span as their parent.
- **One query for all of Ben's spans:** the spans of his requests and messages carry the customer id, so `{ span.customerId = "de5ea32a-c6a2-45b7-8ad2-c8dec11c76d1" }` finds them, in every trace. It misses one trace: the payment on the sandbox page, because the provider's request knows nothing about the customer. Its events are found anyway, in the **Pay now** trace.

**Why**

The shop sends two things with each message: the trace context, in the `traceparent` header, and its own correlation and causation ids, in `baggage` and in the stored events. They travel apart, so one can break while the other holds. Here, the scenario removes `traceparent` from Ben's payment answers. In real systems, the same happens when a message is sent or passed on by something that doesn't copy the trace context: an older version of the module that sends it, an older client library, a bridge between two brokers, a batch job, or an outbox that doesn't copy the headers.

In the code: the brokers copy `traceparent` into each message's headers in [KafkaMessageBus.java:169-171](../../src/main/java/io/eventdriven/core/messaging/kafka/KafkaMessageBus.java#L169-L171) and [RabbitMQMessageBus.java:552](../../src/main/java/io/eventdriven/core/messaging/rabbitmq/RabbitMQMessageBus.java#L552), unless the scenario removed it with [MessageContext.java `withoutTraceContext`](../../src/main/java/io/eventdriven/core/messaging/MessageContext.java#L131).

## The ticket

Nothing needs to change. Ben's trace fell apart because two of his messages lost their `traceparent` header on the way. The trace is a tool for finding out what happened, and losing it makes that harder. But the purchase completed, and the correlation and causation ids still link every message of it. Searching Tempo by Ben's customer id or by his correlation ids finds every piece.

## Asking the agent

**The chain of your purchase.** The `postgres` server shows the events of your four streams with their correlation and causation ids. The commands aren't stored, so their ids come from the spans, through the `grafana` server.

Check its answer against these facts:

- There are two correlation ids, one from **Check out** and one from **Pay now**, plus one for each **Add to cart**.
- `PlaceOrder`, `AuthorizePayment` and the other commands are not in the database. An answer that shows them as stored events has nothing behind it.

**Ben's extra traces.** The `grafana` server shows that each extra trace starts at a span without a parent. On Kafka, the `kafbat` server shows Ben's messages on `payments-responses` without `traceparent`.

Check its answer against these facts:

- The missing header is `traceparent`. `messageId` and `baggage` are still there.
- No message was lost: the stored events show every step, and the order completed.
- On RabbitMQ, the `rabbitmq` server only sees messages still in a queue, so it can't show Ben's headers. The answer can point to the spans without a parent, and should say it can't show where the header was lost.

[tempo]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[ben]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%7B%20span.customerId%20%3D%20%5C%22de5ea32a-c6a2-45b7-8ad2-c8dec11c76d1%5C%22%20%7D%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
