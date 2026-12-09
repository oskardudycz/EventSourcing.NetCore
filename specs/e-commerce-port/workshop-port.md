# Porting the JVM workshop kit to .NET

Goal: the JVM e-commerce workshop ("Light and dark side of event-driven architecture") runs on the .NET sample in `Sample/ECommerce`, started either from the Aspire AppHost or from Docker Compose. JVM root used below: `EventSourcing.JVM/samples/e-commerce` (written as `jvm/`). .NET root: `Sample/ECommerce` (written as `net/`).

This file was written from the working tree on 2026-12-09, while other agents were changing ServiceDefaults, the AppHost, the gateway, telemetry and EventCatalog. Where this file says ".NET has it", check the file again before building on it.

## 1. What the JVM workshop setup consists of

- **Scenarios.** A scenario is a name, a list of named customers and a list of faults. Each fault has a switch mode: always on, on at start, or off at start. Files: `jvm/src/main/java/io/eventdriven/ecommerce/workshop/Scenario.java:13-92`, with the customer's actions in `Plays` (36-43) and the five places a fault can sit in `Edge` (62-72). `Scenarios.java:44-84` lists 18 named customers with fixed ids and start times. `Scenarios.java:86-179` lists 17 scenarios: `tools`, `integration`, `observability`, `idempotency`, `delivery-guarantees`, `concurrency-and-consistency`, `ordering`, `compensation-and-deadlines`, `tests` and `incident-01` to `incident-06`. `WorkshopScenario.java` switches the faults on at start and on request, and lists the live switches (65-70). `WorkshopConfig.java:51-66` reads `workshop.scenario` (env `WORKSHOP_SCENARIO`). An unknown name stops the start. The fault timings are in `FaultTimings.java` and `application.properties:80-82`: stock reserved 20 s late, slow send 30 s, slow write 10 s. For the participant: the faults happen the same way, at the same moment, on every machine.
- **Faults at the edges, in the app's own code.** `core/messaging/faults/MessageFaults.java` and `FaultyMessageBus.java` handle `RemoveTraceContext`, `DeliverTwice`, `Delay`, `SlowHandling` and `FailEveryPublish`. `core/eventstore/faults/SubscriptionFaults.java` and `FaultyEventStore.java` handle `FailOnceAfterHandling`, `FailEveryWrite` and `SlowWrite`, on one store subscription. `ECommerceApplicationConfig.java:133-139,182,267` always wires them. The sandbox faults are in `SandboxPaymentGateway.java:34-38` and `SandboxWarehouse.java:41-45`. `workshop/DatabaseFaults.java:25-41` adds a PostgreSQL trigger that refuses one commit of `order_status` with a serialization failure. `workshop/SequenceGaps.java:30-44` uses `PostgreSQLEventStore.rollBackAppends` (`PostgreSQLEventStore.java:181-194`) to burn global positions every minute. "Two consumers per queue" is `ConsumersPerQueue`, in `KafkaMessageBus.java:322-327` and `RabbitMQMessageBus.java:263-268`. JVM README lines 703-708 describe all of these.
- **The workshop profile.** `application-workshop.properties:1-8` sets the PostgreSQL event store and short deadlines: payment validity 5 min, authorization hold 10 min, payment terms 10 min, and workers every 15 s. For the participant: deadlines pass within a session.
- **Named customer login.** `NamedCustomerLogin.java:22-31`, `POST /shop/named-customers/login`, gives a scenario's customer their fixed id. It works only while a scenario runs.
- **Developer tools page.** `DeveloperToolsPage.java:42-110` and `templates/workshop/developer-tools.html`, at `/developer-tools`. The page shows the running scenario and has a switch for each fault that is not always on. It also has "Slow view", which slows the order statuses of the logged-in customer by 10 s, only in `concurrency-and-consistency`, and "Two consumers per queue", only in `ordering`.
- **Shopper.** `workshop/shopper/Shopper.java`, `Visit.java` and `ShopClient.java` are a second main class in the same jar. The shopper buys through the HTTP API and the sandbox pages. A background customer comes every 10 to 20 s, with a fixed seed. One in 20 pays with a declined card, one in 20 buys the sold-out product, and one in 20 gets the package rejected (`Shopper.java:129-140`). The named customers come at their moments (`Shopper.java:142-162`). The shopper retries a 404 or 503 with back-off, and stops when the shop has not answered for a minute (`Shopper.java:63-83`). For the participant: dashboards and alerts show real traffic, and the faults hit real purchases.
- **Publishing a message yourself.** Springwolf UI's **Publish** button calls `core/documentation/InMemoryPublishingController.java`. It publishes through the app's `MessageBus` on any broker, with `correlationId`, `causationId` and `customerId` taken from the headers. Exercises 4, 5 and 8 use it.
- **Browser tools.** The kit README lists them at `workshop/README.md:126-143`:
  - pgweb, read-only, with five saved queries in `pgweb/queries/*.sql` (`docker-compose.yml:64-79`);
  - Kafbat UI on a read-only cluster (113-127);
  - the RabbitMQ management UI;
  - Grafana with three dashboards and the alert rules (151-165);
  - EventCatalog (170-177), Swagger UI and Springwolf UI.
- **Read-only MCP servers for agents** (`docker-compose.yml:179-255`):
  - Grafana MCP with `--disable-write`;
  - Postgres MCP Pro in restricted mode, as the read-only role from `mcp/postgres/agent-role.sql`;
  - Kafbat UI's MCP;
  - the RabbitMQ MCP server run in supergateway;
  - two supergateway bridges from SSE to Streamable HTTP, for Codex and OpenCode.

  `.mcp.json`, `.codex/config.toml` and `opencode.json` connect the three agents to the servers. `AGENTS.md` (with `CLAUDE.md`) tells the agent how to read each server. `.claude/settings.json`, `.codex/config.toml` and `opencode.json` stop the agent from reading `Scenarios.java` and the `SOLUTION.md` files. The kit README describes this at `workshop/README.md:218-246`.
- **Running it.** The `Dockerfile` builds two images: the app (the shopper uses the same image with another main class) and the EventCatalog site. CI publishes both to ghcr, with the tag in `.env`. There are two Compose profiles. `workshop` starts everything, including the app (`docker-compose.yml:260-293`) and the shopper (295-307). `workshop-services` starts everything except those two. `./gradlew workshop -Pscenario= -Pbus=` (`build.gradle:164-196`) runs the app and the shopper from local code next to `workshop-services`.
- **The kit's documents.** `workshop/README.md` has the exercise list (22-36), how to work through an exercise (38-57), start and clean up (68-124), the browser tools (126-143), "Finding a purchase" (145-216), the agent (218-246), named customers (248-252) and "Words we use" (254-346, with the retry policy table at 286-314). Each `workshop/eNN_*/` folder has a `README.md` and a `SOLUTION.md`. The screenshots are in `assets/workshop/*.png`. JVM README 699-712 and HOWTO 66-123 describe the workshop too.
- **Trainer tools.** `.agents/check-exercise/` (HOWTO 343-349) asks Claude Code and Codex each exercise's "Ask the agent" questions against a running workshop. `./gradlew workshopTest` (`build.gradle:198-206`) starts both ways of running, on both brokers.
- **Tests** (`jvm/src/test/java/io/eventdriven/ecommerce/workshop`):
  - `ScenarioTests` (8) and `DeveloperToolsTests` (21);
  - `shopper/ShopperTests` (10);
  - one scenario test class per exercise: Tools 1, Integration 1, Observability 5, Idempotency 8, DeliveryGuarantees 4, Concurrency 13, Ordering 13 plus OrderingOnRabbitMQ 3, Compensation 11, Incident 10, TestDrivenInstrumentationExercise 3;
  - `WorkshopDocsTests` (12);
  - `WorkshopComposeTests` (15) and `WorkshopGradleTests` (3);
  - `McpTests` (38).

## 2. The exercises and what each one needs

Every exercise needs the shop, the shopper, the scenario, Grafana, pgweb, a broker UI, and the MCP servers for "Ask the agent". The .NET sample has none of these yet except the shop, Grafana and the sandboxes. Each item below lists only what the exercise needs beyond that.

- **e01 Tools** (scenario `tools`, no faults). The participant finds one purchase in Tempo, pgweb, Kafbat, the views, the checkpoints and the Purchases dashboard. They then answer questions from the documentation only, and check that every MCP server refuses a write.
  - Already in .NET: the Purchases dashboard (`net/docker/observability/dashboards/purchases.json`); the span attributes `eventdriven.stream.name`, `messaging.message.*` and the customer id from baggage (`net/ECommerce.ServiceDefaults/BaggageSpanTags.cs`); EventCatalog; Scalar instead of Swagger and Springwolf (`net/ECommerce.Tests/Shop/ApiReferenceInBrowserTests.cs`).
  - Missing: the pgweb queries rewritten for Marten's tables (`mt_events` and `mt_event_progression` in each module's schema), Kafbat, and the read-only MCP servers.
  - JVM test: `ToolsScenarioTests` (1).
- **e02 Integration** (scenario `integration`). The participant compares a stored `PaymentAuthorized` with the one on `payments-responses`, follows the forwarders (`forward .*` spans, `PaymentExternalEventForwarder`), finds a timed-out payment, and compares the two `ShipmentFailed`. They then read the topology: the record key, the queue topics, and the RabbitMQ exchanges with their bindings.
  - Already in .NET: the forwarders (`net/Payments/Payments/External/PaymentExternalEventForwarder.cs`, and the same in Shipments) and the forward span name.
  - Different in .NET: the summaries are inline projections (`net/Payments/Payments/Config.cs:43`), so the `project .*Summaries` spans of task 2.1 do not exist in that form. The .NET Kafka bus has no queue topics such as `orders-payments-responses` (todo.md item 10, Kafka without queue topics), so task 3.2 must be rewritten.
  - JVM test: `IntegrationScenarioTests` (1).
- **e03 Observability** (Ben: `RemoveTraceContext` on Payments' published external events). The participant checks that the dashboards and alerts show nothing, follows the correlation and causation ids of their own purchase, and finds Ben's extra traces.
  - Already in .NET: the fault in `Core.Testing/Messaging/FaultyMessageBus.cs`, for tests only.
  - Missing: the fault in the running Payments app, and the saved query "Events of one correlation id".
  - JVM test: `ObservabilityScenarioTests` (5).
- **e04 Idempotency** (Chloe: `DeliverTwice` on Payments' external `PaymentAuthorized`). The participant publishes `RecordOrderPaymentAuthorization`, an old `PaymentFailed` and a repeated `ShoppingCartCheckedOut`. They double-click **Pay now**, cancel late through the web API, and send a stale `If-Match`.
  - Missing: a way to publish a message by hand. Scalar cannot publish AsyncAPI messages (qa.md, Scalar answer). Also missing: `DeliverTwice` in the running app.
  - JVM test: `IdempotencyScenarioTests` (8).
- **e05 Delivery guarantees**:
  - Dan: `FailOnceAfterHandling` in Payments' store subscription for `PaymentAuthorized`. In .NET that is `MartenEventPublisher`.
  - A broker outage switch: `FailEveryPublish` in every app, for 2 min.
  - Eva: `StockCheckFails` on the warehouse, with a dead letter on `shipments-requests-dlt` or `-dlq` that the participant switches off and publishes again with its headers.
  - Finn: `TooLongTrackingNumbers`, so the order statuses subscription dead-letters his event.

  Already in .NET: the sandbox faults (`net/Shipments/Shipments/Sandbox/SandboxWarehouse.cs:75-79`), the dead-letter topics and queues (`Core.Kafka/Messaging/KafkaMessageBus.cs:351`, `Core.RabbitMQ/Messaging/RabbitMQMessageBus.cs:391-393`), the subscription retry and dead letter (`Core.Marten/Subscriptions/MartenEventPublisher.cs:24-77`), and the "Dead letters" and "Views falling behind" alerts.

  Missing:
  - Finn's case. The .NET order status view is an inline Marten JSON document (`net/Orders/Orders/Config.cs:44`) with no column length, so a long tracking number breaks nothing. Today `SandboxWarehouseTests.cs:134` only checks the length.
  - A subscription lag metric. No .NET code emits one. Check the telemetry work.
  - Publishing by hand.

  JVM test: `DeliveryGuaranteesScenarioTests` (4).
- **e06 Concurrency and consistency** (no customers; the Slow view). Two tabs on one cart lead to a 412 and **Append conflicts**. The participant compares the `ETag`, `If-None-Match` and `If-Match` through the web API, then turns on the slow view. The order status long-polls and answers 503 with `Retry-After`, and the subscription lag shows that one subscription holds back the others.
  - Already in .NET: tasks 1 and 2 (`Core.WebApi/Http/ConditionalRead.cs`, `Core/Projections/LongPolling.cs`).
  - Different: task 3. .NET answers 404, not 503, after the long-poll deadline (`net/README.md`, "Reading what you just wrote"). The views are inline, so there is no slow order statuses subscription to hold back. This needs a decision (questions 1 and 2).
  - JVM test: `ConcurrencyScenarioTests` (13).
- **e07 Ordering** (on RabbitMQ first):
  - Gaby and Ivy: `Delay` on Shipments' `StockReserved`.
  - Hugo: cancels, then pays.
  - Ivy: cancels right after checkout.
  - Igor: `SlowHandling` of `ConfirmPackageSent`, and delivered at once.
  - The participant also reads stream position against global position, with gaps from rolled-back appends every minute.
  - "Two consumers per queue" runs on both brokers.

  Missing: `ConsumersPerQueue` in the .NET Kafka and RabbitMQ buses (nothing in `Core.Kafka` or `Core.RabbitMQ`); the sequence gaps, which in .NET would burn `mt_events_sequence` numbers; and the shopper plays for Hugo, Ivy and Igor.

  Different in .NET: Marten's async daemon waits on a gap until its stale-sequence threshold, so gaps also delay `MartenEventPublisher`. The JVM store does not do this. Task 5's solution needs a .NET paragraph.

  JVM tests: `OrderingScenarioTests` (13) and `OrderingOnRabbitMQScenarioTests` (3).
- **e08 Compensation and deadlines** (Jan and Jo: `RefuseTheFirstCapture`; Kim: nobody decides her package). The participant needs out-of-stock products, a rejected package, the payment timeout, the hold expiry and the payment terms, using the short workshop deadlines. They publish `ExpirePaymentAuthorization` twice. The "Capture failed" and "Money lost" alerts must fire.
  - Already in .NET: the customer fault in `net/Payments/Payments/Sandbox/SandboxPaymentGateway.cs:102-106`, the workers, and the alerts (`net/docker/observability/alerting/ecommerce.yaml`).
  - Missing: the short deadlines as a workshop setting, publishing by hand, and the shopper play "pays again after the capture failed".
  - JVM test: `CompensationScenarioTests` (11).
- **e10 incidents.** Each incident has a ticket only. The participant asks the agent twice, with Grafana MCP alone and then with all four servers.
  - incident-01 (Mia) is e03's fault.
  - incident-02 (Noah) is e04's fault.
  - incident-03 (Olga, too-long tracking numbers, always on) has the same gap as Finn.
  - incident-04 (Pia, `SlowWrite` on order statuses) has the same gap as e06 task 3.
  - incident-05 (Quinn) is `RefuseTheFirstCapture`, which .NET has.
  - incident-06 (Lea): `DatabaseFaults` refuses the commit of `order_status` once. In .NET the trigger would sit on Marten's order-status document table. The view is inline, so a refused commit fails the `RecordOrderPaymentCaptured` append itself, and the queue's retry runs it again. The solution's story ("the subscription retried, the revenue is counted when events are stored", with the counter in `net/Orders/Orders/OrderMetrics.cs:47`) must be checked again for .NET.

  JVM test: `IncidentScenarioTests` (10). Each incident also has its `McpTests` evidence test.
- **e11 Test-driven instrumentation** (scenario `tests`). The participant reads and runs `TheProvidersConfirmationConfirmsTheOrderAndRequestsFulfillmentInThePayNowTrace` (`net/ECommerce.Tests/Purchase/PurchaseTests.cs:277`, which already has `ExpectTrace` and `ExpectCorrelatedTrace`). They run a test that removes `traceparent` and see which check fails. Then they run `ShopTelemetryInBrowserTests`, which another agent is turning on.
  - Missing: `ExpectCausation`, which no .NET test helper has, and the port of `TestDrivenInstrumentationExerciseTests` (3). The README's commands become `dotnet test` with filters, against Grafana from Compose's `otel` profile.

## 3. Choices that .NET has to make

Each choice below gives what other samples in this repo do, then a recommendation.

1. **Spring profile `workshop`.** The repo uses only `appsettings.Development.json` and `appsettings.Production.json`, and the AppHost already passes settings as environment variables (`net/ECommerce.AppHost/Program.cs:63-65`). Recommendation: no new environment name. The AppHost and Compose set `Workshop__Scenario` and the four deadline settings (`Payments__Validity`, `Sandbox__AuthorizationHold`, `Orders__PaymentTerms`, `Workers__Interval`) as environment variables. An ASP.NET environment named `Workshop` would also turn off the Development behaviour.
2. **Four apps instead of one.** Each JVM fault sits in one process. In .NET, each fault belongs to the app that owns its edge:
   - Payments: `RemoveTraceContext`, `DeliverTwice`, `FailOnceAfterHandling` and `RefuseTheFirstCapture`;
   - Shipments: `Delay`, `SlowHandling`, `StockCheckFails` and `TooLongTrackingNumbers`;
   - Orders: the order-status faults;
   - every app: `FailEveryPublish`, two consumers per queue, and the sequence gaps.

   Recommendation: one shared list of scenarios, in a small library that the four apps reference. Each app reads `Workshop:Scenario` and switches on only the faults that sit on its own edges. Each app maps `POST /developer-tools/faults/{id}` for its own faults. The page itself is a Razor view in `Shop.Pages`, served by one app, that reads and switches the others over HTTP. The named login goes next to the existing login in Carts.Api's `ShopController`. This is a real decision; see question 3.
3. **The faults live in a test library.** `Core.Testing/Messaging/MessageFaults.cs`, `FaultyMessageBus.cs`, `Core.Testing/Subscriptions/SubscriptionFaults.cs` and `FaultyMartenEventPublisher.cs` must move, because apps must not reference `Core.Testing`. Recommendation: move them as they are, as the JVM does in `core/*/faults`: the message faults to `Core`, and the subscription faults to `Core.Marten`, because they need Npgsql. `MessageFaultsPlugin` and `SubscriptionFaultsPlugin` stay in `Core.Testing`. The waits already use `TimeProvider`, so `TimeProvider.System` works in the running apps.
4. **Springwolf's Publish.** Scalar does not publish AsyncAPI messages (qa.md, Q on Scalar). Recommendation: port `InMemoryPublishingController` as one endpoint per app, for example `POST /messages/{channel}`, that takes the message type, the payload and the three id headers, and publishes through `IMessageBus`. The endpoint goes in the app's OpenAPI document, so Scalar's API client sends it. The other option is the broker UIs (Kafbat "Produce", RabbitMQ "Publish message"). They skip the app's envelope, and the JVM keeps Kafbat read-only for the agent. See question 4.
5. **Views are inline in .NET, async subscriptions in the JVM.** This decides e05 task 4, e06 task 3 and incidents 03, 04 and 06, and the "one thread holds back every subscription" story. Oskar's direction is to converge. Repo idiom: inline projections for views read right after a write (memory "idiomatic-from-repo-samples"). Options:
   - (a) make `OrderStatusProjection` async in .NET for every run, so the JVM cases happen as written;
   - (b) keep it inline and give the exercises .NET symptoms: a slow `ShoppingCartCheckedOut` handler in Orders for the slow view, and a tracking number the order refuses for Finn and Olga;
   - (c) drop those tasks in .NET.

   See questions 1 and 2.
6. **Database layout.** The AppHost creates four databases (`net/ECommerce.AppHost/Program.cs:11-18`). Compose and every `appsettings.json` use one `postgres` database with a schema per module. pgweb's "Events of one purchase" query and the single Postgres MCP connection need one database. Recommendation: use one database in the AppHost too. See question 5.
7. **The shopper.** Recommendation: a console project `net/ECommerce.Shopper`, copied from `Shopper.java`, `Visit.java` and `ShopClient.java` with `HttpClient`, reading `Shop__Url` and `Workshop__Scenario`. It gets its own image. A second entry point in an app has no idiom in this repo.
8. **Images for Compose.** No ECommerce app has an image yet. Repo idiom: a multi-stage `Dockerfile` with a `project_name` argument (`Sample/Helpdesk.Wolverine/Helpdesk.Api/Dockerfile`, used from `Sample/Helpdesk/Helpdesk.Api/docker-compose.yml:17-21`). Recommendation: one `net/Dockerfile` with that argument, built from the repo root, because the apps reference `Core.*`. EventCatalog reuses `net/ECommerce.AppHost/Containers/EventCatalog/Dockerfile`. Whether CI publishes the images to ghcr, as the JVM does, is question 6.
9. **MCP servers.** The JVM ships no MCP server code. It runs off-the-shelf containers, so .NET needs no MCP library in the apps. The same containers and `agent-role.sql` work under Compose and under Aspire. For the ported `McpTests`, the client is the official C# SDK, `ModelContextProtocol` (checked in Context7): `HttpClientTransport` with `HttpTransportMode.StreamableHttp` or `Sse`, then `McpClient.CreateAsync`, `ListToolsAsync` and `CallAsync`. Aspire has its own MCP server (`aspire agent mcp`, checked in Context7), but it can also run resource commands, so it is not read-only. It reads the Aspire dashboard, not Grafana. Recommendation: do not use it as a workshop server. See question 7.
10. **Browser tools under Aspire** (checked in Context7):
    - Aspire has `postgres.WithPgWeb()` and `kafka.WithKafkaUI()`. The workshop needs pgweb with `--readonly` and `--queries-dir`, and Kafbat with `KAFKA_CLUSTERS_0_READONLY` and `MCP_ENABLED`. Recommendation: `AddContainer` with the JVM's images and settings, as the AppHost already does for Grafana (`Program.cs:30-45`). Use `WithPgWeb` only if it accepts the extra arguments.
    - The kit's documents and the agent config files name fixed ports (8080, 8081, 8090, 3000, 3001, 8091 to 8095). So the workshop resources in the AppHost need fixed host ports, and the gateway needs port 8080.
11. **Scenario under Aspire.** The AppHost already has an `AddParameter("messaging-bus", "kafka")` idiom (`Program.cs:28`). Recommendation: an `AddParameter("workshop-scenario")` with an empty default. It is set with `--Parameters:workshop-scenario=observability` or `Parameters__workshop-scenario` (Context7), and passed to the apps and the shopper.
12. **Names in the documents.** The exercise texts name JVM things: `messages`, `processor_checkpoints`, `subscription_dead_letters`, `order_status`, Java class names in `message_type`, the subscription names `order-statuses` and `payments-external`, Springwolf, Swagger and Gradle. Each README and SOLUTION must be copied with the .NET names, taken from the running .NET apps: Marten's tables and dead letters (`MartenEventPublisher.cs:75`), the span names, the header names and the subscription name `MartenEventPublisher`. Nothing else changes.

## 4. How each piece runs

- **Apps and gateway.**
  - Aspire: already there, plus the workshop environment variables and a fixed gateway port.
  - Compose: one image per app from the shared Dockerfile, services in a `workshop` profile, environment as in `jvm/docker-compose.yml:266-277`, adjusted to `ConnectionStrings__*`, `Messaging__Bus` and `Grafana__OtlpEndpoint`.
- **Shopper.**
  - Aspire: `AddProject<ECommerce_Shopper>` with a reference to the gateway, `WaitFor(gateway)`, and the scenario parameter.
  - Compose: its own image, `restart: unless-stopped`, `Shop__Url=http://gateway:8080`.
- **Postgres, Kafka, RabbitMQ, Grafana, EventCatalog.**
  - Aspire: already there.
  - Compose: `net/docker/docker-compose.yml` has Postgres, Kafka and Grafana. It lacks RabbitMQ and EventCatalog, and its Kafka leaves auto-create on (lines 59-76), while the AppHost turns it off (`Program.cs:23`).
- **pgweb with the saved queries.**
  - Aspire: `AddContainer` with a bind mount of `net/docker/pgweb/queries`.
  - Compose: the JVM service with the same mount.
- **Kafbat UI.**
  - Aspire: `AddContainer`, read-only, MCP on, port 8090.
  - Compose: the JVM service. The provectus `kafka_topics_ui` in the `kafka-ui` profile (lines 97-109) stays for the sample.
- **MCP servers and bridges.**
  - Aspire: four `AddContainer` resources, `postgres-agent-role` as a run-once container that the Postgres MCP waits for, and two supergateway bridges, all with fixed ports.
  - Compose: copy `jvm/docker-compose.yml:179-255`.
- **Agent configs and instructions.** These are files in `net/`: `.mcp.json`, `.codex/config.toml`, `opencode.json`, `AGENTS.md` plus `CLAUDE.md`, and `.claude/settings.json` with the read denials. They apply when the agent is opened in `Sample/ECommerce`. The repo's root `AGENTS.md` and `opencode.json` stay for development.
- **Resetting the data.**
  - Aspire: the Postgres data volume (`Program.cs:9`) survives restarts. The kit says how to remove it.
  - Compose: `down -v`, as the JVM kit says.
- **Switching the scenario.** Under both, the participant stops, sets the scenario and starts again, as in the JVM.

## 5. Steps

Rules for every step: copy what the JVM does, adjusted only to local conventions. Add nothing that the step does not name. Stop and report instead of inventing. See the red test first. The full CI-equivalent run passes at the end of each step.

1. **Scenarios and fault switches in the running apps.**
   - Move the fault classes out of `Core.Testing` (choice 3).
   - Port `Scenario`, `Scenarios`, `WorkshopScenario`, `FaultTimings`, `DatabaseFaults` and `SequenceGaps`.
   - Add `ConsumersPerQueue` to both buses.
   - Add the per-app fault endpoints, the Developer tools page with the slow view and two consumers per queue, and the named customer login.

   Proof: port `ScenarioTests` (8) and `DeveloperToolsTests` (21). The moved `MessageFaultsTests`, `BrokerMessageFaultsTests` and the purchase tests with subscription faults still pass.
2. **Shopper.** The console project (choice 7). Proof: port `ShopperTests` (10), against `ECommerceApps` through the gateway.
3. **Exercise scenarios.** Port one test class per exercise and the publishing endpoint (choice 4), with the answers to questions 1 and 2 applied to the order-status cases. Proof: the Tools, Integration, Observability, Idempotency, DeliveryGuarantees, Concurrency, Ordering, OrderingOnRabbitMQ, Compensation, Incident and TestDrivenInstrumentationExercise tests (82 in total), plus `ExpectCausation` in `ECommerce.Tests`.
4. **Running it under Aspire and Compose.** The Dockerfile, the Compose `workshop` profile, the AppHost workshop resources, the pgweb queries, the MCP servers, the agent configs and `AGENTS.md`. Proof:
   - port `WorkshopComposeTests` (15), each run in its own Compose project on free ports;
   - replace `WorkshopGradleTests` (3) with the same checks on `Aspire.Hosting.Testing`;
   - port the server and config parts of `McpTests` (`eachClientsConfigConnectsEveryServer`, the bridge test and `aWriteThroughAnyShippedServerIsRefused`).
5. **The kit's documents.** Copy `workshop/` into `net/workshop/` with the .NET names (choice 12). Update `net/README.md` 702-708, which today says the setup is not ported, and `net/HOWTO.md`. Proof: port `WorkshopDocsTests` (12) and the per-exercise and per-incident `McpTests` (35), against the apps running each scenario.

Whether `.agents/check-exercise` is ported is question 8.

## 6. Questions for Oskar

1. The .NET order status view is inline, so the slow view (exercise 6 task 3, incident 04) and the stuck order statuses (exercise 5 task 4, incident 03) do not happen as in the JVM: should .NET make `OrderStatusProjection` async, give those tasks .NET symptoms, or drop them?
2. The .NET order status answers 404 after the long-poll deadline, while the JVM answers 503 with `Retry-After`: should the .NET answer change to match the JVM for exercise 6 and incident 04?
3. Is it fine that each app switches only the faults on its own edges, with one Developer tools page that calls the other apps over HTTP, instead of one app owning all the faults?
4. For exercises 4, 5 and 8, which replace Springwolf's Publish, is one publishing endpoint per app, documented in OpenAPI so that Scalar can send it, the way you want it?
5. Can the AppHost use one Postgres database with a schema per module, as Compose and appsettings do, so that pgweb's queries and one Postgres MCP server see a whole purchase?
6. Should CI publish the .NET workshop images to ghcr, as the JVM does, so that participants do not build them on first start?
7. Should the Aspire MCP server (`aspire agent mcp`) be offered as a fifth server, given that it can also run resource commands and so is not read-only?
8. Should the trainer's `.agents/check-exercise` tool, which asks the agents each exercise's questions against a running workshop, be ported too, or does it stay JVM-only?
9. Should the .NET kit keep the JVM's fixed ports (shop 8080, pgweb 8081, Kafbat 8090, Grafana 3000, EventCatalog 3001, MCP 8091 to 8095) under Aspire as well, so that one set of documents and agent configs serves both ways of starting?
10. Should the .NET workshop's exercise texts and solutions be a copy that lives in `Sample/ECommerce/workshop/`, or should one kit serve both platforms, with .NET notes added in the JVM repo?
