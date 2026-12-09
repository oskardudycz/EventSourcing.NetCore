# Exercise 8: Compensation and deadlines, the solution

Words from the kit's list used here: [idempotent handling](../README.md#idempotent-handling).

## 1. Out of stock, and a rejected package

**What you find**

- **Out of stock:** the order records `OrderShipmentFailed`, and the page offers only **Cancel order**. The order waits for the payment's answer before it cancels.
  - Paid through `CreateCheckoutSession`: the order is canceled at once, and the shop sends `CancelPayment`, so the held money is released.
  - Not paid: the order is canceled when the payment times out, and there is no payment to cancel.
- **Rejected:** the order is canceled, and the shop sends `CancelPayment` and `ReleaseStock`. `OrderCanceled` says where the payment and the shipment stood, in `paymentStatus` and `shipmentStatus`.

**Who decided**

The order. It records each failure as its own event, and cancels once the other side has answered. Its `OrderCanceled` says what was held, so it says what has to be released. The order saga, [OrderSaga](../../src/main/java/io/eventdriven/ecommerce/orders/OrderSaga.java#L22), which sends the commands to the other modules, only turns `OrderCanceled` into those commands: it keeps no state of its own and decides nothing.

Nothing needs to change.

In the code: the order records the failure in [OrderDecider.java `recordShipmentFailure`](../../src/main/java/io/eventdriven/ecommerce/orders/OrderDecider.java#L120) and cancels in [OrderDecider.java `progress`](../../src/main/java/io/eventdriven/ecommerce/orders/OrderDecider.java#L164). The saga turns the cancel into commands in [OrderSaga.java `onOrderCanceled`](../../src/main/java/io/eventdriven/ecommerce/orders/OrderSaga.java#L221). The sample's README explains it in [The order decides, the saga only translates](../../README.md#the-order-decides-the-saga-only-translates) and [When a step fails](../../README.md#when-a-step-fails).

Read more: [Saga and Process Manager - distributed processes in practice](https://event-driven.io/en/saga_process_manager_distributed_transactions/), on what to do when an event lacks the data for the next command: the module that owns the data answers with its own event that carries it.

## 2. The provider refuses the charge

**What you find**

- After the package is sent, the provider refuses to take the money. The payment records `PaymentCaptureFailed`, with the reason, and tells the order with `PaymentFailed` on `payments-responses`, a message it sends but doesn't store. The order records `OrderPaymentFailed`, with a deadline to pay again in `dueAt`. The order page offers **Retry payment**, and the alert **Capture failed** fires at once.
- Jan pays again. The new payment is authorized and captured, and his order completes.
- Jo doesn't. When `dueAt` passes, the unpaid orders worker closes the order with `OrderClosedUnpaid`, and the alert **Money lost** fires.

**Why the shop doesn't cancel**

The goods are gone, so there is nothing to release, and canceling would say that nothing happened when a package was delivered. So the order stays open, with a deadline, and the customer gets a way to put it right: **Retry payment**.

Does anything need to change? Not in the code. Getting the money from Jo is outside the shop, and **Money lost** tells a person to follow it up.

In the code: the order records the failure once per payment in [OrderDecider.java `recordPaymentFailure`](../../src/main/java/io/eventdriven/ecommerce/orders/OrderDecider.java#L109), and the worker that closes unpaid orders is [UnpaidOrdersWorker.java](../../src/main/java/io/eventdriven/ecommerce/orders/unpaid/UnpaidOrdersWorker.java#L18).

Read more: [No, it can never happen!](https://event-driven.io/en/no_it_can_never_happen/), on treating errors as requirements, and giving users a way out.

## 3. A warehouse that never answers

**What you find**

- Nobody decides on Kim's package. When `captureBefore` passes, the worker [AuthorizationExpiryWorker](../../src/main/java/io/eventdriven/ecommerce/payments/authorization/AuthorizationExpiryWorker.java#L18) sends `ExpirePaymentAuthorization`. The payment records `PaymentAuthorizationExpired`, the order is canceled, and the products are released. **Money lost** fires too: the hold on the money ran out before the shop could charge it.
- The span `handle ExpirePaymentAuthorization`, found with [`{ span.eventdriven.stream.name = "Payment-9029ded1-e860-4ddc-8282-8781e931659e-1" && span.eventdriven.command.type = "ExpirePaymentAuthorization" }`][kim], continues the payment's trace, not a new one. A command from outside the shop takes over the trace and the ids of the last event in the stream it changes, in [CommandHandler.java:178-183](../../src/main/java/io/eventdriven/core/commands/CommandHandler.java#L178-L183); see [Trace context](../README.md#trace-context).
- `OrderCanceled` says `reason` `PaymentFailed`, `paymentStatus` `NotAuthorized` and `shipmentStatus` `Reserved`, after an `OrderPaymentFailed`. For the order, an expired hold is a failed payment like any other: the payments module tells it with one `PaymentFailed`, which carries no reason, whether the customer didn't pay in time, the hold ran out, or the charge was refused. The order reacts the same way to all three, so it doesn't need to know which. Only the payment stream says what happened: `PaymentAuthorizationExpired`.

**Why**

A deadline and a worker make sure that nothing waits forever: "It is always worth having a background worker that will send an event when the maximum processing time was reached" ([Saga and Process Manager](https://event-driven.io/en/saga_process_manager_distributed_transactions/)).

Nothing needs to change in the code. **Money lost** fired, because a sale was lost to a warehouse that never answered, and a person has to look at that.

**How the worker runs.** The payments module keeps a view of the authorized payments with their `captureBefore`: a to-do list, updated by a [store subscription](../README.md#store-subscription-and-checkpoint) from the payment events. Spring's scheduling calls the worker every `workers.interval`, 15 seconds in the workshop and one minute otherwise. The worker asks the view which holds have passed, and publishes one `ExpirePaymentAuthorization` for each, with the time it woke up in `expiredAt`, on `payments-internal`. The worker keeps no rules: the payment's decider decides, in [PaymentDecider.expireAuthorization](../../src/main/java/io/eventdriven/ecommerce/payments/PaymentDecider.java#L86). That is why Kim's order was canceled up to 15 seconds after `captureBefore`, not at that moment.

In the code: the view is [AuthorizedPayments.java](../../src/main/java/io/eventdriven/ecommerce/payments/authorization/AuthorizedPayments.java#L48), the worker [AuthorizationExpiryWorker.java](../../src/main/java/io/eventdriven/ecommerce/payments/authorization/AuthorizationExpiryWorker.java#L18), its schedule [ScheduledAuthorizationExpiryWorker.java:16-19](../../src/main/java/io/eventdriven/ecommerce/payments/authorization/ScheduledAuthorizationExpiryWorker.java#L16-L19), with the interval in [application-workshop.properties:8](../../src/main/resources/application-workshop.properties#L8), and the payment records the expiry in [PaymentDecider.java `expireAuthorization`](../../src/main/java/io/eventdriven/ecommerce/payments/PaymentDecider.java#L86). The sample's README explains the three workers in [When a step fails](../../README.md#when-a-step-fails), under **Deadlines and workers**. Docs: [Spring Framework: Task Execution and Scheduling](https://docs.spring.io/spring-framework/reference/integration/scheduling.html).

## 4. A wake-up that comes twice

**What you find**

- Publishing `ExpirePaymentAuthorization` again for Kim's payment stores nothing: the payment is no longer authorized.
- Publishing it for an authorized payment whose `captureBefore` hasn't passed stores nothing either.

**Why**

The payment checks both things before it expires an authorization: that it is still authorized, and that the command's `expiredAt` isn't before `captureBefore`. So a wake-up that comes twice, or too early, changes nothing, and the workers' commands are idempotent too.

The payment takes the time from the command, not from its own clock: the worker puts in `expiredAt` the time it woke up. So a command that claims a later `expiredAt` would expire the hold early. The check trusts whoever sends the command, and only the payments module's own worker sends it, on its own channel `payments-internal`.

Nothing needs to change.

In the code: [PaymentDecider.java:86-90](../../src/main/java/io/eventdriven/ecommerce/payments/PaymentDecider.java#L86-L90).

## The ticket

The two packages that left without payment are Jan's and Jo's: the provider refused to take their money after the packages were sent. The shop asked both to pay again. Jan did. Jo didn't, so the order was closed unpaid when the deadline passed, and **Money lost** fired for it. Getting that money is for a person, outside the shop.

The released hold is Kim's. The warehouse never decided on the package, the provider's hold on the money ran out, and the shop canceled the order and released the products. **Money lost** fired for it too, because a sale was lost to a warehouse that never answered, and a person has to look at why.

## Asking the agent

**Why each canceled order was canceled.** The `postgres` server shows `OrderShipmentFailed`, and `OrderCanceled` with its `paymentStatus` and `shipmentStatus`. The `grafana` server shows the `CancelPayment` and `ReleaseStock` spans.

Check its answer against these facts:

- The order decided to cancel, and what to release: `OrderCanceled` carries `paymentStatus` and `shipmentStatus`.
- The saga only turned `OrderCanceled` into the commands, `CancelPayment` and `ReleaseStock`.

**Why Jan's and Jo's orders aren't completed.** The `postgres` server shows the reason in `PaymentCaptureFailed` and the deadline in `OrderPaymentFailed`'s `dueAt`. The `grafana` server shows the **Capture failed** alert.

Check its answer against these facts:

- The provider refused the charge: the reason is in `PaymentCaptureFailed`.
- Nobody was charged, so nobody was refunded.

**Why Kim's order was canceled.** The `postgres` server shows `captureBefore` in the payment stream and the reason in `OrderCanceled`. The `grafana` server shows the `handle ExpirePaymentAuthorization` span.

Check its answer against these facts:

- The provider didn't refuse anything.
- The hold expired because nobody decided on the package before `captureBefore`.
- The order calls it `PaymentFailed`. Only the payment stream's `PaymentAuthorizationExpired` says why.

[tempo]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[kim]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%7B%20span.eventdriven.stream.name%20%3D%20%5C%22Payment-9029ded1-e860-4ddc-8282-8781e931659e-1%5C%22%20%26%26%20span.eventdriven.command.type%20%3D%20%5C%22ExpirePaymentAuthorization%5C%22%20%7D%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
