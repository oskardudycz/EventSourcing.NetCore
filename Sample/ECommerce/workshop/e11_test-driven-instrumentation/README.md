# Exercise 11: Test-driven instrumentation

## From your own work

How would you find out today that a change broke your traces or the [correlation and causation ids](../README.md#correlation-id-and-causation-id) that link your messages? Would a test fail, or would you find out from a support ticket like Ben's?

## Why

Ben's purchase in exercise 3 fell apart into pieces in Tempo, and no dashboard, alert or test said a word. Traces, metrics and logs are outputs of the system like any other, and an output nobody checks breaks without anyone noticing, usually when you need it most. If telemetry matters for diagnosing production, it needs the same tests as the behaviour it describes: "we should treat Spans (and other Telemetry data) as our system's output" ([Making your system observability predictable](https://event-driven.io/en/making-your-system-observability/), in "Test-Driven Instrumentation").

The sample's tests check more than the messages and the stored events: some of them also check the trace and the ids. This exercise asks what each check sees, and why one isn't enough.

Background reading: [Making your system observability predictable](https://event-driven.io/en/making-your-system-observability/), the [Testing guide](https://event-driven.io/en/guides/testing/), the [Observability guide](https://event-driven.io/en/guides/observability-auditability-and-tracing/), and the sample README's [Testing the application](../../README.md#testing-the-application).

## What you'll learn

- How a test can check a flow's trace and its ids, next to its messages and events.
- Why checking the trace and checking the ids catch different mistakes.
- How to see a test's purchase in Grafana.

## Start

You need the .NET 10 SDK and Docker. Start Grafana from the sample's Compose file:

```shell
docker compose -f docker/docker-compose.yml --profile otel up -d
```

The tests send their telemetry to it when `OTEL_EXPORTER_OTLP_ENDPOINT` points at it, as in the commands below. Without the .NET SDK, work with someone in your group who has it.

## Tasks

### 1. A test that checks the trace

This task is about what a test of one purchase checks.

1. Read `TheProvidersConfirmationConfirmsTheOrderAndRequestsFulfillmentInThePayNowTrace` in `ECommerce.Tests/Purchase/PurchaseTests.cs`. What does each check in `Then([...])` check?
2. Run it on Kafka:

   ```shell
   OTEL_EXPORTER_OTLP_ENDPOINT=http://localhost:4317 dotnet test --project ECommerce.Tests/ECommerce.Tests.csproj --filter 'FullyQualifiedName~PurchaseOnKafkaTests.TheProvidersConfirmationConfirmsTheOrderAndRequestsFulfillmentInThePayNowTrace'
   ```

3. Find its trace in [Tempo][tempo], in the Grafana from Docker Compose. Compare it with what `ExpectTrace` describes.

<details>
<summary>Hint</summary>

Search Tempo for the span names that `ExpectTrace` lists, from the time the test ran.

</details>

### 2. Break the trace in a test

This task is about checks that look at the same flow from different sides.

1. Run the test that removes `traceparent` from the payment answers, as happened to Ben's:

   ```shell
   ./gradlew test --tests 'io.eventdriven.ecommerce.workshop.TestDrivenInstrumentationExerciseTests'
   ```

2. Read the test. Which of `expectTrace`, `expectCorrelatedTrace` and `expectCausation` does it expect to fail, and which to pass?
3. Why do the others pass? What mistake would only `expectCausation` catch?

<details>
<summary>Hint</summary>

Look at what each check reads: the tree of spans it expects, the traces the test's own requests started, or the ids that the messages and events carry.

</details>

### 3. A test in the browser

This task is about testing the telemetry of a purchase made the way a customer makes it.

1. Run the browser test, which shops in Chromium and then looks for the purchase in Grafana. It starts a Grafana of its own in Docker. Install Chromium first, as the sample's README describes in [Where the tests run](../../README.md#where-the-tests-run):

   ```shell
   dotnet test --project ECommerce.Tests/ECommerce.Tests.csproj --filter 'FullyQualifiedName~ShopTelemetryInBrowserTests.APurchaseReachesGrafanaAsOneTraceAsMetricsAndAsLogs'
   ```

2. What does it find in Grafana, and how does it know it is this test's purchase?

<details>
<summary>Hint</summary>

Read what the test checks after the package is sent, and the screenshots it saves in the `screenshots` folder next to the test assembly, `ECommerce.Tests/bin/Debug/net10.0/screenshots`.

</details>

## The ticket

> **Team lead:** "After Ben's case, I want a test that would have caught it. Which test, and what does it check?"

Answer it from task 2.

## Ask the agent

Ask it:

> Which tests in this sample check the trace of a purchase, and which check the correlation and causation ids? What would each of them catch?

Compare its answer with what you found: for each claim, did it name the file behind it?

## Wrap up

Agree in your group:

- for each task: what the test checks, and what it would miss;
- why the sample checks both the trace and the ids, and which check would have caught Ben's case;
- in a system you work on: which test would tell you that a change broke your traces, and if there's none, which one you'd add first.

## Solution

[SOLUTION.md](./SOLUTION.md)

[tempo]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
