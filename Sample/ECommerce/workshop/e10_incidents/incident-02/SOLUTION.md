# Incident 02: the solution

Words from the kit's list used here: [store subscription and checkpoint](../../README.md#store-subscription-and-checkpoint), [at-least-once delivery](../../README.md#at-least-once-delivery), [idempotent handling](../../README.md#idempotent-handling).

The customer is Noah. His case is the same as Chloe's in [exercise 4](../../e04_idempotency/SOLUTION.md#2-duplicates-nobody-noticed).

## What happened

The payments module sent Noah's `PaymentAuthorized` twice, so `payments-responses` holds two records of it with the same message id, and the orders module got both. Brokers and their clients do that: they promise at-least-once delivery, so a message is never lost but sometimes comes twice. A sender that doesn't hear back from the broker sends again, and a consumer that stops before it acknowledges gets the message again. The orders module handled both copies. The first recorded the authorization and confirmed the order. The second found the payment already authorized, so it recorded nothing. Noah was charged once.

## How you can see it

- **Tempo:** in the trace of Noah's **Pay now**, one `process PaymentExternalEventForwarder` span with two `send payments-responses` spans under it: the message was sent twice. Then two spans named `handle PaymentAuthorized`, one under each `send` span, with the same `messaging.message.id`: the same message came twice. The other `handle PaymentAuthorized` span of Noah's purchase is the payments module's store subscription, `MartenEventPublisher`, handling its own stored event, with a different id. Under the second copy, `RecordOrderPaymentAuthorization` has `eventdriven.stream.version.before` equal to `.after`: it stored nothing.
- **Kafbat UI:** two records of Noah's `PaymentAuthorized` on `payments-responses`, with the same `messageId`, both read by the consumer group `orders-payments-responses`. On `orders-internal`, two records of `RecordOrderPaymentAuthorization` with one `messageId` too: a command's id is derived from the message that caused it, so the copy keeps the id. Noah's message is the only one on `payments-responses` that came twice.
- **pgweb:** Noah's order stream has `OrderPaymentAuthorized` once. His payment stream has `PaymentCaptured` once. `PaymentCaptured` is the charge: the provider took the money it held at the authorization. So there was one charge.
- **Sandbox payment provider:** Noah's payment has one `checkout-session` and one `capture` call, both for his order's total. That's the provider's own record of the charge.

## Does anything need to change?

**No.** The order decides what to do from what it has already recorded. When the second copy came, the payment was already authorized, so there was nothing new to record, and nothing new happened after it. That is idempotent handling: handling the same message again changes nothing.

## Asking the agent

With only the `grafana` server, the agent can read traces, metrics, logs and alerts. The traces show the two deliveries of one message, and each payment command's span shows how many events it stored: `CapturePayment` and `ConfirmPaymentCapture` ran once each, and each moved the payment stream one version on. That points to one charge, but it isn't the charge itself: `PaymentCaptured` is a stored event, and the `grafana` server can't read the event store.

With all four servers, the agent can also read Noah's payment stream with the `postgres` server, and the two copies on Kafka with the `kafbat` server.

Check its answers against these facts:

- The charge is `PaymentCaptured`, and Noah's payment stream has one.
- Two deliveries of `PaymentAuthorized` don't mean two charges: the second one recorded nothing in the order stream.
- The copy that came twice is `PaymentAuthorized`, on `payments-responses`, read by `orders-payments-responses`. An answer that says nothing was delivered twice looked only at the commands, such as `CapturePayment` on `payments-requests`.
