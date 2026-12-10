# Exercise 5: Delivery guarantees

## From your own work

When a broker or another service was down in a system you work on, what happened to the messages? Did you know for sure that none was lost, and how?

## Why

One customer's order stays in **Processing** on a busy morning. Then the broker goes down for two minutes, and customers keep checking out. Were their orders lost? Later still, every order page stops updating at once. Each of these follows from a promise the shop made: not to lose a message.

There are three guarantees. At-most-once loses a message rather than send it twice. [At-least-once](../README.md#at-least-once-delivery) never loses it and sometimes sends it twice. Exactly-once is very hard to get, and needs [idempotent handling](../README.md#idempotent-handling) anyway. "Outbox and Inbox patterns are must-haves for getting at-least once or exactly-once delivery" (see [outbox pattern](../README.md#outbox-pattern); [Outbox, Inbox patterns and delivery guarantees explained](https://event-driven.io/en/outbox_inbox_patterns_and_delivery_guarantees_explained/)). Keeping the promise has costs: a reader that can't handle a message has to retry it, set it aside or wait, and each choice leaves someone waiting. This exercise asks which promise the shop keeps where, and who pays for it.

Background reading: [Outbox, Inbox patterns and delivery guarantees explained](https://event-driven.io/en/outbox_inbox_patterns_and_delivery_guarantees_explained/), [Checkpointing the message processing](https://event-driven.io/en/checkpointing_message_processing/), [Requeuing Roulette in Event-Driven Architecture and Messaging](https://event-driven.io/en/requeuing_roulette_in_messaging/), the [Delivery guarantees guide](https://event-driven.io/en/guides/delivery-guarantees-outbox-and-inbox-patterns/) and the [Handling errors in event streams guide](https://event-driven.io/en/guides/handling-errors-in-event-streams/).

## What you'll learn

- Why at-least-once delivery sends a message twice, and whether it does harm.
- What happens to the shop's messages while the broker is down.
- When a dead letter is the right place for a message, and when it isn't.

## Start

Start the workshop with the scenario `delivery-guarantees`:

```shell
WORKSHOP_SCENARIO=delivery-guarantees docker compose -f docker/docker-compose.yml --profile workshop up
```

Or, with the .NET SDK, run the shop and the shopper from your local code with Aspire, next to the same services:

```shell
dotnet run --project ECommerce.AppHost --launch-profile workshop -- --Parameters:workshop-scenario=delivery-guarantees
```

| Customer | Id | Shops |
| --- | --- | --- |
| Dan | `91f764fc-d6d1-4d77-8778-cea8806936de` | 30 seconds after the shopper starts: buys, pays, and the shopper sends his package |
| Eva | `3226d3c1-81d0-41bf-b7af-72f0adbfef2b` | 90 seconds after the shopper starts: buys and pays |
| Finn | `d71184be-e623-4535-a812-00c73266270d` | 3 minutes after the shopper starts, and again every 2 minutes: buys, pays, and the shopper sends his package |

Go through the tasks in this order. Dan and Eva shop at their moments: do Dan's task, then Eva's, which has a deadline. Then turn on the broker outage on the Developer tools page (<http://localhost:8080/developer-tools>). Turn on Finn's fault only after the outage.

## Tasks

### 1. Dan's authorization comes twice

This task shows at-least-once delivery.

Dan pays, and everything looks normal: his order completes.

1. Find Dan's `PaymentAuthorized` on [`payments-responses`](http://localhost:8090/ui/clusters/e-commerce/all-topics/payments-responses/messages) in [Kafbat UI](http://localhost:8090): type `91f764fc-d6d1-4d77-8778-cea8806936de-1` in **Search**. How many records are there, and with which `messageId`?
2. Find the error in Loki, with [`{service_name="payments"} |= "failed"`][loki-failed]. What failed, and what did it do next?
3. Find the `process PaymentExternalEventForwarder` spans of Dan's payment in Tempo, with [`{ name = "process PaymentExternalEventForwarder" && span.customerId = "91f764fc-d6d1-4d77-8778-cea8806936de" }`][dan]. Did they fail?
4. Did the orders module record the authorization twice? Check the order stream, with the [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one stream, with their metadata" in [pgweb](http://localhost:8081) and `'Order-91f764fc-d6d1-4d77-8778-cea8806936de-1'`, and the stream versions before and after on the `command.handle` spans of its `RecordOrderPaymentAuthorization` commands.
5. Explain why the message went out twice. Did it do any harm, and what shows it?

On RabbitMQ, look in Tempo for two `handle PaymentAuthorized` spans of Dan's order with one `messaging.message.id`, instead of the records.

<details>
<summary>Hint</summary>

Compare the times of the two `process` spans with the time of the error in Loki.

</details>

### 2. Eva's order stays in Processing

This task shows [retries](../README.md#retry-policy) and [dead letters](../README.md#dead-letter).

Eva checks out and pays. Her order stays in **Processing**. The provider holds her money for 10 minutes after she pays, so you have until about 11 minutes after the shopper started.

1. Find the `ReserveStock` of Eva's order on `shipments-requests` in Tempo, with [`{ name = "handle ReserveStock" && span.customerId = "3226d3c1-81d0-41bf-b7af-72f0adbfef2b" }`][eva]. How many times was it handled, and how long apart?
2. Where did the message go after the last attempt? Find it in [Kafbat UI](http://localhost:8090) on [`shipments-requests-dlt`](http://localhost:8090/ui/clusters/e-commerce/all-topics/shipments-requests-dlt/messages), or in the [RabbitMQ management UI](http://localhost:15672) in [`shipments-requests-dlq`](http://localhost:15672/#/queues/%2F/shipments-requests-dlq). What does it say about the reason?
3. Which alert fired?
4. Turn Eva's fault ("The warehouse's stock check fails for Eva") off on the Developer tools page. Then publish the dead-lettered `ReserveStock` again with `POST /messages` in the orders module's Scalar API reference (<http://localhost:8080/orders/scalar/>): `orders:reserve_stock:v1` as `type`, the payload from the dead letter, and its `correlationId`, `causationId` and `customerId` as the request's headers. They are headers of the dead letter, on Kafka and on RabbitMQ. What happens to her order? Then send her package on the Sandbox warehouse page (<http://localhost:8080/sandbox/warehouse>).
5. Look at the events and the trace that your publish caused. Which [correlation id](../README.md#correlation-id-and-causation-id) and customer id do they carry, compared with her earlier events? What would they carry if you had left the headers out?
6. What happens to an order like hers when nobody acts within the 10 minutes? To see it, pay an order of your own, don't send its package, and read its payment's and order's events 10 minutes later.
7. Explain what fixed it. When is a dead letter the right place for a message, and when isn't it?

<details>
<summary>Hint</summary>

On Kafka, the dead letter's headers start with `kafka_dlt-`. On RabbitMQ, read the message with **Get messages** and look at `x-death`.

</details>

### 3. The broker is unreachable

This task shows what happens to the events while the broker is down.

Turn on "The message broker is unreachable for 2 minutes" on the Developer tools page. Keep shopping while it's on: check out, and try to pay an order you checked out before.

1. Can you check out? Does your order appear? What happens when you pay on the sandbox page?
2. Watch **Subscription lag** on the [Purchases](http://localhost:3000/d/purchases) dashboard and the alert **Views falling behind** in the [alert rules](http://localhost:3000/alerting/list). Which subscriptions fall behind, and why only those?
3. Find the publish errors in Loki, with [`{service_name="carts"} |= "failed"`][loki].
4. Are your checkout's events in the carts module's `mt_events`? Run the [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one purchase" in [pgweb](http://localhost:8081), with your `<customer id>-<n>`. Then run the saved query "Subscription checkpoints" twice, a minute apart. Which checkpoints move, which don't?
5. Turn the switch off, or wait for the 2 minutes to end. What happens to the orders that waited? Compare an order's `placedAt` with the time you checked out.
6. Was any event lost? Where were the events while the broker was down, and what shows it?

You can also stop the real broker for a minute, with `docker compose stop kafka` (or `rabbitmq`) and then `docker compose start kafka`. Compare the errors in the logs with the switch's.

<details>
<summary>Hint</summary>

In the saved query's result, compare each store subscription's `last_processed_seq_id` with `last_seq_id_in_store`. `shopping-carts-external` sends the carts' events to the broker, and `MartenEventPublisher` the other modules' events.

</details>

### 4. Finn's package and the order statuses

This task shows what a [store subscription](../README.md#store-subscription-and-checkpoint) does with an event it can never handle.

After the outage, turn on "The warehouse sends Finn's packages with tracking numbers longer than 255 characters" on the Developer tools page. Wait for Finn's next purchase and its package, and keep buying yourself.

1. Call `OrderStatus` for Finn's order in the orders module's [Scalar API reference](http://localhost:8080/orders/scalar/). Does it show his package and its tracking number? Compare it with his order's events: the [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one purchase" in [pgweb](http://localhost:8081), with his latest order, `d71184be-e623-4535-a812-00c73266270d-<n>`.
2. Check your own new order's page. Does it keep updating?
3. What does Loki show for `order-statuses`, with [`{service_name="orders"} |= "order-statuses"`][loki-order-statuses], how many times, and what does the last line say? Which alert fires?
4. In [pgweb](http://localhost:8081), click the table `orders_management_write.mt_doc_deadletterevent` on the left, and find Finn's event in its rows. What is the reason, and where is the `order-statuses` checkpoint, from the saved query "Subscription checkpoints", compared with that event ([global position](../README.md#revision-and-global-position))?
5. Turn the fault off. Does Finn's order status change? What would fix it?
6. Explain why the subscription set Finn's event aside after three attempts instead of retrying it, what that costs, and what it would have cost to keep retrying.

<details>
<summary>Hint</summary>

Compare the tracking number in Finn's events with the columns of `orders_management_read.mt_doc_orderstatusdocument`.

</details>

## The ticket

> **Support:** "Finn's package left the warehouse, but his order page doesn't say so."

Answer it from task 4: what went wrong, with which event, and what makes his page right. Then say, for each of the four tasks, whether anything needs to change.

## Ask the agent

For each task, ask the agent the question and check its claims:

- *"Why did Dan's `PaymentAuthorized` come twice?"*
- *"What happened to Eva's order?"*
- *"Why don't orders appear?"*, while the broker is unreachable, and again after it.
- *"Why doesn't Finn's order page show his package?"*

Compare its answers with what you found: for each claim, did it name the span, row, message or log line behind it?

## Wrap up

Agree in your group:

- for each task: whether anything needs to change, what shows it, and who waited while the shop kept its promise not to lose a message;
- when a dead letter is the right place for a message or an event, and when the reader should keep retrying instead;
- in a system you work on: where would your messages wait if the broker were down for two minutes?

## Solution

[SOLUTION.md](./SOLUTION.md)

[tempo]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[loki]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22loki%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22loki%22%2C%22uid%22%3A%22loki%22%7D%2C%22query%22%3A%22%7Bservice_name%3D%5C%22carts%5C%22%7D%20%7C%3D%20%5C%22failed%5C%22%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[loki-failed]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22loki%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22loki%22%2C%22uid%22%3A%22loki%22%7D%2C%22query%22%3A%22%7Bservice_name%3D%5C%22payments%5C%22%7D%20%7C%3D%20%5C%22failed%5C%22%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[dan]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%7B%20name%20%3D%20%5C%22process%20PaymentExternalEventForwarder%5C%22%20%26%26%20span.customerId%20%3D%20%5C%2291f764fc-d6d1-4d77-8778-cea8806936de%5C%22%20%7D%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[eva]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%7B%20name%20%3D%20%5C%22handle%20ReserveStock%5C%22%20%26%26%20span.customerId%20%3D%20%5C%223226d3c1-81d0-41bf-b7af-72f0adbfef2b%5C%22%20%7D%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[loki-order-statuses]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22loki%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22loki%22%2C%22uid%22%3A%22loki%22%7D%2C%22query%22%3A%22%7Bservice_name%3D%5C%22orders%5C%22%7D%20%7C%3D%20%5C%22order-statuses%5C%22%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
