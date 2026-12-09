# Exercise 2: Integration

## From your own work

Has another team ever asked you to "just expose" your data or your events? What did you give them, and what happened the first time you changed it?

## Why

The payments team stores what happens to a payment as its own events: the customer opened the provider's page, the money was held, the charge was asked for, the charge went through. The orders team needs to know when an order's payment is held or taken. The quick answer is "subscribe to our events". Then every rename or split in payments breaks orders, and orders has to rebuild state it doesn't own: "Just collect data from other events. Take the client id from ShopingCartOpened event, and sum amounts from ProductItemAdded events", until somebody forgets that products can be removed too ([Internal and external events, or how to design event-driven API](https://event-driven.io/en/internal_external_events/)).

The payments module also takes requests. If it had to know that a request came from an order, it would need a change for every new kind of requester: a subscription, a refund, a marketplace. "What if a payment module could process requests from any source without being programmed to handle specific scenarios?" ([Predictable Identifiers: Enabling True Module Autonomy](https://event-driven.io/en/predictable-identifiers-enabling/)).

This exercise asks what each module keeps to itself and what it tells the others, who turns one into the other, and how a message finds the module that waits for it. The words: what a module stores are its [internal events, and what it publishes for the others are external events](../README.md#our-facts-and-their-rumours). Messages travel through [channels, queues and routing keys](../README.md#channel-queue-and-routing-key), and the ids the modules pass to each other are [predictable ids](../README.md#predictable-ids).

Background reading: [Internal and external events, or how to design event-driven API](https://event-driven.io/en/internal_external_events/), [Events should be as small as possible, right?](https://event-driven.io/en/events_should_be_as_small_as_possible/) and [Predictable Identifiers: Enabling True Module Autonomy](https://event-driven.io/en/predictable-identifiers-enabling/).

## What you'll learn

- Which events a module keeps to itself and which it publishes, and what each kind carries.
- Who builds the public event from the private ones, from which data, and why it doesn't just publish what it stored.
- How a message gets from the module that sends it to the queue of the module that reads it, on Kafka and on RabbitMQ, and how an answer finds the module that asked.

## Start

Start the workshop with the scenario `integration`. It has no faults and no named customers. The shopper buys in the background; every twentieth purchase pays with a declined card, one buys a sold-out product, and one has its package rejected by the warehouse.

```shell
WORKSHOP_SCENARIO=integration docker compose -f docker/docker-compose.yml --profile workshop up
```

Or, with the .NET SDK, run the shop and the shopper from your local code with Aspire, next to the same services:

```shell
dotnet run --project ECommerce.AppHost --launch-profile workshop -- --Parameters:workshop-scenario=integration
```

The shop uses one broker at a time: Kafka by default. Task 3 asks you to run it on RabbitMQ too.

## Tasks

### 1. What stays inside, what goes out

This task shows which events a module keeps and which it publishes.

Buy something, pay with `4242 4242 4242 4242`, and send the package on the [sandbox warehouse page](http://localhost:8080/sandbox/warehouse). Copy your order id with **Show ids** on the order page.

1. In [pgweb](http://localhost:8081), run the [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one purchase" with your `<customer id>-1`. List the events of your payment stream, `urn:ecommerce:payment:<customer id>-1`.
2. In [Kafbat UI](http://localhost:8090), open [`payments-responses`](http://localhost:8090/ui/clusters/e-commerce/all-topics/payments-responses/messages) and search for your `<customer id>-1`. Which of your payment's events are there, and which aren't?
3. Compare the stored `PaymentAuthorized` with the one on `payments-responses`: the name in the stored event's `type` and in the published one's `__TypeId__` header, and the fields. Which field is only in the published one? Which field is only in the stored one?
4. Do the same for your cart: the stored `ShoppingCartCheckedOut` and the one on [`shopping_carts-external`](http://localhost:8090/ui/clusters/e-commerce/all-topics/shopping_carts-external/messages).

<details>
<summary>Hint</summary>

The type names tell the two apart, and in the code the published events are in files named `...ExternalEvent.cs`. For the cart, look at which fields the orders module needs to place an order.

</details>

### 2. Who builds the public event

This task shows who turns the stored events into published ones, and from what.

1. In [Tempo][tempo], find the spans that published your payment's answers: `{ name =~ "process .*Forwarder" && span.customerId = "<customer id>" }`. Which class forwards them? Open one trace: which span is its parent? The saved query "Subscription checkpoints" in pgweb lists the [store subscriptions](../README.md#store-subscription-and-checkpoint): which one runs the forwarder? Then look for a span that updates the payment's summary, the view the forwarder reads. Is there one? When is the summary updated?
2. The published `PaymentAuthorized` carries a field that the stored one doesn't have. Find a table in pgweb's **Tables** list that holds it for your payment.
3. Find a failed payment: the shopper pays with a declined card every twentieth purchase, and such a payment times out after 5 minutes. The first one comes about five minutes after the shopper's first declined card; you can instead leave one of your own orders unpaid, and its payment times out the same way. Search Tempo for `{ name = "handle PaymentTimedOut" }`, and take the customer id from `span.customerId`. Read that payment's stream in pgweb with the saved query "Events of one stream, with their metadata", and its answer on `payments-responses` in Kafbat UI, searched for `<customer id>-1`. Which stored event became the `PaymentFailed`? Which other stored events would become the same `PaymentFailed`?
4. On the [sandbox warehouse page](http://localhost:8080/sandbox/warehouse), mark one product out of stock, buy it, look at your order, and restock the product. Then buy another product, pay, and **Reject** the package on the warehouse page. Compare the two `ShipmentFailed` on [`shipments-responses`](http://localhost:8090/ui/clusters/e-commerce/all-topics/shipments-responses/messages) with the stored events of the two shipments. Compare what the two `ShipmentFailed` and the `PaymentFailed` from step 3 carry. Why might they differ?

<details>
<summary>Hint</summary>

A forwarder's span's parent is the `handle` span of one stored event, from the store subscription that reads it. The summaries are views, and the [views](../README.md#store-subscription-and-checkpoint) are updated in the same transaction as the append, so they have no span of their own: look at the `eventStore.appendToStream` span instead. For the failures, compare what the orders module does with each: look at the order page after each one.

</details>

### 3. How a message finds its queue

This task shows the topology: where each message goes, and how an answer gets back to the module that asked.

1. On Kafka, in Kafbat UI, open **Topics** and **Consumers**. For [`payments-responses`](http://localhost:8090/ui/clusters/e-commerce/all-topics/payments-responses/messages), what is the **Key** of your payment's answers? Where does it come from?
2. Open **Consumers** and find the consumer group `orders-payments-responses`. Which topic does it read? Is there a topic of that name? Kafka keeps no binding and no pattern: the queue's page in EventCatalog shows them, such as [`orders-payments-responses`](http://localhost:3001/docs/channels/orders-payments-responses/1.0.0). What does the consumer group do with a record whose key doesn't match the pattern?
3. Do the same for [`payments-requests`](http://localhost:8090/ui/clusters/e-commerce/all-topics/payments-requests/messages), where your order's `AuthorizePayment` is. Which consumer group reads it, and with which pattern? Why does it need none?
4. Open [`payments-internal`](http://localhost:8090/ui/clusters/e-commerce/all-topics/payments-internal/messages). Which messages are on it, and who sends them?
5. Restart the workshop on RabbitMQ (`MESSAGING_BUS=rabbitmq WORKSHOP_SCENARIO=integration docker compose -f docker/docker-compose.yml --profile workshop up`, or `dotnet run --project ECommerce.AppHost --launch-profile workshop -- --Parameters:workshop-scenario=integration --Parameters:messaging-bus=rabbitmq`) and buy again. In the [RabbitMQ management UI](http://localhost:15672) › **Exchanges**, open `payments-responses` and `payments-requests`. Which type is each exchange? Which queues are bound to each, and with which routing key? What are the exchanges whose names end in `-dlx` for?
6. If a refunds module asked payments for money tomorrow, what would payments have to change to send its answers to refunds?

<details>
<summary>Hint</summary>

Look at the payment's `referenceId` and at the record's key next to each other. In Kafbat UI, a consumer group's page shows the topics it reads.

</details>

## The ticket

> **Loyalty team:** "We want to give points when an order is paid. Can payments add the customer and the products to `PaymentCaptured`? Or can we read the payments' own events, so we have everything?"

Answer them from tasks 1 to 3: what they would get from each option, what it would cost payments, and what you would offer instead.

## Ask the agent

Ask it, with your customer id:

> Which of my payment's events stayed in the payments module, and which were published? For each published one, which class published it and from which stored event?

Then ask:

> How did the PaymentAuthorized of my order get from the payments module to the orders module? Name the channel, the queue, the routing key and the binding.

Compare its answers with what you found: for each claim, did it name the span, row, message or log line behind it?

## Wrap up

Agree in your group:

- what the shop keeps inside a module, what it publishes, and who decides the difference;
- why payments and shipments never mention an order, and what that buys the shop;
- your answer to the loyalty team;
- in a system you work on: which of your events are another team's contract, and who would notice if you renamed a field.

## Solution

[SOLUTION.md](./SOLUTION.md)

[tempo]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
