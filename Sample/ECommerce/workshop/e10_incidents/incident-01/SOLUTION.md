# Incident 01: the solution

Words from the kit's list used here: [correlation id and causation id](../../README.md#correlation-id-and-causation-id), [trace context](../../README.md#trace-context).

The customer is Mia. Her case is the same as Ben's in [exercise 3](../../e03_observability/SOLUTION.md#3-bens-broken-trace).

## What happened

Mia bought, paid and got her package, and her order is completed. But two of the payment module's answers to the orders module, `PaymentAuthorized` and `PaymentCaptured`, crossed the broker without their `traceparent` header. That header carries the trace context: it is how OpenTelemetry joins the spans of different modules into one trace. Without it, the orders module started a new trace for each of the two answers.

The shop also puts its own ids on every message: the correlation id and the causation id. Those were still there. So Mia's messages are still linked to each other. Only the trace fell apart.

## How you can see it

- **Tempo:** Mia's purchase has two more traces than a normal purchase. Each extra trace starts where the orders module took `PaymentAuthorized` or `PaymentCaptured` from the broker, on its queue `orders-payments-responses`, and that first span has no parent. In a normal purchase, the same span sits under the span that published the message.
- **Kafbat UI:** Mia's messages on `payments-responses`, and their copies on the queue's topic `orders-payments-responses`, have no `traceparent` header. Other customers' messages have it. Mia's messages still have `messageId`, the `correlationId`, `causationId` and `customerId` headers, and `baggage`, which holds the same three ids.
- **RabbitMQ:** the broker deletes a message once it is consumed, so you can't read the headers afterwards. In Tempo, the spans that took Mia's answers from the queue have no parent, which shows the same thing.
- **pgweb:** Mia's events still share their correlation ids, and each causation id points to the message that caused it: an event, which pgweb shows, or a command, whose id is only on its span.

## Does anything need to change?

**No.** The trace broke, but nothing was lost, and nothing went wrong for Mia. The shop links its messages with its own ids as well as the trace, and the ids held. Every span carries the customer id, so one query in Tempo still finds every span of Mia's purchase, across all its traces:

```
{ span.customerId = "29179c4f-3199-4c7e-ad76-721b83dba80d" }
```

## Asking the agent

With only the `grafana` server, the agent can read traces, metrics, logs and alerts. That shows the extra traces, and that each one starts without a parent. It doesn't show why: the headers are on the broker, and the `grafana` server can't read the broker.

With all four servers, the agent can also read Mia's messages on Kafka with the `kafbat` server, which shows the missing header, and her stored events with the `postgres` server, which show that the purchase completed.

Check its answers against these facts:

- The break isn't the `checkout-session` request. Every HTTP request starts a new trace and a new correlation id, so the cart's checkout and **Pay now** always have a trace each, and the provider's answer joins the trace of **Pay now**. The two extra traces start at `orders-payments-responses process`, with no parent.
- The missing header is `traceparent`. `messageId` and `baggage` are still on Mia's messages.
- The purchase completed: the payment stream has `PaymentCaptured`, which is the charge.
- On RabbitMQ, nothing shows the headers afterwards, so an answer that names the missing header there has nothing behind it.
