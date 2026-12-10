# Exercise 4: Idempotency

## From your own work

Has a message ever arrived twice in a system you work on, or has someone clicked twice? What happened, and how did you find out?

## Why

The broker had a few hiccups this morning, and Chloe paid for her order during them. Was she charged twice? Will she get two packages? Finance asks, and "it should be fine" is not an answer. A system that does the work again for each copy of a message charges twice, ships twice, or ends in a state nobody can explain.

Copies are normal: "Duplication in distributed systems is not a bug; it is an expected side effect of ensuring reliability and fault tolerance" ([Deduplication in Distributed Systems](https://event-driven.io/en/deduplication-in-distributed-systems/)). A broker keeps its promise of [at-least-once delivery](../README.md#at-least-once-delivery): when a consumer crashes before it acknowledges a message, the broker delivers it again. A sender resends after a timeout. A person clicks twice. Exactly-once delivery isn't on offer, so the receiver has to make a copy harmless: [idempotent handling](../README.md#idempotent-handling). How the shop does that, case by case, is what you find out.

Background reading: [Idempotent Command Handling](https://event-driven.io/en/idempotent_command_handling/) and the [Idempotency guide](https://event-driven.io/en/guides/idempotency/).

## What you'll learn

- Why a message comes twice, and why the receiver has to deal with it.
- How to prove from evidence whether a copy changed anything.
- When a repeat must not be ignored.

## Start

Start the workshop with the scenario `idempotency`:

```shell
WORKSHOP_SCENARIO=idempotency docker compose -f docker/docker-compose.yml --profile workshop up
```

Or, with the .NET SDK, run the shop and the shopper from your local code with Aspire, next to the same services:

```shell
dotnet run --project ECommerce.AppHost --launch-profile workshop -- --Parameters:workshop-scenario=idempotency
```

| Customer | Id | Shops |
| --- | --- | --- |
| Chloe | `38175f0f-7049-4aba-8680-f257beb0ac19` | 30 seconds after the shopper starts: buys, pays, and the shopper sends her package |

## Tasks

Use your own purchases for task 1. Each module's Scalar API reference, such as <http://localhost:8080/orders/scalar/>, has `POST /messages`, which publishes a message as if the module sent it: put the message type name from the module's messages document in `type`, such as `Orders.Messaging.RecordOrderPaymentAuthorization` or `payments:payment_failed:v1`, and the message in `payload`. Send each message from the module that publishes it: orders' commands from the orders module, `PaymentFailed` from payments, `ShoppingCartCheckedOut` from carts. The ids are URNs, for example `urn:ecommerce:order:<customer id>-1` and `urn:ecommerce:payment:<customer id>-1`. Times are ISO dates, such as `2026-11-28T10:00:00Z`. Tempo needs a few seconds before a new span shows up in a search.

### 1. Send duplicates yourself

Each case shows what the shop does with a copy of something it has already handled. Case 4 waits 5 minutes for a payment to time out, so start it first and do the others while you wait.

1. **The same command again.** Buy and pay, so the order page shows **Processing**. Then publish `RecordOrderPaymentAuthorization` on `orders-internal`, from the orders module, with your order id and payment id. Find its `command.handle` span in [Tempo][tempo], for example with `{ span.eventdriven.command.type = "RecordOrderPaymentAuthorization" && span.eventdriven.stream.name = "Order-<customer id>-1" }`. Did the order stream get a new event? Why, or why not?
2. **A double click.** Check out a new cart. On the order page, click **Pay now**, go back, and click it again. Do you get two checkout sessions?
3. **A late cancel.** Take a confirmed order and call `CancelOrder` in the orders module's Scalar API reference (<http://localhost:8080/orders/scalar/>). What does it answer? Does the order stream get anything new? Why does the endpoint answer that, and not an error?
4. **A late answer about an old payment.** Check out and don't pay. After 5 minutes the payment times out, and the order page offers **Retry payment**. Retry, pay the new payment, and then publish `PaymentFailed` on `payments-responses`, from the payments module, with the *first* payment's id. What does the order do?
5. **The same checkout again.** Check out a cart, then publish its `ShoppingCartCheckedOut` (`shopping_carts:shopping_cart_checked_out:v1`) again on `shopping_carts-external`, from the carts module. You can copy the payload from the cart's record on [`shopping_carts-external`](http://localhost:8090/ui/clusters/e-commerce/all-topics/shopping_carts-external/messages) in [Kafbat UI](http://localhost:8090), found by your `<customer id>-1` in **Search**: the stored event in pgweb has only the cart's id, and the message needs the products and the total too. How many orders do you have? Compare the copy's `messageId` with the original's. What would happen if the order id were random?

<details>
<summary>Hint</summary>

Compare the span's `eventdriven.stream.version.before` and `eventdriven.stream.version.after`, or read `eventdriven.command.event_count`, and the stream's last `version` before and after, with the [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one stream, with their metadata" in [pgweb](http://localhost:8081). For the double click, look at the payment stream, and at the sandbox's payments page, which lists the calls the provider got. For the same checkout, see [predictable ids](../README.md#predictable-ids). For the old payment, compare the `paymentId` in the order's latest events with the one you published.

</details>

### 2. Duplicates nobody noticed

This task shows how to prove from evidence that a duplicate changed nothing. If you started the workshop again without `down -v`, Chloe bought again, as order `-2`: use her latest order, because the traces and Kafka records of the older one are gone.

1. Look at Chloe's purchase. How many times did the orders module get her `PaymentAuthorized`? With which message ids?
2. How many `RecordOrderPaymentAuthorization` commands did it handle, and what did each append?
3. How many times was her payment captured?

<details>
<summary>Hint</summary>

Search Tempo with [`{ name = "handle PaymentAuthorized" && span.customerId = "38175f0f-7049-4aba-8680-f257beb0ac19" }`][chloe], and compare their `messaging.message.id`. Spans with that name handle either the payment's stored event, inside the payments module, or the event the orders module takes from `orders-payments-responses`: see [our facts and their rumours](../README.md#our-facts-and-their-rumours). Count `PaymentCaptured` per payment stream in pgweb.

</details>

### 3. A contrast: a person's stale command

This task shows when a repeat must not be ignored.

In the carts module's Scalar API reference (<http://localhost:8080/carts/scalar/>), add a product to a cart, then call `RemoveProductItemFromShoppingCart` or `CheckOutShoppingCart` with an old version in `If-Match`. Why does the cart answer an error here, when the order quietly ignored the duplicates above?

<details>
<summary>Hint</summary>

Who sent each command, and who has to decide what happens next?

</details>

## The ticket

> **Finance:** "The broker had a few hiccups this morning. Was anyone charged twice?"

Answer it for Chloe and for every payment, with evidence, and say whether anything needs to change.

## Ask the agent

Ask it:

> I published `RecordOrderPaymentAuthorization` again for order `<order id>`, `PaymentFailed` for the old payment of order `<order id>`, and `ShoppingCartCheckedOut` again for cart `<cart id>`. Prove that nothing changed.

Then ask it the ticket:

> Finance asks if anyone was charged twice. Answer from evidence, and say whether anything needs to change.

Compare its answers with what you found: for each claim, did it name the span, row, message or log line behind it?

## Wrap up

Agree in your group:

- for each case of task 1: what made the copy harmless, and what shows it;
- your answer for Finance, and the query behind it;
- in a system you work on: which message would do harm if it came twice, and what would stop it.

## Solution

[SOLUTION.md](./SOLUTION.md)

[tempo]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[chloe]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%7B%20name%20%3D%20%5C%22handle%20PaymentAuthorized%5C%22%20%26%26%20span.customerId%20%3D%20%5C%2238175f0f-7049-4aba-8680-f257beb0ac19%5C%22%20%7D%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
