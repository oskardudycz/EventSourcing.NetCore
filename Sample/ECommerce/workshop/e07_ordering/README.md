# Exercise 7: Ordering

## From your own work

Has a system you work on ever handled two messages in an order you didn't expect: an update before the create, a "shipped" before the "paid"? How did you notice, and what did you do about it?

## Why

An order asks for the payment and the stock at the same time. The two answers come back through different modules, and either can come first. A customer cancels while the answers are still on their way. A warehouse reports a package delivered a moment after it reported it sent. As the [Events Ordering guide](https://event-driven.io/en/guides/events-ordering/) opens: "A shipment can be reported as delivered before your system has heard that it was sent."

Messaging works like a department store with many cash registers: within one queue, first in is first out, and between queues nothing is known. "It's safe to say that you won't get any ordering guarantee between different queues" ([Dealing with Race Conditions in Event-Driven Architecture with Read Models](https://event-driven.io/en/dealing_with_race_conditions_in_eda_using_read_models/)). Even within one queue, the order messages were put in and the order they are handled can differ: [queue order and processing order](../README.md#queue-order-and-processing-order). Some messages only make sense in their order, [causally related messages](../README.md#causally-related-messages), and most don't. What a module hears from others are [rumours, not its facts](../README.md#our-facts-and-their-rumours).

This exercise asks where the shop's messages can come out of order, what the shop does with each case, and what it would cost to keep the order everywhere.

Background reading: the [Events Ordering guide](https://event-driven.io/en/guides/events-ordering/), [Handling Events Coming in an Unknown Order](https://event-driven.io/en/strict_ordering_in_event_handling/), [Dealing with Race Conditions in Event-Driven Architecture with Read Models](https://event-driven.io/en/dealing_with_race_conditions_in_eda_using_read_models/), [Requeuing Roulette in Event-Driven Architecture and Messaging](https://event-driven.io/en/requeuing_roulette_in_messaging/) and [Ordering, Grouping and Consistency in Messaging systems](https://event-driven.io/en/ordering-grouping-and-consistency/).

## What you'll learn

- Where the shop's messages can arrive out of order, and which of them are causally related.
- How to tell from the stored events whether something is missing, and which number to trust for it.
- What keeping the order costs, and when you'd pay it.

## Start

Start the workshop with the scenario `ordering` on RabbitMQ. The last step of task 7 compares it with Kafka, so you'll restart it there at the end.

```shell
MESSAGING_BUS=rabbitmq WORKSHOP_SCENARIO=ordering docker compose -f docker/docker-compose.yml --profile workshop up
```

Or, with the .NET SDK, run the shop and the shopper from your local code with Aspire, next to the same services:

```shell
dotnet run --project ECommerce.AppHost --launch-profile workshop -- --Parameters:workshop-scenario=ordering --Parameters:messaging-bus=rabbitmq
```

| Customer | Id | Shops |
| --- | --- | --- |
| Gaby | `b6f6dfed-a0fc-4fb6-aaad-599ecb433e33` | 30 seconds after the shopper starts: buys, pays, and the shopper sends her package |
| Hugo | `b771d6a4-b683-4363-ab75-ae7b91f6ee07` | 90 seconds after the shopper starts: buys, cancels, then pays on the checkout page he still has open |
| Ivy | `ff6931a0-ff53-4a19-bd5d-fa442a513694` | 2 minutes after the shopper starts: buys and cancels right after the checkout |
| Igor | `6594af4d-f9bc-458b-ae0b-c8de908216fd` | 3 minutes after the shopper starts, and again every 2 minutes: buys, pays, and the warehouse sends and then delivers his package at once |

Go through tasks 1 to 5 first. Turn on "Two consumers per queue" on the Developer tools page (<http://localhost:8080/developer-tools>) only for tasks 6 and 7.

## Tasks

### 1. Gaby's payment and stock answers

This task is about two answers to one order that arrive in either order.

1. In Tempo, find the spans that handled Gaby's `PaymentAuthorized` and `StockReserved` in the orders module, with [`{ span.customerId = "b6f6dfed-a0fc-4fb6-aaad-599ecb433e33" && (name = "handle PaymentAuthorized" || name = "handle StockReserved") }`][gaby]. Which came first, and how far apart?
2. Read Gaby's order stream with the [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one stream, with their metadata" in [pgweb](http://localhost:8081) and `'Order-b6f6dfed-a0fc-4fb6-aaad-599ecb433e33-1'`. In which order did the order record the two answers, and where is `OrderConfirmed`?
3. Why was her order still confirmed? Why wouldn't it help to sort the answers by their timestamps?

<details>
<summary>Hint</summary>

Look at the queue each span names. Compare the order of the spans with the order of the events in the order's stream.

</details>

### 2. Hugo cancels, then pays

This task is about a person and the outside world racing for one order.

1. Read Hugo's order stream, with the [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one stream, with their metadata" in [pgweb](http://localhost:8081) and `'Order-b771d6a4-b683-4363-ab75-ae7b91f6ee07-1'`. What does `OrderCanceled` say about the payment and the stock, and what follows it?
2. In Tempo, with [`{ span.eventdriven.stream.name = "Order-b771d6a4-b683-4363-ab75-ae7b91f6ee07-1" }`][hugo], what happened after the authorization reached the canceled order?
3. Read Hugo's payment stream, `'urn:ecommerce:payment:b771d6a4-b683-4363-ab75-ae7b91f6ee07-1'`, and his payment on the sandbox payment page (<http://localhost:8080/sandbox/payments>). Which calls did the provider get?
4. Is money still held for Hugo? Did **Money lost** fire?

<details>
<summary>Hint</summary>

Read `PaymentStatus` and `ShipmentStatus` in `OrderCanceled`'s `data`, then look for the order's events after it, and for the command span that appended each.

</details>

### 3. Ivy's stock arrives after the cancel

This task is about an answer that arrives for something the order no longer wants.

1. Read Ivy's purchase with the [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one purchase" in [pgweb](http://localhost:8081) and `ff6931a0-ff53-4a19-bd5d-fa442a513694-1`: her order stream and her shipment stream. What does `OrderCanceled` say about the shipment, and what follows in each stream?
2. Compare it with Hugo's case. What is the same?
3. What would happen to Ivy's products if the order ignored the late answer?

<details>
<summary>Hint</summary>

Read `ShipmentStatus` in `OrderCanceled`, then the shipment stream's last event.

</details>

### 4. Your cart's changes

This task is about what another module sees of a cart's changes.

1. Log in, add two products, remove one, and check out. You don't need to pay: after 5 minutes the payment times out, and the order records that too.
2. Read your cart's stream with the [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one stream, with their metadata" in [pgweb](http://localhost:8081) and `'urn:ecommerce:cart:<customer id>-<n>'`. Which events are there?
3. On Kafka, read what the orders module received on [`shopping_carts-external`](http://localhost:8090/ui/clusters/e-commerce/all-topics/shopping_carts-external/messages) in [Kafbat UI](http://localhost:8090). On RabbitMQ, find the span that handled it in the orders module: the span doesn't show what a message carries, so read its schema in the carts module's messages document in Scalar (<http://localhost:8080/carts/scalar/>) and the values in the order's `OrderPlaced`. How many messages, and what do they carry?
4. What would break if the cart published each add and each remove instead?

<details>
<summary>Hint</summary>

Filter `shopping_carts-external` by your cart id. Count the cart's events in its stream and the messages on the channel.

</details>

### 5. Which number tells you something is missing

This task is about the two numbers each stored event has.

1. Read your order's stream from task 4, with the [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one stream, with their metadata" in [pgweb](http://localhost:8081): `version` and `seq_id` ([revision and global position](../README.md#revision-and-global-position)). What do you notice about each?
2. Read `mt_event_progression` in the orders module's write schema, `orders_management_write`. Which numbers does each subscription keep?
3. Look at the `seq_id` values of all the events stored around your order, in `orders_management_write.mt_events`. Is every number used by an event? If not, what could have taken the missing ones?
4. If one event of your order were missing, which number would show it, and why not the other?

<details>
<summary>Hint</summary>

Compare the positions of one stream with the positions of all events written at the same time.

</details>

### 6. Two consumers per queue

This task is about the order a queue holds and the order it is handled in.

1. Turn on "Two consumers per queue" on the Developer tools page.
2. Open the [RabbitMQ management UI](http://localhost:15672) › **Queues and Streams**. How many consumers does each queue have now? The second consumers take a few seconds to start.
3. Do the purchases still complete? Check a few orders of other customers.
4. What does RabbitMQ do with a message that fails here, and what would putting it back in the queue do instead?
5. Which messages of one purchase can be in one queue at the same time, so that two consumers could mix them up?

<details>
<summary>Hint</summary>

Ask which of a purchase's messages could be on one queue at the same time. For a failing message, look at the queue's **Features** in the RabbitMQ management UI, and at what happens to the messages behind one that went to the [dead letters](../README.md#dead-letter).

</details>

### 7. Igor's package

This task is about two causally related messages on one queue.

1. Turn the switch off again, and wait for one of Igor's purchases. How long until his shipment stream records `PackageWasDelivered`? Watch the depth of [`shipments-internal`](http://localhost:15672/#/queues/%2F/shipments-internal) in the [RabbitMQ management UI](http://localhost:15672) while it waits, about 30 seconds, and compare **Ready** and **Unacked**. What waits with it?
2. Turn the switch on, and wait for Igor's next purchase. In [Tempo][tempo], in which order were `ConfirmPackageSent` and `DeliverPackage` handled? Compare `eventdriven.stream.version.before` and `.after` on the delivery's `command.handle` span. Search with `{ span.eventdriven.stream.name = "urn:ecommerce:shipment:6594af4d-f9bc-458b-ae0b-c8de908216fd-<n>" }`, where `<n>` is the number of his purchase.
3. Read Igor's shipment stream, `'urn:ecommerce:shipment:6594af4d-f9bc-458b-ae0b-c8de908216fd-<n>'`, with the [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one stream, with their metadata" in [pgweb](http://localhost:8081), and his package on the [sandbox warehouse page](http://localhost:8080/sandbox/warehouse). What does each say? Is there anything in [Loki][loki] or in the [alert rules](http://localhost:3000/alerting/list)?
4. Restart on Kafka (`WORKSHOP_SCENARIO=ordering docker compose -f docker/docker-compose.yml --profile workshop up`, or `dotnet run --project ECommerce.AppHost --launch-profile workshop -- --Parameters:workshop-scenario=ordering`) and turn the switch on. In [Kafbat UI](http://localhost:8090) › **Consumers**, how many members does each consumer group have, and which partitions does each read? What happens to Igor's next purchase? Why the difference?
5. Name a way to make Igor's delivery count, and what it costs.

<details>
<summary>Hint</summary>

Compare the two version attributes on the delivery's span. On Kafka, look at which partition each of Igor's messages went to.

</details>

## The ticket

> **Customer service:** "The warehouse says Igor's package was delivered yesterday. Our shipment records say it was only sent, and nothing in the logs says anything went wrong."

Answer it from task 7: what happened, whether anything needs to change, and if so, which fix you'd pick and what it costs.

## Ask the agent

Ask it each of these, and check its claims:

- "In which order did Gaby's payment and stock answers come, and why was her order still confirmed?"
- "Does Hugo still have money held?"
- "Are Ivy's products still held?"
- "Which events of my cart did the orders module receive?"
- "Is any event of my order missing?"
- "Did 'Two consumers per queue' break the order of any purchase?"
- "Why isn't Igor's latest package recorded as delivered?"

Compare its answers with what you found: for each claim, did it name the span, row, message or log line behind it?

## Wrap up

Agree in your group:

- for each task: whether anything needs to change, and what shows it;
- which of the shop's messages are [causally related](../README.md#causally-related-messages), and what keeps them in order today;
- in a system you work on: two messages that must be handled in order, what keeps them in order, and what that costs.

## Solution

[SOLUTION.md](./SOLUTION.md)

[tempo]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[loki]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22loki%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22loki%22%2C%22uid%22%3A%22loki%22%7D%2C%22query%22%3A%22%7Bservice_name%3D%5C%22shipments%5C%22%7D%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[gaby]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%7B%20span.customerId%20%3D%20%5C%22b6f6dfed-a0fc-4fb6-aaad-599ecb433e33%5C%22%20%26%26%20%28name%20%3D%20%5C%22handle%20PaymentAuthorized%5C%22%20%7C%7C%20name%20%3D%20%5C%22handle%20StockReserved%5C%22%29%20%7D%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[hugo]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%7B%20span.eventdriven.stream.name%20%3D%20%5C%22Order-b771d6a4-b683-4363-ab75-ae7b91f6ee07-1%5C%22%20%7D%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
