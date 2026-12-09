# Exercise 11: Test-driven instrumentation, the solution

Words from the kit's list used here: [trace context](../README.md#trace-context), [correlation id and causation id](../README.md#correlation-id-and-causation-id).

## 1. A test that checks the trace

**What you find**

The test starts from an order with an open checkout. When the provider confirms the payment, it checks:

- the messages published, all of them (`ExpectPublished`);
- the trace, as a tree of spans: `handle RequestFulfillment` below `handle ConfirmPaymentAuthorization` (`ExpectTrace`). The provider's confirmation comes from outside the shop, so it continues the trace of the payment's last event, the one the customer's `checkout-session` request started;
- that every span of the trace has the same correlation id, and that the span that handled each message sits below the span that handled the message that caused it (`ExpectCorrelatedTrace`);
- a business metric: one more order at the `paid` stage of `ecommerce.order.lead.time` (`ExpectMetric`);
- what the warehouse was asked to do.

The test passes, and its trace shows in [Tempo][tempo] with the same tree. With `OTEL_EXPORTER_OTLP_ENDPOINT` pointing at the Grafana from Docker Compose, Ogooreck sends the test's telemetry there, so you can read a test run the same way as the running shop.

**Why**

A test can read a trace the same way you did in exercise 3, and fail when a span is missing or in the wrong place.

In the code: the test is [PurchaseTests.cs:276-294](../../ECommerce.Tests/Purchase/PurchaseTests.cs#L276-L294). `ExpectTrace` and `ExpectCorrelatedTrace` come from Ogooreck, the testing library the sample uses; the sample's README describes them in [Seeing what happens: traces, metrics and logs](../../README.md#seeing-what-happens-traces-metrics-and-logs).

## 2. Break the trace in a test

**What you find**

`expectTrace` fails, with "No span 'handle RequestFulfillment' below 'handle ConfirmPaymentAuthorization'". Without `traceparent`, the orders module starts a new trace when it gets the payment answer, so the spans after it are no longer in the tree the test expects.

`expectCorrelatedTrace` passes. It only reads the traces that the test's own requests started, and the new trace isn't one of them, so it never sees the broken part.

`expectCausation` passes, because the correlation and causation ids still travel with the message, in its metadata and its headers.

**Why the sample has both checks**

They catch different mistakes. If a message loses the trace context but keeps the ids, only the trace check fails, as here and in Ben's case. If an event store loses the ids when it stores an event, no span shows it, and only the id check fails, because it reads the events back from the store.

In the code: the purchase test checks the trace with `ExpectCorrelatedTrace` in [PurchaseTests.cs:184](../../ECommerce.Tests/Purchase/PurchaseTests.cs#L184). The sample's README explains the ids in [Seeing what happens: traces, metrics and logs](../../README.md#seeing-what-happens-traces-metrics-and-logs), under "Correlation and causation ids".

Read more: [Making your system observability predictable](https://event-driven.io/en/making-your-system-observability/), section "Test-Driven Instrumentation", the [Observability guide](https://event-driven.io/en/guides/observability-auditability-and-tracing/) and the [Testing guide](https://event-driven.io/en/guides/testing/). Telemetry is something the system produces, so it can be tested like anything else it produces.

## 3. A test in the browser

**What you find**

`ShopTelemetryInBrowserTests` buys in Chromium, and the warehouse keeper sends the package. Then it finds the purchase in the Grafana it started: as one trace, from the checkout request through `handle ShoppingCartCheckedOut` and `handle PlaceOrder` to `command.handle`, as metrics and as logs. It saves screenshots of the dashboards and the alert rules. It knows which purchase is its own by the order's stream name on the spans, `eventdriven.stream.name`, and by the customer's id in the logs, in [ShopTelemetryInBrowserTests.cs:101-140](../../ECommerce.Tests/Shop/ShopTelemetryInBrowserTests.cs#L101-L140).

## The ticket

A test with `expectTrace` that lists the spans of the flow across the broker, down to `handle RequestFulfillment`, such as the test in task 1. It would have failed in Ben's case. `expectCorrelatedTrace` wouldn't have, because it only reads the traces the test's own requests started, and `expectCausation` wouldn't have, because the ids were still there.

## Asking the agent

The tests are in the code, not in the running shop, so the agent answers this one from the files, not from the MCP servers.

Check its answer against these facts:

- `PurchaseTests` checks the trace with `expectTrace` and `expectCorrelatedTrace`, and its checkout test also checks the ids with `expectCausation`. `ObservabilityScenarioTests` checks the ids of a whole purchase, and `TestDrivenInstrumentationExerciseTests` shows which check catches a lost `traceparent`.
- `OtlpExportTests` sends a checkout to Grafana and finds it there as one trace, as metrics and as logs. It also checks that the dashboards show a payment that timed out, and that a refused capture fires the **Capture failed** alert. `ShopTelemetryInBrowserTests` finds a purchase made in a browser as one trace, as metrics and as logs.
- The trace checks read the spans. `expectCausation` reads the ids that the messages and the stored events carry.
- The tests use the real OpenTelemetry setup and read the finished spans. The repository's rules forbid mocking libraries.
- Each claim should name its file. For a claim without one, ask "which file shows that?".

[tempo]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
