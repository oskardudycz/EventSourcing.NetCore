# Exercise 3: Observability

## From your own work

Think of the last time you followed one request across services. How did you tie the pieces together: a trace, an id in the logs, timestamps? What did you do when a piece was missing?

## Why

Support writes: "We can't follow Ben's payment in one trace. His order looks fine, it's completed, but in Tempo his purchase falls apart into more pieces than anyone else's." Ben got his package, and nobody can say what happened to his payment without stitching the pieces together by hand. When a real problem hides in a case like his, guessing in production is what [Making your system observability predictable](https://event-driven.io/en/making-your-system-observability/) calls "Guess Driven Development".

Dashboards and alerts track the *known unknowns*, "scenarios we don't want but know can happen". A purchase crosses four modules and a broker, so to follow one you need what ties its messages together: OpenTelemetry's [trace context](../README.md#trace-context), and the sample's [correlation and causation ids](../README.md#correlation-id-and-causation-id). This exercise asks what each of them shows, for your purchase and for Ben's.

Background reading: [Making your system observability predictable](https://event-driven.io/en/making-your-system-observability/), [When Logs and metrics are not enough](https://event-driven.io/en/when-logs-and-metrics-arent-enough/) and the [Observability guide](https://event-driven.io/en/guides/observability-auditability-and-tracing/).

## What you'll learn

- Which signal tells you that something is wrong (metrics, dashboards, alerts) and which tells you why (traces and their business attributes).
- How the correlation and causation ids pass from message to message, and where each one is stored or sent.
- How to follow a purchase whose trace is broken, and whether anything needs to change.

## Start

Start the workshop with the scenario `observability`:

```shell
WORKSHOP_SCENARIO=observability docker compose -f docker/docker-compose.yml --profile workshop up
```

Or, with the .NET SDK, run the shop and the shopper from your local code with Aspire, next to the same services:

```shell
dotnet run --project ECommerce.AppHost --launch-profile workshop -- --Parameters:workshop-scenario=observability
```

| Customer | Id | Shops |
| --- | --- | --- |
| Ben | `de5ea32a-c6a2-45b7-8ad2-c8dec11c76d1` | 30 seconds after the shopper starts: buys, pays, and the shopper sends his package |

## Tasks

### 1. What the dashboards and alerts say about Ben

This task shows what metrics and alerts can tell you, and what they can't.

Wait until Ben has shopped and his package was sent. Open the [Purchases](http://localhost:3000/d/purchases) dashboard and the [alert rules](http://localhost:3000/alerting/list).

1. Does anything on the dashboard or in the alerts show that Ben's purchase is different from anyone else's?
2. Which question would an alert have to watch to catch his case? Could you have written it before you knew about it?

<details>
<summary>Hint</summary>

Look at what each panel counts and what each rule watches, and whether Ben's purchase changes any of them.

</details>

### 2. Follow the ids of your purchase

This task shows how the correlation and causation ids pass from message to message.

Buy something yourself, as in [exercise 1](../e01_tools/): log in, add two products, check out, pay with `4242 4242 4242 4242`, and send the package on the sandbox warehouse page.

1. Run the [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one purchase" in [pgweb](http://localhost:8081), with your `<customer id>-1`, and read each event's `event_id`, `correlation_id` and `causation_id`. The saved query "Events of one correlation id", with one of those ids, shows every event that shares it. How many correlation ids do you find, leaving out the products you added? Which events share each one, and which click started it?
2. For each event, find the message its causation id points to. Is any of them in the database? Where are the others?
3. In [Tempo][tempo], find the two spans named `handle ConfirmPaymentAuthorization` of your payment: one is in the trace of your payment on the sandbox page (`{ name = "POST sandbox/checkout/{sessionId}" }` at the time you paid), the other in the **Pay now** trace. Read `messaging.message.correlation_id` on both. One carries an id that is in none of your events. Which one, and which one carries the id of **Pay now**? Which correlation id do the events stored after the confirmation carry, and why?

<details>
<summary>Hint</summary>

Look for a causation id as `messaging.message.id` in Tempo. Each click in the shop is a new HTTP request.

</details>

### 3. Ben's broken trace

This task shows how to follow a purchase whose trace is broken.

Ben's customer id is `de5ea32a-c6a2-45b7-8ad2-c8dec11c76d1`, so his order is `Order-de5ea32a-c6a2-45b7-8ad2-c8dec11c76d1-1`.

1. Find the traces of Ben's purchase in Tempo with [`{ span.customerId = "de5ea32a-c6a2-45b7-8ad2-c8dec11c76d1" }`][ben], and yours with your customer id. Each of your traces starts with an HTTP request. Where do the traces start that yours don't have?
2. Check whether Ben's messages are still linked by their correlation and causation ids, in `mt_events` and in the messages' headers.
3. In [Kafbat UI](http://localhost:8090) › **Topics**, compare the headers of Ben's messages with another customer's, on each topic his purchase used: open a topic's **Messages**, search for `de5ea32a-c6a2-45b7-8ad2-c8dec11c76d1-1`, and click **+** next to a message. On which topic do they differ? What is missing, and what is still there?
4. Ask Tempo a question no dashboard answers: find every span of Ben's, across all his traces, with one query.

On RabbitMQ, consumed messages aren't kept, so you can't read their headers afterwards. Compare the parents of the consumer spans in Tempo instead.

<details>
<summary>Hint</summary>

Look at the parent of the first span of each extra trace, and at the attributes the spans carry.

</details>

## The ticket

> **Support:** "We can't follow Ben's payment in one trace. His order looks fine, it's completed, but in Tempo his purchase falls apart into more pieces than anyone else's."

Answer it from task 3: what happened to Ben's trace, and does anything need to change? If nothing does, say what still links Ben's messages.

## Ask the agent

Ask it:

> Give me the correlation and causation chain of my purchase, order `<customer id>-1`. Which correlation ids are there, and which message caused which?

Then ask it the ticket:

> Why does Ben's purchase, customer `de5ea32a-c6a2-45b7-8ad2-c8dec11c76d1`, have more traces than other purchases?

Compare its answers with what you found: for each claim, did it name the span, row, message or log line behind it? On RabbitMQ, ask it the same and see what it can't read.

## Wrap up

Agree in your group:

- which signal could tell you that something was wrong with Ben's purchase, and which told you why;
- your answer to the ticket, and what shows it;
- in a system you work on: if a trace fell apart, what else would still link the pieces?

## Solution

[SOLUTION.md](./SOLUTION.md)

[tempo]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
[ben]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%7B%20span.customerId%20%3D%20%5C%22de5ea32a-c6a2-45b7-8ad2-c8dec11c76d1%5C%22%20%7D%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
