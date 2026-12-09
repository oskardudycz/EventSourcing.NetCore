# Exercise 6: Concurrency and consistency, the solution

Words from the kit's list used here: [revision and global position](../README.md#revision-and-global-position), [store subscription and checkpoint](../README.md#store-subscription-and-checkpoint).

## 1. Two tabs on one cart

**What you find**

- Tab 2 shows "Your cart has changed. Check it and try again." and stays on the cart page. No cart was checked out: the cart's stream has the two products added, the one removed, and no `ShoppingCartCheckedOut`.
- **Append conflicts**, on the [Purchases](http://localhost:3000/d/purchases) dashboard under **Watch out**, shows one conflict at that moment.

**Why**

Each cart page remembers the version of the cart it showed, and the checkout form sends that version along. The [command handler](../../README.md#cross-module-processes-with-compensation) appends a command's events only if the stream is still at the version that was read, and for a person's command, that is the version the page showed, not the one the handler read. After tab 1 removed a product, the cart's stream was at a newer version. So when tab 2 tried to store the checkout with its old version, the event store refused it instead of overwriting what tab 1 did. That is optimistic concurrency: write only if nobody changed the thing since you read it.

```mermaid
sequenceDiagram
    participant Tab1 as Tab 1
    participant Tab2 as Tab 2
    participant Cart as The cart's stream
    Tab1->>Cart: read: version 1
    Tab2->>Cart: read: version 1
    Tab1->>Cart: remove a product, if still at version 1
    Cart-->>Tab1: appended: now at version 2
    Tab2->>Cart: check out, if still at version 1
    Cart-->>Tab2: conflict: it is at version 2
    Note over Tab2: "Your cart has changed"
```

The shop doesn't try again for the customer, because a person decided from what tab 2 showed. Trying again against the new cart would check out a cart the customer never saw. So the shop stops and lets the customer look again.

Nothing needs to change: the stale checkout is stopped, and the person decides.

In the code: the command is stored with the version the client read in [CommandHandler.cs:60-75](../../../../Core.Marten/Commands/CommandHandler.cs#L60-L75) and [CommandHandler.cs:138-145](../../../../Core.Marten/Commands/CommandHandler.cs#L138-L145), a refused append becomes a `ConcurrencyException` in [CommandHandler.cs:178-186](../../../../Core.Marten/Commands/CommandHandler.cs#L178-L186), and the page shows the message in [ShoppingCartsController.cs:106-110](../../Carts/Carts.Api/CurrentShoppingCarts/ShoppingCartsController.cs#L106-L110).

Read more: [Optimistic concurrency for pessimistic times](https://event-driven.io/en/optimistic_concurrency_for_pessimistic_times/).

## 2. The same, through the web API

**What you find**

- Reading the cart (`Cart`) answers with an `ETag` header, such as `W/"2"`. That's the cart stream's version.
- The add answers the new version in its `ETag`, such as `W/"3"`, the same as the stream's last `version`. A read in Scalar a second later answers `W/"3"` too, and so does a read sent right after the add, as the terminal command does: the cart is read from a view, and Marten updates that view in the same transaction that appends the event.
- With `W/"2"` in `If-None-Match`, the read answers only a version newer than `W/"2"`: `W/"3"`, at once. With the add's `W/"3"`, it waits about a second for a newer one and answers `304 Not Modified`.
- `RemoveProductItemFromShoppingCart` or `CheckOutShoppingCart` with the old value in `If-Match` answers `412 Precondition Failed`. Its detail says which version the request expected, such as "Cannot append to stream urn:ecommerce:cart:<customer id>-1: expected version 2, but it has changed", but neither the detail nor a header says the current one. Reading the cart again gives you the current `ETag`.

**Why**

It's the same rule as in task 1, for any client of the web API. The client says which version it read, in `If-Match`. If the cart has changed since, the shop refuses the change with `412`, and the client has to read the cart again. Every change answers with the new version in `ETag`, so a client keeps that one instead of reading the cart again. The cart's view is updated with the append, but a view updated by a store subscription can be behind, as task 3 shows.

Adding a product sends no `If-Match`. Adding to a cart doesn't depend on what the person saw in it, so the shop doesn't need to ask the person again when someone else changed the cart. So the command handler retries the conflict itself, with a Polly retry. Each try reads the stream again, rebuilds the state, decides again and appends, up to three tries in all, with no delay: the conflict already says the stream has changed, so reading again at once gets the new state. Three adds sent at once to one cart show it in [Tempo][tempo], with `{ span.customerId = "<customer id>" && span.eventdriven.command.type = "AddProductItemToShoppingCart" }`: one request's trace has three `command.handle` spans, each after an `eventStore.readStream` span. For a customer with no cart yet, the first two failed with "Cannot append to stream urn:ecommerce:cart:…-1: expected no stream, but it has changed" and "… expected version 1, but it has changed", and the third appended. **Append conflicts** counts the two conflicts.

Three tries are enough for three writers who start together. With more, the last ones can fail three times and get `412`.

The commands that come from messages, such as the payment's and the stock's answers to the order, are retried the same way. That is safe because the deciders are [idempotent](../README.md#idempotent-handling): if the other writer already did the work, the next try decides no events. Nothing needs to change.

In the code: the endpoints read `If-Match` in [CurrentShoppingCartEndpoints.cs:134-144](../../Carts/Carts.Api/CurrentShoppingCarts/CurrentShoppingCartEndpoints.cs#L134-L144) and answer with the new version, as in [CurrentShoppingCartEndpoints.cs:87](../../Carts/Carts.Api/CurrentShoppingCarts/CurrentShoppingCartEndpoints.cs#L87), the read waits for a newer version in [ConditionalRead.cs:13-31](../../../../Core.WebApi/Http/ConditionalRead.cs#L13-L31), and a conflict becomes `412` in [ApiExceptionHandler.cs:14](../../Carts/Carts.Api/ApiExceptionHandler.cs#L14). The retry is set up in [CommandHandler.cs:22-29](../../../../Core.Marten/Commands/CommandHandler.cs#L22-L29) and used for the commands without a version in [CommandHandler.cs:38-47](../../../../Core.Marten/Commands/CommandHandler.cs#L38-L47); the add calls it in [ShoppingCartFacade.cs:28](../../Carts/Carts/ShoppingCartFacade.cs#L28). The sample's README explains it in [The web API and the shop](../../README.md#the-web-api-and-the-shop) and in [The order decides, the saga only translates](../../README.md#the-order-decides-the-saga-only-translates). Docs: Polly's [retry strategy](https://www.pollydocs.org/strategies/retry.html). [Retry policy](../README.md#retry-policy) compares this retry with the shop's others.

Read more: [How to use ETag header for optimistic concurrency](https://event-driven.io/en/how_to_use_etag_header_for_optimistic_concurrency/).

## 3. A slow view

**What you find**

- While the view is more than a second behind, `OrderStatus` takes about a second and answers `503 Service Unavailable` with `Retry-After: 1`. Once the view has caught up, it answers `200` with the order and an `ETag`.
- With that `ETag` in `If-None-Match`, it waits up to a second for a newer version of the order, and answers `304 Not Modified` if there is none.
- An order that doesn't exist also takes about a second, and then answers `404 Not Found`. After the second, the server reads the order's stream: an `OrderPlaced` there means "not yet" (`503`), no events mean "no such order" (`404`). Right after a checkout, no events can also mean the order isn't placed yet, when the subscriptions are behind: [incident 04](../e10_incidents/incident-04/SOLUTION.md) shows it. The trace shows that read as the last span of each request.
- The order page says "Your order is being placed", and updates by itself when the view catches up. It asks the server every second, and the server holds each request for up to a second.
- **Subscription lag**, on the [Purchases](http://localhost:3000/d/purchases) dashboard, shows `order-statuses` about 10 seconds behind, and the other subscriptions of the PostgreSQL event store behind with it, `order-saga` among them. The store feeds all its subscriptions from one thread, so one slow subscription holds back the others. In your checkout's trace in [Tempo][tempo], the `handle OrderPlaced` span of `order-statuses` takes 10 seconds, though its `project OrderStatuses` takes a millisecond, and the `handle OrderPlaced` span of `order-saga` starts only after it. That subscription runs [OrderSaga](../../Orders/Orders/OrderSaga.cs#L40), which turns `OrderPlaced` into the commands that ask payments for the money and shipments for the stock. So `PaymentAuthorizationRequested` is stored 10 seconds after `OrderPlaced`.

**Why**

The page does ask again, but once a second, and the server holds each request: it does the waiting, not the client. It reads the order again and again for up to one second. The trace shows only the hold and the stream read at the end; the code shows the reads, about twenty: the pause between reads doubles from 10 milliseconds up to 50, plus a random part of up to 10. If the order still isn't there, it answers `503` with `Retry-After`, which tells the client when to ask again. Clients that ask again and again on their own add load exactly when the system is already slow: "Blind client-side retries are no-go for the production systems", so "We're shifting retries from the clients to the backend side" ([Long-polling, how to make our async API synchronous](https://event-driven.io/en/long_polling_and_eventual_consistency/)). The one-second limit keeps a request from hanging, and the server from running out of connections. So the difference from blind retries is the pace: one request a second, each held by the server and answered with when to ask again, instead of as many requests as the client can send.

Nothing needs to change, but there is a cost: one slow subscription slows every subscription of the store, and with them the purchase itself. The payment and the stock were asked for 10 seconds late.

In the code: the server's retries are in [LongPolling.cs](../../../../Core/Projections/LongPolling.cs#L18), the `503` with `Retry-After` in [ApiExceptionHandler.cs:20-32](../../Orders/Orders.Api/ApiExceptionHandler.cs#L20-L32), and the wait for a newer version in [ConditionalRead.cs](../../../../Core.WebApi/Http/ConditionalRead.cs) and [CustomerOrderEndpoints.cs:30-53](../../Orders/Orders.Api/CustomerOrders/CustomerOrderEndpoints.cs#L30-L53).

## The ticket

Neither is a bug, and nothing needs to change. The first customer's second tab showed an old cart: the shop refused to check out what was no longer in the cart, and the customer checked out again. The second customer's order view was behind: the page said so and updated by itself, and the web API answered `503` with `Retry-After` until the view caught up. The order itself was stored at once, but its payment and stock were asked for late, because the other subscriptions waited behind the slow one.

## Asking the agent

**What happened to your cart.** The `postgres` server shows your cart's stream, `urn:ecommerce:cart:<customer id>-1`, by `version`. The `grafana` server shows the **Append conflicts** metric and the checkout's `command.handle` span with its error.

Check its answer against these facts:

- The checkout was refused on purpose, because it carried an old version. It isn't a bug.
- The cart's stream has no `ShoppingCartCheckedOut` from tab 2.

**What `OrderStatus` answered while the view was slow.** The `grafana` server shows the lag of `order-statuses` and the other subscriptions, and the `OrderStatus` requests with their status codes.

Check its answer against these facts:

- The order wasn't lost. Its events were stored; only the view was behind.
- The client doesn't need to retry until it gets the order: the server already does that, for up to a second, and then says when to ask again.

[tempo]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
