# Findings: OpenAPI and AsyncAPI generation for the .NET e-commerce port

To check the claims, a throwaway net10.0 app was built with Microsoft.AspNetCore.OpenApi 10.0.15, Microsoft.Extensions.ApiDescription.Server 10.0.15 and Bielu.AspNetCore.AsyncApi 3.4.0. "Spike" below means that app. Anything taken only from docs is marked unverified.

## Summary

- **OpenAPI:** Microsoft.AspNetCore.OpenApi covers what we need. Version 10.0.14 is already pinned in `Directory.Packages.props`.
  - It emits OpenAPI 3.1 by default on .NET 10. The spike wrote `"openapi": "3.1.1"`, not `3.1.0`.
  - It serves one named document per `AddOpenApi("name")` call; `ShouldInclude` picks the endpoints.
  - With ApiDescription.Server, `dotnet build` writes the documents to disk. The spike confirmed all three points.
- **AsyncAPI:** the closest thing to Springwolf in .NET is Bielu.AspNetCore.AsyncApi 3.4.0 (2026-11-29, net10/net11, MIT).
  - Repo: https://github.com/bielu/Bielu.AspNetCore.ApiDescriptions; docs: https://apidescriptions.bielu.pl
  - It gives attributes, AsyncAPI 3.1.0, named documents, build-time output through the same ApiDescription.Server pipeline, a Scalar UI, and publish-from-UI for Kafka.
  - The risk is its age: the repo was created 2026-01-30, has 9 stars and one main maintainer (924 commits), and shipped three major versions in ten months.
- **No .NET tool scans our own bus handlers the way Springwolf scans listeners.** The JVM sample needed nine custom Springwolf extensions for that anyway.
- **The JVM sample doesn't diff whole documents.** `ECommerceDocumentationTests` asserts structure only, and porting those assertions is the most direct proof of "same shape".

## How the JVM sample generates its documents

- **Libraries** (`build.gradle`): springdoc-openapi-starter-webmvc-ui 3.2.0, springwolf-core 2.9.0 and springwolf-ui 2.9.0. There is no Springwolf Kafka or AMQP plugin.
- **Generation:** the springdoc Gradle plugin 2.1.0 boots the app on port 18086 with the `in-memory` profile. It downloads `/v3/api-docs/{shopping_carts,orders}` and `/springwolf/docs/{shopping_carts,orders,payments,shipments}` into `eventcatalog/specs`. EventCatalog then reads them with generator-asyncapi 7.1.2 and generator-openapi 9.1.2.
- **Configuration** (`application.properties`):
  - Springwolf declares three servers: in-memory (protocol `in-memory`), kafka (`kafka`) and rabbitmq (`amqp`).
  - It has four groups, each with a description.
  - springdoc has two groups, selected by `paths-to-match`.
- **Custom code** (`ECommerceDocumentationConfig` plus `core/documentation`):
  - `MessageBusClassScanner` adds the bus subscribers, which are not Spring listeners.
  - `ModuleOperations` marks each operation with `x-module`, and `ModuleGroupingService` keeps one module's operations per group.
  - `InMemoryBindings` adds an `x-in-memory` binding to every operation and message.
  - `InMemoryPublishingController` publishes from the UI and copies the correlation, causation and customer headers.
  - `NestedRecordPayloadCreator` resolves nested record names when publishing.
  - `EventCatalogMessageTypes` adds `x-eventcatalog-message-type`.
  - `MessageDescriptions` copies a record's description to its message.
  - `QueueBindingDescriptions` writes channel descriptions such as "Bound to `x` with `pattern`".
- **OpenAPI annotations:** `@Operation`, `@ApiResponse` and `@Header` on the controllers, plus a `GlobalOperationCustomizer` that adds `x-eventcatalog-message-type` (query for GET, otherwise command).
- **Several operations per method:** `OrderSaga.onOrderPlaced` has two `@AsyncPublisher` annotations, and `onShoppingCartCheckedOut` has a listener and a publisher on different channels.
- **Target document details:**
  - Messages and schemas are keyed by the Java canonical name; message `title` is the simple name.
  - Payloads are wrapped with `schemaFormat`, and headers point to `HeadersNotDocumented`.
  - Operation ids follow `<channel>_<action>_<javaMethod>`.
  - Schemas have `title`s and generated `examples`, and the document has `x-generator: springwolf`.
  - None of the six files contains a `__TypeId__` header.

## The .NET repository today

- **Packages:** Swashbuckle.AspNetCore 10.3.1, used in `Core.WebApi` and in all four ECommerce APIs (`AddSwaggerGen`, one `v1` document). Microsoft.AspNetCore.OpenApi is used only by ProjectManagement.Api. Verify.XunitV3 33.4.0 is used only by EventsVersioning.Tests. There is no AsyncAPI package and no RabbitMQ package.
- **Messaging:** `Core.Kafka`. The producer sends everything to one configured topic, keyed by the event type's short name. Inside a service, events go through the in-process `Core` event bus. The AppHost starts Postgres and Kafka.
- **Consequence:** the `in-memory` and `rabbitmq` servers in the target documents would only be declarations in .NET until the port adds those buses.

## 1. OpenAPI with Microsoft.AspNetCore.OpenApi on .NET 10

Sources: https://github.com/dotnet/aspnetcore.docs/blob/main/aspnetcore/fundamentals/openapi/aspnetcore-openapi.md and `using-openapi-documents.md` (via Context7).

**What the docs say and the spike confirmed:**

- **Version:** 3.1 is the default on .NET 10 and 3.2 on .NET 11. `OpenApiOptions.OpenApiVersion` changes it, or `--openapi-version` at build time.
- **Build-time output:** set `OpenApiGenerateDocumentsOnBuild` and `OpenApiDocumentsDirectory`, and optionally `--document-name`.
- **Versions:** the latest 10.0.x of both packages is 10.0.15; 11.0.0 came out 2026-11-10.
- **Startup risk (unverified):** the build-time tool starts the app's host. Marten, Npgsql or Kafka registrations may try to connect at that point. A test that reads `/openapi/{name}.json` through WebApplicationFactory avoids the question, and it mirrors the JVM approach of booting the app and downloading the URL.
- **No UI:** keep Swagger UI (the JVM test checks `/swagger-ui/index.html`) or use Scalar. Swashbuckle 10.x can also emit 3.1 (its README).

**Shape gaps against springdoc, seen in the spike:**

- **Number types:** numbers come out as `["integer","string"]` with a `pattern`. Fixed by `ConfigureHttpJsonOptions(o => o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict)`; the MVC `AddJsonOptions` setting alone didn't change it.
- **Content types:** controllers list text/plain, application/json and text/json; `[Produces("application/json")]` fixes that. springdoc writes `*/*` with `{type: object}` for responses without a body, which would need a transformer.
- **Error bodies:** `[ApiController]` adds ProblemDetails content and schema to error responses. The target has none.
- **`required` arrays:** .NET emits them for non-nullable record properties. The target has none.
- **`If-Match`:** a non-nullable `[FromHeader] string` was not marked required; `[Required]` fixed it. The target uses schema `["string","null"]` with `required: true`.
- **Response headers:** no attribute was found for `ETag`, `Location` or `Retry-After`. An operation transformer worked. springdoc also adds `"style": "simple"`.
- **Worked directly:**
  - `[EndpointName("Cart")]` gives operationId `Cart`.
  - `[Tags(...)]` works; tag descriptions need a document transformer.
  - `x-eventcatalog-message-type` works through an operation transformer with `JsonNodeExtension`.
  - Nested `Cart.Line` became schema `Line`, as in the target.
- **Servers:** absent from the build-time file; at runtime it is the request URL. springdoc writes `localhost:18086` with "Generated server url".

## 2. AsyncAPI libraries for .NET

**Bielu.AspNetCore.AsyncApi 3.4.0**

- **Spec version:** AsyncAPI 3.1.0 by default, 2.6.0 optional. Built on ByteBard.AsyncAPI.NET.
- **Attributes:** `[AsyncApi("doc")]`, `[Channel]`, `[SendOperation]`, `[ReceiveOperation]`, `[Message]` and `[MessageExample]`, plus XML doc comments.
  - `Channel` and `Operation` are not AllowMultiple, so one method gets one channel and one operation.
  - JVM methods with several operations need extra declaration methods or a fluent registration.
- **Documents:** named documents worked; the spike served `/asyncapi/payments.json`. The docs page says `/asyncapi/payments/asyncapi.json`, which returned 404.
- **Build-time output:** works next to `AddOpenApi()` if `AddOpenApi()` is called first. `dotnet build` wrote the AsyncAPI file in the spike. There is also a `dotnet asyncapi` CLI with generate, merge, validate and diff.
- **UI and publishing:**
  - The UI is Scalar. The broker console (`Scalar.Broker` and `Scalar.Broker.Kafka`) publishes to and tails Kafka through a server-side bridge with `POST {path}/publish`.
  - Only a Kafka driver ships; AMQP and MQTT are "planned".
  - An in-memory driver is possible through the `IBrokerBridge` interface. Unverified: whether the console accepts a channel whose protocol is `in-memory`.
- **Bindings:** Kafka, AMQP and others. A Wolverine integration package exists.
- **Gaps seen in the spike:**
  - Schema and message keys are camel-cased: `authorizePayment`, and still `paymentCommand.AuthorizePayment` with a custom `CreateSchemaReferenceId`. `[Message(Name=...)]` keeps the case for the message but not for the schema key.
  - Default operation ids are `Class_Method_Receive`; the `OperationId` property overrides them.
  - Channels get `"description": ""`, and the document gets `"id": "urn:payments"`.
  - There are no headers, no `schemaFormat` wrapper and no examples.
  - `WithDefaultContentType` didn't appear in the output. The library reads that option nowhere outside `AsyncApiOptions.cs`, so it looks like a bug.
  - All of these can be fixed with an `IAsyncApiDocumentTransformer`.

**Other candidates, none better than Bielu:**

- **Saunter** 0.13.0 (2024-01-16, net6.0, AsyncAPI 2.x): since then only Dependabot commits (last 2026-06-22). Not a candidate.
- **Neuroglia.AsyncApi**, now asyncapi/net-sdk, 3.0.6 (2025-04-08; last commit 2026-09-11):
  - Supports AsyncAPI 3.0.0, not 3.1.
  - Has code-first generation, ASP.NET Core middleware, a Razor UI, and a client with Kafka and AMQP bindings.
  - Unverified: publishing from its UI, build-time output, and several documents per app.
- **LEGO AsyncAPI.NET** (5.2.4, 6.0.0-beta from 2026-08-31) and **ByteBard.AsyncAPI.NET** (4.0.0, 2026-10-30; continued by the original author): object models only, no generation from code.
- **Framework packages:** Paramore.Brighter.AsyncAPI 10.8.2 (AsyncAPI 3.0) and SlimMessageBus.Host.AsyncApi 3.6.1 (Saunter-based, so 2.x). ConcordIO.AsyncApi.Server 0.8.7 for MassTransit is unverified.
- **Wolverine and MassTransit:** no first-party AsyncAPI support was found (search only).

## 3. Springwolf features and .NET coverage

Springwolf's latest release is 3.0.0 (2026-11-27); the JVM sample uses 2.9.0. Sources: https://www.springwolf.dev/docs/introduction and /docs/configuration.

- **Scanning listeners and publishers:** Springwolf scans `@AsyncListener`, `@AsyncPublisher`, `@KafkaListener`, `@RabbitListener`, JMS, SQS and STOMP. Bielu and Neuroglia read attributes only. Neither scans our handlers without custom code, which the JVM sample also needed.
- **Repeatable annotations:** Springwolf allows several operations per method; Bielu allows one.
- **Groups:** Springwolf filters groups by channel, message or action. Bielu has one document per `[AsyncApi("name")]` set plus transformers. With four separate APIs, each serves a single document, so this is simpler than in the JVM.
- **Endpoint and UI:** Springwolf serves `/springwolf/docs/{group}` and `asyncapi-ui.html`. Bielu serves `/asyncapi/{name}.json` with Scalar.
- **Publish from UI:** Springwolf has it per plugin (`springwolf.plugin.<kafka|amqp|jms|sns|sqs>.publishing.enabled`, off by default). Bielu has Kafka only. The JVM in-memory publishing with header mapping would need our own bridge or a plain endpoint.
- **Servers and bindings:** Bielu has both. The custom `in-memory` server protocol worked in the spike; `x-` binding keys probably need a transformer (unverified).
- **Headers:** Bielu supports `[Message(HeadersType=...)]`. The `HeadersNotDocumented` placeholder needs a transformer.
- **Examples:** Bielu adds examples only when declared.
- **Build-time export:** Springwolf has none; the JVM sample uses the springdoc Gradle plugin for it. Bielu writes on `dotnet build`.

## 4. Verifying that the shapes match

- **First, port the JVM structural assertions** to xUnit tests over `/openapi/{name}.json` and `/asyncapi/{name}.json`:
  - Channels mapped to message titles, actions per channel, operation ids, and one message per operation.
  - The `x-in-memory` binding, the three server protocols, non-empty descriptions, `asyncapi == 3.1.0`, `x-eventcatalog-message-type`, and channel binding descriptions.
  - For OpenAPI: paths per document, operation ids, tags and tag descriptions, and 202 instead of 200 for checkout, cancel and retry.
  - Headers `ETag`, `Location` and `Retry-After`, responses 304, 412 and 428, and `If-Match` required.
- **Then one normalized comparison per document against the JVM file:**
  - Map keys to titles or simple names.
  - Drop descriptions, examples, `x-generator`, server URLs, schema titles and `style`.
  - Sort, then compare the trees with Shouldly, or as Verify snapshots of the normalized output.
- **Verify** (repo pins 33.4.0; latest 33.8.0) is good for catching later drift. A raw snapshot of the .NET file proves nothing about the JVM shape.
- **Diff tools:**
  - oasdiff v1.41.0 (2026-11-25) has diff, breaking and changelog for OpenAPI.
  - @asyncapi/diff 0.6.1 and the AsyncAPI CLI 6.3.1 cover AsyncAPI; v3 support in @asyncapi/diff is unverified.
  - Bielu's CLI has a diff command.
  - All of them report noise for every renamed key, so they suit a CI report better than a pass/fail test.
- **Differences we can't avoid, or would choose to keep:**
  - Java canonical names as message and schema keys; titles can match exactly.
  - camelCase Java method names in operation ids, unless we set the ids explicitly.
  - `3.1.0` against `3.1.1`, `x-generator`, and springdoc's servers entry.
  - Springwolf's `schemaFormat` wrapper, `HeadersNotDocumented`, generated examples, and Java-style titles (`Id`, `List`, `X[]`).
  - .NET's `required` arrays and ProblemDetails, unless we strip them.
  - Exact output for `decimal` against Java `double` (unverified).
  - `__TypeId__` is not an issue: it appears in none of the JVM files.

## 5. Recommendation

- **OpenAPI:** move the four APIs from Swashbuckle generation to Microsoft.AspNetCore.OpenApi.
  - One named document per API: `shopping_carts` in Carts.Api, `orders` in Orders.Api.
  - Transformers for tag descriptions, response headers and `x-eventcatalog-message-type`.
  - Strict number handling and `[Produces("application/json")]`.
  - Keep Swagger UI or switch to Scalar.
  - Write the files from a WebApplicationFactory test, or with ApiDescription.Server on build if the hosts start without Postgres and Kafka.
- **AsyncAPI:** use Bielu.AspNetCore.AsyncApi, pinned, with one document transformer per API for the JVM conventions:
  - operation ids, message names and titles, and `defaultContentType`;
  - `x-in-memory` bindings, `x-eventcatalog-message-type` and the headers placeholder;
  - channel binding descriptions.

  Put attributes on the handlers, and add small declaration methods where one JVM method has several operations.
- **Tradeoffs:**
  - **Maturity:** Bielu is young and fast-moving, so expect upgrade work. The fallback is hand-building the document on ByteBard.AsyncAPI.NET, which loses the UI, the broker console and build-time output.
  - **Duplication:** attributes restate what the code already knows. Generating from our own handler registrations is closer to Springwolf but is custom code to maintain.
  - **Publish from UI:** Kafka only; in-memory publishing needs our own code.

## Open questions

1. Should Payments.Api and Shipments.Api serve an OpenAPI document? The JVM target has OpenAPI only for shopping_carts and orders.
2. Does "same shape" allow .NET names for message and schema keys, as long as titles, channels, actions and fields match? Or must the keys copy the Java names?
3. Should the documents list the `in-memory` and `rabbitmq` servers even though .NET has only Kafka today? Is adding those buses in scope?
4. Is publishing from the UI part of the first milestone, and on which bus: Kafka (available in Bielu) or in-memory (custom)?
5. Is a library this young acceptable in a teaching sample, or should the AsyncAPI side be hand-built on ByteBard?
6. Should error responses keep ProblemDetails, which is idiomatic .NET, or match springdoc's empty bodies?
7. Where should the generated files go: committed next to each API, or into an `eventcatalog/specs` folder like the JVM sample?
