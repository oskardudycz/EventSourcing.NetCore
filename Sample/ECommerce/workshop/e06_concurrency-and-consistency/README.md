# Exercise 6: Concurrency and consistency

## From your own work

Have two people, or one person in two tabs, ever changed the same thing at the same time in a system you work on? Whose change won, and did anyone notice? Have you seen a page show old data right after you saved something?

## Why

A customer has her cart open in two tabs. In one she removes the trail shoes; in the other, which still shows them, she clicks **Check out**. If the shop takes the second tab at its word, she buys shoes she no longer wants. If it quietly merges the two, nobody knows what she agreed to pay. Two writers who both read the same state and then write is the oldest race in software, and an event-driven shop has it too.

The other side of the same coin is reading. The shop writes an order's events first and builds the views that pages read from them a moment later, so a view can be behind what was just written: it is *eventually* consistent. A customer who placed an order and sees "not found" thinks it was lost. Clients that keep asking until the view catches up can do more harm than the delay: "Too often, we decide to perform retries on our clients until we get satisfying data" ([Long-polling, how to make our async API synchronous](https://event-driven.io/en/long_polling_and_eventual_consistency/)).

This exercise asks what the shop does when two tabs change one cart, and what a client sees while a view is behind.

Background reading: [Optimistic concurrency for pessimistic times](https://event-driven.io/en/optimistic_concurrency_for_pessimistic_times/), [How to use ETag header for optimistic concurrency](https://event-driven.io/en/how_to_use_etag_header_for_optimistic_concurrency/), the [Optimistic concurrency guide](https://event-driven.io/en/guides/optimistic-concurrency/) and the [Eventual consistency guide](https://event-driven.io/en/guides/eventual-consistency/).

## What you'll learn

- What the shop does when two writers change one cart from the same state, and why it doesn't decide for the person.
- How the web API tells a client which version it read, and what happens when it sends an old one.
- What a client sees while a view is behind, and where the waiting happens.

## Start

Start the workshop with the scenario `concurrency-and-consistency`. It has no named customers: you are the customer.

```shell
WORKSHOP_SCENARIO=concurrency-and-consistency docker compose -f docker/docker-compose.yml --profile workshop up
```

Or, with the .NET SDK, run the shop and the shopper from your local code with Aspire, next to the same services:

```shell
dotnet run --project ECommerce.AppHost --launch-profile workshop -- --Parameters:workshop-scenario=concurrency-and-consistency
```

## Tasks

### 1. Two tabs on one cart

This task shows what happens when two tabs change one cart.

1. Log in to the shop and add two products to your cart.
2. Open the cart in a second tab.
3. In tab 1, remove one product.
4. In tab 2, which still shows both, click **Check out**.
5. What does the shop show? Did it check out a cart?
6. Open the [Purchases](http://localhost:3000/d/purchases) dashboard and find **Append conflicts**, under **Watch out**. What does it show for that moment?
7. Why doesn't the shop check out what tab 2 showed, and why doesn't it try again for you?

<details>
<summary>Hint</summary>

Read your cart's stream before and after, with the [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one stream, with their metadata" in [pgweb](http://localhost:8081) and `'urn:ecommerce:cart:<customer id>-1'`. `version` starts at 1. Then look at what the checkout form sent along with the request.

</details>

### 2. The same, through the web API

This task shows how a client of the web API learns which version it read, and what an old one gets.

In the carts module's Scalar API reference (<http://localhost:8080/carts/scalar/>):

1. Read your current cart, and note the response headers.
2. Add a product. Which `ETag` does the add answer? Read the cart right after it: does the read answer the same? In Scalar a read comes a second later at best, so also add and read in one go from a terminal, with your customer id and a product id from step 1:

   ```shell
   curl -si -X POST localhost:8080/customers/<customer id>/shopping-carts/current/product-items -H 'Content-Type: application/json' -d '{"productId": "<product id>", "quantity": 1}' | grep -i etag; curl -si localhost:8080/customers/<customer id>/shopping-carts/current | grep -i etag
   ```

   Read it once more, with the value from step 1 in `If-None-Match`, and then with the add's value. What does each answer, and how long does it take?
3. Send `RemoveProductItemFromShoppingCart` or `CheckOutShoppingCart` with the value from step 1 in `If-Match`. What does it answer, and how do you learn the current version?

<details>
<summary>Hint</summary>

Compare the header value with the cart stream's last `version`, from the [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one stream, with their metadata" in [pgweb](http://localhost:8081). The cart is read from a view, which the cart's events update.

</details>

### 3. A slow view

This task shows what a client sees while a view is behind, and where it waits.

1. On the Developer tools page (<http://localhost:8080/developer-tools>), turn on the slow order statuses. It slows by 10 seconds the order statuses of the customer you're logged in as.
2. Check out a cart, and as soon as the order is placed, call `OrderStatus` (`GET /customers/{customerId}/orders/{orderId}`) in the orders module's [Scalar API reference](http://localhost:8080/orders/scalar/). The order id is in your order page's address, after `/orders/`. Call it again a few times. What does it answer, with which headers, and how long does each call take?
3. When it answers the order, call it again with its `ETag` in `If-None-Match`. What does it answer? Call it also for an order that doesn't exist: your order id with `-99` at the end instead of `-1`. What does that answer, and after how long?
4. Look at your order page in the shop while the view is slow. What does it say, and does it change on its own?
5. Watch **Subscription lag** on the [Purchases](http://localhost:3000/d/purchases) dashboard. Which subscriptions are slowed besides the order statuses? What in your purchase waits because of it?
6. The page asks again every second too. How is that different from a client that retries as fast as it can until the order is there? How long does the server hold each request, and what does it answer at the end?

<details>
<summary>Hint</summary>

Time each call, and read the `Retry-After` header. For the other subscriptions, open your checkout's trace in [Tempo][tempo], with `{ span.eventdriven.stream.name = "Order-<customer id>-<n>" }`, and compare when each `handle OrderPlaced` span starts and ends.

</details>

## The ticket

> **Support:** "A customer says the shop told her 'Your cart has changed' when she checked out. Another says his order page said 'Your order is being placed' for a while. Are these bugs?"

Answer both from tasks 1 and 3: what happened, and whether anything needs to change.

## Ask the agent

Ask it, with your customer id:

> My checkout in the second tab said that my cart had changed. What happened to my cart, step by step? Back each step with a stored event or a span.

Then ask:

> While the order statuses were slow, what did `OrderStatus` answer for my order, and why?

Compare its answers with what you found: for each claim, did it name the span, row, message or log line behind it?

## Wrap up

Agree in your group:

- for each task: whether anything needs to change, and what shows it;
- why the shop leaves the decision to the person in task 1, and what it would cost to decide for them;
- in a system you work on: what happens when two people save the same thing at the same time, and what a page shows right after a save.

## Solution

[SOLUTION.md](./SOLUTION.md)

[tempo]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
