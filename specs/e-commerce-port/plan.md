# Plan: E-commerce port, step 1: the same API contracts as the JVM sample

Revision: 10. Built from spec r11.

Spec: `spec.md`. Q&A: `qa.md`.

## Terms

- **JVM sample**: `EventSourcing.JVM/samples/e-commerce`, the sample being ported.
- **JVM documents**: the six generated documents in the JVM `eventcatalog/specs`: `openapi-shopping_carts.json`, `openapi-orders.json`, `asyncapi-shopping_carts.json`, `asyncapi-orders.json`, `asyncapi-payments.json`, `asyncapi-shipments.json`. After step 2 their copies live in `Sample/ECommerce/eventcatalog/specs` and are the reference for the comparison.
- **Module**: one of Carts (JVM `shopping_carts`), Orders, Payments, Shipments. Each has a module project (`Sample/ECommerce/<Module>/<Module>`), an API project (`<Module>.Api`) and test projects (`<Module>.Api.Tests`, `<Module>.Tests`).
- **Contract**: what a module shows to the outside: its HTTP endpoints (OpenAPI) and its channels, operations and messages (AsyncAPI).
- **Stub endpoint**: a JVM endpoint mapped with its JVM route, method, parameters and request body, which answers `501 Not Implemented` with a ProblemDetails body. 501 is not in the documents.
- **Stub handler**: one C# method per JVM AsyncAPI operation, carrying the Bielu attributes for its channel and operation, which throws `NotImplementedException`. No bus calls it.
- **Generated documents**: OpenAPI at `/openapi/{name}.json` (Microsoft.AspNetCore.OpenApi, Carts.Api and Orders.Api only) and AsyncAPI at `/asyncapi/{name}.json` (Bielu.AspNetCore.AsyncApi 3.4.0, all four APIs), produced at runtime.
- **Scalar**: the UI at `/scalar/` in every API (Scalar.AspNetCore 3.4.1), listing the API's documents. The page embeds its configuration; its `sources` list holds each document's URL relative to the app root, for example `{"url":"asyncapi/payments.json"}`.
- **Comparison helper**: test code in `ECommerce.Tests` that normalizes a generated document and a JVM document by the rules in the spec's Implementation Decisions ("Normalization rules for the structural comparison") and reports the path to the first differing node.
- **Ported test**: one .NET Ogooreck test per JVM test, with the JVM test's Given / When / Then scenario and its method name in PascalCase. A ported test that fails against the stubs gets xUnit's `Skip` with a reason that starts with `Not implemented`. No bus and no `PublishingWith` callback is wired, so a test that sends a message with `Publish(...)` fails on setup and is skipped; do not wire one to make it run.
- **Module documentation tests**: after step 1, each JVM module has a `<Module>DocumentationTests` class in its test package with the documentation tests about its own documents (Q17). The .NET port mirrors it: each module's documentation tests go into that module's `<Module>.Api.Tests`, next to its other tests. Only the app-level JVM documentation tests that stay in `ECommerceDocumentationTests` go into `ECommerce.Tests`. The JVM classes as step 1 leaves them decide the .NET test names and which assertion sits in which test; the names in the steps below are a guide. Each `<Module>.Api.Tests` ports the JVM document-reading helpers (`channelsOf`, `operationIdsOf` and the like) it uses, as its own copy (Q19).
- **ECommerce.Tests**: the new test project `Sample/ECommerce/ECommerce.Tests`. It holds the comparison helper and the structural comparison tests (Q14), the ported app-level `ECommerceDocumentationTests` and the ported `PurchaseTests`. Each API it references gets an extern alias (`carts`, `orders`, `payments`, `shipments`), because every API declares a global `public partial class Program`.

## Rules every step keeps

These are spec groups 4 and 5. Each step lists them for the projects and tests it changes.

- 4.1. GIVEN the existing tests in `Carts.Api.Tests`, `Carts.Tests`, `Orders.Api.Tests`, `Orders.Tests`, `Payments.Api.Tests`, `Payments.Tests`, `Shipments.Api.Tests` and `Shipments.Tests` WHEN they run after this change THEN they all pass without changes to their scenarios. (Protects existing behaviour.)
- 5.1. GIVEN all ported tests WHEN the CI-equivalent run executes them THEN none fails, AND every ported test that would fail against the stubs is skipped with a reason that starts with `Not implemented`.
- 5.2. GIVEN a ported test that passes against the stubs WHEN the CI-equivalent run executes it THEN it runs and is not skipped.
- 5.3. GIVEN the ported documentation tests that check the generated documents (groups 7, 9, 11, 12, 14, 15 and 17) WHEN they run THEN they run and pass, not skipped, except the ones criterion 17.5 and 17.6 name, and the port of the JVM test that checks the real error body of a cart endpoint (it calls a stub endpoint, so it is skipped as `Not implemented` until the endpoint is implemented, Q19).

Every step: write the failing test first, follow `.agents/skills/ogooreck-tests/SKILL.md` for each Ogooreck test, run tests through `ogooreck_test_run`, and end with the CI-equivalent run from `AGENTS.md` (the root solution in Release with the CI filter, then `Marten.Integration.Tests`). Run `dotnet format` on the changed projects. Change no existing scenario in the existing test projects.

Steps 3 and 4 are copy work. Copy the JVM contracts (routes, parameters, request and response shapes, channels, operations, messages) and the JVM tests as they are, and adjust them only to the local conventions: C# records, minimal API endpoints, Bielu attributes, Ogooreck tests and the existing fixtures of each test project. Add only the code this plan names. Do not implement any stub, wire any bus, design new abstractions or infrastructure, or refactor existing code. If something cannot be copied as it is, stop and report it instead of inventing a solution.

Q21 drops the JVM documentation tests that only repeated the framework or its config, so these criteria are not tested in the JVM or in .NET, and any temporary .NET check for them is removed: 7.1 (AsyncAPI 3.1.0); 7.5, 9.3, 12.4 and 15.5 (server protocols); 7.7, 9.5, 12.6 and 15.7 (one message per operation; orders keeps the handler-name check); the `info.title` and `info.version` part of 11.3; and 17.4 (the UI pages are served). 2.3 and 2.4 count those deletions as allowed. The runtime error-body test checks content type, `title`, `status`, `detail` and that no field is `null`; it does not check `type`, because Spring leaves it out and ASP.NET Core writes it.

Q22 drops the per-field tests of the generated documents, in the JVM and in .NET: the API has to match OpenAPI, AsyncAPI and their contracts, and the six comparison criteria (7.14, 9.12, 11.14, 12.10, 14.12, 15.11) check each whole document, message and response schemas included, against the JVM copy. So these criteria are not tested: 7.1 to 7.9, 7.15, 9.1, 9.2, 9.4, 9.6, 9.7, 9.13, 11.1, 11.3 to 11.11, 11.15, 12.1 to 12.3, 12.5, 12.7, 12.8, 12.11, 14.1, 14.3 to 14.9, 14.13, 15.1 to 15.4, 15.6, 15.8, 15.9 and 15.12. For 7.15, 9.13 and 15.12 only the tests that read the generated documents are dropped. Oskar's follow-up drops the JVM catalog tests too (`theCatalogUbiquitousLanguageNamesCapture`, `theCatalogShowsThatTheShipmentsTeamOwnsTheShipmentsService`, `theCatalogShowsThatOrdersReceivesPaymentFailed`), because the CI drift check covers the generated EventCatalog pages. The JVM tests of the custom documentation code are deleted for the same reason: the drift check covers all generated output. The four JVM publishing tests in `ECommerceDocumentationTests` stay in the JVM, because they check runtime behaviour, but publishing from the UI is out of scope for .NET, so they are not ported. So step 4 has no app-level documentation part: 17.1 to 17.6 are not tested, and 5.3 covers only the skipped cart runtime error-body test. 2.3 and 2.4 count the JVM deletions as allowed. The .NET `Documentation/` test folders of the four API test projects are deleted, and with them the .NET-only extras that lived there: 7.10, 7.11, 7.13, 9.8, 9.9, 9.11, 11.2, 11.13, 14.2 and 14.11 (no OpenAPI document, no Swagger document, no Swagger UI at `/`). The Scalar document-list extras 7.12, 9.10, 11.12, 12.9, 14.10 and 15.10 were removed earlier under Q21, as part of 17.4 (the UI pages are served). The skipped cart runtime error-body test stays, in `Carts.Api.Tests/ShoppingCarts/Opening/OpenShoppingCartTests.cs`. Step 4 has no .NET module documentation tests to follow; it follows the ECommerce.Tests fixtures and comparison tests. Both generators leave `type` out of string enums while the JVM documents have `"type": "string"`, so the shared conventions in `ECommerce.ServiceDefaults` add it: a schema transformer for OpenAPI and a pass over `components.schemas` in the AsyncAPI serialized transformer.

---

## Step 1. Document ProblemDetails on the JVM error responses and move the JVM documentation tests into the module tests

```text
Use the `implement-step` skill.

What to build
In the JVM sample, a developer reading the generated OpenAPI documents sees that every error response they already list has a ProblemDetails body (`application/problem+json`), the same body the app returns at runtime. The regenerated documents and EventCatalog pages are committed, and the JVM CI drift check passes.

This step is done in the EventSourcing.JVM repository (`samples/e-commerce`), following that repository's own AGENTS.md and rules, not in EventSourcing.NetCore.

A developer of a JVM module finds the tests of its OpenAPI and AsyncAPI documents in that module's test package, next to its API tests, instead of in one app-wide class. Only tests about the whole app stay app-wide. No assertion is added, dropped or weakened.

This step is done in the EventSourcing.JVM repository (`samples/e-commerce`), following that repository's own AGENTS.md and rules.

Context
ProblemDetails part (Document ProblemDetails on the JVM error responses):
- `src/main/java/io/eventdriven/ecommerce/ApiExceptionHandler.java` already returns Spring `ProblemDetail` for 400, 404, 409, 412, 428 and 503.
- springdoc builds the documents: see `src/main/java/io/eventdriven/ecommerce/ECommerceApplicationConfig.java`, `src/main/java/io/eventdriven/core/documentation/ModuleOperations.java`, and the `@ApiResponse` annotations in `shoppingcarts/ShoppingCartsController.java` and `orders/OrdersController.java`.
- The documents are written to `eventcatalog/specs` by the Gradle task configured in `build.gradle` (output dir `eventcatalog/specs`), and `./gradlew eventCatalogGenerate` regenerates `eventcatalog/domains` from them. The CI workflow `.github/workflows/samples_e-commerce.yml` checks that the committed files match freshly generated output.
- What changes: every error response that the JVM OpenAPI documents already list (400, 404, 409, 412, 428 on the cart endpoints; 404 and 503 on order status) gets content `application/problem+json` with Spring's `ProblemDetail` schema. Existing headers on those responses stay (409 `ETag`, 503 `Retry-After`). 2xx and 304 responses do not change. GET current's 404 stops pointing at the `Cart` schema.
Test-move part (Move the JVM documentation tests into the module tests):
- `src/test/java/io/eventdriven/ecommerce/ECommerceDocumentationTests.java` after the ProblemDetails part: nested classes `AsyncApiDocuments` (14 tests), `AnsweringFromTheDocsOnly` (1), `OpenApiDocuments` (11 plus the new ProblemDetails tests), `PublishingFromSpringwolf` (4), with helpers `channelsOf`, `actionsOf`, `channelDescriptionOf`, `operationIdsOf`, `typeOf`, `documentOf`.
- Module test packages: `shoppingcarts/` (`ShoppingCartsApiTests`), `orders/` (`OrdersApiTests`), `payments/` (`PaymentsApiTests`), `shipments/` (`ShipmentsApiTests`).
- Tests that check several modules today: the loops over `groups` (servers, in-memory bindings, one message per operation, descriptions), `eachDocumentHasOnlyTheOperationsOfItsModule` (four modules), `commandsAndEventsAreMarkedForEventCatalog` (payments and shopping_carts), `eachQueueThatReadsAnotherChannelShowsItsBindingAndTheOthersShowNone` (orders and payments), `eachOperationHasOneMessageAndIsNamedAfterItsHandler` (orders ids plus all modules), and the OpenAPI tests that read both `shopping_carts` and `orders` (`eachModuleWithEndpointsHasItsOwnOpenApiDocument`, `theOperationsAreNamedAfterTheCommandsAndTheViews`, `readsAreQueriesAndChangesAreCommandsForEventCatalog`, `theOperationsAreTaggedWithTheirModule`, `readingACartOrAnOrderDocumentsItsVersionAndTheWaitForANewerOne`), plus the the ProblemDetails part ProblemDetails tests.
- App-level tests that stay (criterion 2.3): the AsyncAPI UI and Swagger UI checks, `PublishingFromSpringwolf`, the combined `/v3/api-docs` test, `AnsweringFromTheDocsOnly`, and a check that the four module descriptions are different (the distinctness part of `eachDocumentDescribesItsModule`; each module class keeps the non-blank part).
- Shared JSON helpers go where the module classes can use them, following the JVM repository's test-support layout (`io.eventdriven.testing`).

Similar code
ProblemDetails part (Document ProblemDetails on the JVM error responses):
- `src/test/java/io/eventdriven/ecommerce/ECommerceDocumentationTests.java`, nested class `OpenApiDocuments`: MockMvc GET on `/v3/api-docs/{group}` with `jsonPath` assertions. Add the new tests there, in the same style; the test-move part moves them into the module classes with the rest.
- The existing `@ApiResponse` annotations and `ModuleOperations` customizer for how headers are already added to responses.
Test-move part (Move the JVM documentation tests into the module tests):
- `ECommerceDocumentationTests.java` itself (Spring test setup, MockMvc, helpers).
- The module API test classes for package layout and naming.

Blocked by
None

Acceptance criteria
- 1.1. GIVEN the JVM `shopping_carts` OpenAPI document WHEN a developer reads `DELETE /customers/{customerId}/shopping-carts/current/product-items` THEN responses 400, 404, 409, 412 and 428 each have content of media type `application/problem+json` with a schema that has the properties `type`, `title`, `status`, `detail` and `instance`.
- 1.2. GIVEN the JVM `shopping_carts` OpenAPI document WHEN a developer reads `POST /customers/{customerId}/shopping-carts/current/checkout` THEN responses 400, 404, 409, 412 and 428 each have that ProblemDetails content, AND the 409 response still has the `ETag` header.
- 1.3. GIVEN the JVM `shopping_carts` OpenAPI document WHEN a developer reads `POST /customers/{customerId}/shopping-carts/current/product-items` THEN response 400 has that ProblemDetails content.
- 1.4. GIVEN the JVM `shopping_carts` OpenAPI document WHEN a developer reads `GET /customers/{customerId}/shopping-carts/current` THEN response 404 has that ProblemDetails content and not the `Cart` schema.
- 1.5. GIVEN the JVM `orders` OpenAPI document WHEN a developer reads `GET /customers/{customerId}/orders/{orderId}` THEN responses 404 and 503 have that ProblemDetails content, AND the 503 response still has the `Retry-After` header.
- 1.6. GIVEN the JVM sample's existing tests WHEN they run after the fix THEN they all pass.
- 1.7. GIVEN the regenerated JVM documents WHEN a developer runs `./gradlew eventCatalogGenerate` THEN `eventcatalog/specs` and `eventcatalog/domains` are committed as generated, AND the JVM CI check that compares them with freshly generated output passes.
- 2.1. GIVEN the JVM `ECommerceDocumentationTests` WHEN its tests are moved THEN each module's test package has a documentation test class with the tests about that module's documents: `shoppingcarts/ShoppingCartsDocumentationTests`, `orders/OrdersDocumentationTests`, `payments/PaymentsDocumentationTests` and `shipments/ShipmentsDocumentationTests`.
- 2.2. GIVEN a JVM documentation test that checks several modules (for example by looping over all groups, or by asserting on two modules' documents) WHEN it is moved THEN it becomes one test per module, in each module's class, asserting only that module's part, AND no assertion is lost.
- 2.3. GIVEN the JVM documentation tests about the whole app WHEN the move is done THEN only they stay in `ECommerceDocumentationTests`: the AsyncAPI UI and Swagger UI, publishing from the UI, the combined `/v3/api-docs` document, the docs-only answers that read several modules' catalog pages, and the check that the four module descriptions are different.
- 2.4. GIVEN the JVM sample's tests WHEN they run after the move THEN they all pass, AND the number of assertions is unchanged.

Tests
ProblemDetails part (Document ProblemDetails on the JVM error responses):
- 1.1: errorsOfRemovingAProductItemAreDocumentedAsProblemDetails - asserts that on `/v3/api-docs/shopping_carts`, DELETE `.../current/product-items` responses 400, 404, 409, 412 and 428 each have `content['application/problem+json'].schema` resolving to a schema with properties `type`, `title`, `status`, `detail`, `instance`.
- 1.2: errorsOfCheckingOutAreDocumentedAsProblemDetailsAndTheConflictKeepsItsETag - asserts the same five statuses on POST `.../checkout`, AND `responses['409'].headers.ETag` exists.
- 1.3: anInvalidProductItemIsDocumentedAsProblemDetails - asserts POST `.../product-items` response 400 has the ProblemDetails content.
- 1.4: aMissingCartIsDocumentedAsProblemDetails - asserts GET `.../current` response 404 has the ProblemDetails content and its schema is not a `$ref` to `Cart`.
- 1.5: aMissingOrUnavailableOrderStatusIsDocumentedAsProblemDetails - asserts on `/v3/api-docs/orders` that GET `/customers/{customerId}/orders/{orderId}` responses 404 and 503 have the ProblemDetails content, AND `responses['503'].headers.Retry-After` exists.
- 1.6: the full JVM test run (`./gradlew test` in `samples/e-commerce`) passes.
- 1.7: run `./gradlew eventCatalogGenerate`, commit `eventcatalog/specs` and `eventcatalog/domains` as generated, and run the CI drift check command from `samples_e-commerce.yml` locally; it reports no difference.
- extra: successResponsesKeepTheirBodies - asserts GET `.../current` response 200 still has the `Cart` schema and the 304 response has no content, so the fix touches only error responses.
- extra: theRealErrorBodyMatchesTheDocumentedOne - GIVEN no cart for a new customer WHEN GET `/customers/{customerId}/shopping-carts/current` THEN status 404, content type `application/problem+json`, and a body with `type`, `title`, `status` and `detail`: the documented shape is what the app sends.
Test-move part (Move the JVM documentation tests into the module tests):
- 2.1: the four classes `shoppingcarts/ShoppingCartsDocumentationTests`, `orders/OrdersDocumentationTests`, `payments/PaymentsDocumentationTests` and `shipments/ShipmentsDocumentationTests` exist and each runs only assertions about its module's documents (`/v3/api-docs/<group>` and `/springwolf/docs/<group>` of its own group).
- 2.2: for each multi-module test listed in Context, one test per module covered, each asserting that module's part with the same expected values (for example `payments` keeps `payments-requests` receive, `payments-responses` send, `payments-internal` receive).
- 2.3: `ECommerceDocumentationTests` keeps only the app-level tests listed in Context.
- 2.4: `./gradlew test` in `samples/e-commerce` passes; compare the assertions executed before and after to show none was lost (an assertion inside a loop over `groups` counts once per module, and after the move it runs once in each module class).
- extra: none. The step moves tests and adds no behaviour.
```

---

## Step 2. Copy the JVM EventCatalog into the .NET sample

```text
Use the `implement-step` skill.

What to build
A reader finds the JVM EventCatalog (domains, services, messages, teams and the six JVM documents) in `Sample/ECommerce/eventcatalog`, and can build it with npm. Nothing in .NET reads it yet; step 3 uses `eventcatalog/specs` as the comparison reference.

Context
- Source: every file Git tracks under `EventSourcing.JVM/samples/e-commerce/eventcatalog` after step 1 is merged (147 files before step 1; step 1 may add generated pages). List them with `git -C <jvm-repo> ls-files samples/e-commerce/eventcatalog`.
- The JVM `eventcatalog/.gitignore` keeps `dist`, `node_modules`, `.astro` and `test-results` out. It is copied with the rest.
- Java-specific text stays as it is (out of scope until the port is finished).
- The catalog's build and Playwright test (`tests/catalog.spec.js`) are not added to CI.

Similar code
None in this repository. Copy file by file from the Git listing so that untracked build outputs in the JVM working tree are not copied.

Blocked by
Step 1

Acceptance criteria
- 3.1. GIVEN the JVM fix is merged WHEN a developer copies the files that Git tracks under the JVM `samples/e-commerce/eventcatalog` folder THEN every file Git tracks under the JVM `eventcatalog` after the fix exists unchanged under `Sample/ECommerce/eventcatalog` (147 files before the fix; the fix may add generated pages), AND no `dist`, `node_modules`, `.astro` or `test-results` folder is committed.
- 3.2. GIVEN the copied catalog WHEN a reader lists `Sample/ECommerce/eventcatalog/specs` THEN it holds the six regenerated JVM documents: `openapi-shopping_carts.json`, `openapi-orders.json`, `asyncapi-shopping_carts.json`, `asyncapi-orders.json`, `asyncapi-payments.json` and `asyncapi-shipments.json`.
- 3.3. GIVEN the copied catalog WHEN a developer runs `npm ci` and `npm run build` in `Sample/ECommerce/eventcatalog` THEN the build succeeds.

Tests
- 3.1: compare `git -C <jvm-repo> ls-files samples/e-commerce/eventcatalog` (paths relative to `eventcatalog`) with `git ls-files Sample/ECommerce/eventcatalog` and diff each file's content; asserts the same paths and identical bytes, and that no path contains `dist/`, `node_modules/`, `.astro/` or `test-results/`.
- 3.2: list `Sample/ECommerce/eventcatalog/specs`; asserts exactly the six JVM document names, byte-identical to the JVM files after step 1.
- 3.3: run `npm ci` then `npm run build` in `Sample/ECommerce/eventcatalog`; asserts exit code 0. Delete the produced `dist`, `node_modules` and `.astro` afterwards (they are git-ignored, but do not leave them behind).
- extra: `git status` after the build shows no untracked files under `Sample/ECommerce/eventcatalog`, which proves the `.gitignore` covers the build outputs.
- No .NET tests change; criterion 4.1 holds because no .NET project changes.
```

---

## Step 3. Copy each module's JVM contracts: OpenAPI and AsyncAPI documents with stub endpoints and handlers

```text
Use the `implement-step` skill.

What to build
This is copy work: follow the copy rule in "Rules every step keeps" of the plan; add nothing it does not name.

A developer can compare two OpenAPI or two AsyncAPI documents by the spec's normalization rules, and a difference fails with the path to the first differing node. The helper is proved on the JVM documents and edited copies of them. The Payments, Shipments, Carts OpenAPI, Carts AsyncAPI, Orders OpenAPI and Orders AsyncAPI parts use it to compare each generated document with its JVM copy.

A reader opens `GET /asyncapi/payments.json` on Payments.Api and sees the JVM payments channels, operations and messages, with the three JVM servers and the `x-in-memory` bindings, matching the JVM document. A person opens `/scalar/` and browses it. Swagger is gone from Payments.Api. The existing payments endpoints keep working.

A reader opens `GET /asyncapi/shipments.json` on Shipments.Api and sees the JVM shipments channels, operations and messages, matching the JVM document, and browses it at `/scalar/`. Swagger is gone from Shipments.Api.

A reader opens `GET /openapi/shopping_carts.json` on Carts.Api and sees the four JVM cart endpoints with the JVM operation ids, tag, EventCatalog markers, ETag and Location headers, required `If-Match`, 202 on checkout and ProblemDetails on error responses, matching the fixed JVM document. A client calling one of these endpoints gets `501 Not Implemented` with a ProblemDetails body. A person browses the document at `/scalar/`. Swagger is gone from Carts.Api; the old `api/...` endpoints keep working and are not in the document.

A reader opens `GET /asyncapi/shopping_carts.json` on Carts.Api and sees the `shopping_carts-external` channel with `ShoppingCartCheckedOut`, matching the JVM document. Carts.Api's Scalar page lists both its OpenAPI and its AsyncAPI document.

A reader opens `GET /openapi/orders.json` on Orders.Api and sees the five JVM order endpoints with the JVM operation ids, tag, EventCatalog markers, ETag and Retry-After headers, required `If-Match`, 202 on cancel and retry-payment, and ProblemDetails on error responses, matching the fixed JVM document. A client calling one of these endpoints gets `501 Not Implemented` with a ProblemDetails body. A person browses the document at `/scalar/`. Swagger is gone from Orders.Api; the old `api/...` endpoints keep working and are not in the document.

A reader opens `GET /asyncapi/orders.json` on Orders.Api and sees the orders module's own queues, their bindings to the other modules' channels, and what it sends to payments and shipments, matching the JVM document. Orders.Api's Scalar page lists both documents.

Context
Comparison-helper part (Compare a document with its JVM copy):
- New project `Sample/ECommerce/ECommerce.Tests/ECommerce.Tests.csproj`. Add it to `EventSourcing.NetCore.slnx` (folder `/Sample/ECommerce/`), `Sample/ECommerce/ECommerce.slnx` and `Sample/ECommerce/PracticalEventSourcing.slnx`.
- It references no API yet; the Payments, Shipments, Carts OpenAPI and Orders OpenAPI parts add the API references with extern aliases.
- It reads the JVM documents from `Sample/ECommerce/eventcatalog/specs` (step 2). Link them into the test output from the project file, so tests read them from the output folder.
- The normalization rules are in `spec.md`, Implementation Decisions, "Normalization rules for the structural comparison": what is compared (reachable from paths, channels and operations after resolving every `$ref`; `components` not compared), the allow-list for OpenAPI and AsyncAPI, schema rules (property names, `type`, `format`, array items, enum values; `null` dropped from type arrays; schema `required` arrays ignored; `const: x` equals `enum: [x]`), ProblemDetails compared only on `type`, `title`, `status`, `detail` and `instance` names and types, springdoc's `{"type":"object"}` placeholder dropped, 304 compared by status and headers only, success media types not compared, AsyncAPI payload taken from inside Springwolf's `schemaFormat` wrapper, OpenAPI version compared by its `3.1` prefix, and failures naming the path to the first differing node.
- Use `System.Text.Json.Nodes` to read and normalize; no new package is needed.
Payments part (Serve the payments AsyncAPI document and Scalar in Payments.Api):
- `Sample/ECommerce/Payments/Payments.Api/Program.cs`: Swashbuckle today (`AddSwaggerGen` with `MetadataOperationFilter`, `UseSwagger`, `UseSwaggerUI` with `RoutePrefix = string.Empty`, which serves Swagger UI at `/`), controllers in `Controllers/PaymentsController.cs`. `Payments.Api.csproj` references `Swashbuckle.AspNetCore`.
- `Sample/ECommerce/Payments/Payments/`: the module, with feature folders (`Payments/RequestingPayment`, `CompletingPayment`, ...) and `Config.cs`. Some JVM names exist already in other namespaces (for example a payment-failed event); new contract types go into new feature folders and namespaces, without changing existing types.
- The JVM document `Sample/ECommerce/eventcatalog/specs/asyncapi-payments.json`: 3 channels, 13 operations, 11 messages. Copy channel addresses, operation ids and actions, message titles, payload property names and types, operation and message descriptions, `info.description` and the server hosts from it.
- Packages: add `Bielu.AspNetCore.AsyncApi` 3.4.0 and `Scalar.AspNetCore` 3.4.1 to `Directory.Packages.props` (pinned). Bielu 3.4.0 brings `Bielu.AspNetCore.AsyncApi.Attributes` with `[AsyncApi("payments")]` on the handler class and `[Channel]`, `[ReceiveOperation]`/`[SendOperation]` (with `OperationId` set to the JVM id) and `[Message]` on each method. `Channel` and `Operation` are not AllowMultiple, so each JVM operation is its own method. Bielu scans assemblies for types marked `[AsyncApi]`.
- Payments.Api registration: `AddOpenApi()` before `AddAsyncApi("payments", ...)`, as the research found Bielu requires; no `MapOpenApi()`, so there is no OpenAPI endpoint. `MapAsyncApi()` serves `/asyncapi/{documentName}.json`. `MapScalarApiReference(o => o.AddAsyncApiDocument("payments", ..., "asyncapi/payments.json"))` serves `/scalar/`.
- A document transformer (`IAsyncApiDocumentTransformer` or `options.AddDocumentTransformer`) sets what attributes do not: version `3.1.0`, `info.title` `E-commerce`, `info.version` `1.0.0`, `info.description` from the JVM document, `defaultContentType` `application/json` (`WithDefaultContentType` has no effect in Bielu 3.4.0), servers `in-memory` (protocol `in-memory`), `kafka` (`kafka`) and `rabbitmq` (`amqp`) with the JVM hosts, the `x-in-memory` binding on every operation and message, `x-eventcatalog-message-type` on every message as in the JVM document, and the operation and message descriptions. Channel descriptions stay empty.
- Research notes on Bielu output gaps (camel-cased keys, empty channel descriptions, `id: urn:payments`, default operation ids): `specs/e-commerce-port/asyncapi-openapi-generation/findings.md`, section 2. The comparison ignores message and schema keys, channel descriptions and `id`; channel keys are compared.
- Put the module-independent parts in `Sample/ECommerce/ECommerce.ServiceDefaults`, which all four APIs already reference, so the other modules call them without changing Payments: the AsyncAPI conventions above (version, info title and version, `defaultContentType`, the three servers, the `x-in-memory` bindings, the message type marker) and the Scalar wiring. The payments texts (descriptions) stay in Payments.Api. Scalar document URLs are relative to the app root (`asyncapi/payments.json`), as the tests expect.
- `Properties/launchSettings.json` of Payments.Api has `launchUrl` at the root, which serves Swagger UI today; point it at `scalar/`.
- No bus subscribes the stub handlers; the AppHost does not change.
- Module documentation tests: port the JVM `payments/PaymentsDocumentationTests` (step 1) into Payments.Api.Tests, in a new folder, using the existing `PaymentsApi` spec. Port the JVM JSON helpers they use into Payments.Api.Tests.
- Comparison test: in ECommerce.Tests, add a reference to `Payments.Api` with `Aliases="payments"` (`extern alias payments;`, `payments::Program`), an assembly fixture for Postgres with `ConnectionStrings__payments` and `EventStore__ConnectionString`, and a `PaymentsApi` `ApiSpecification<payments::Program>` built with `TestWebApplicationFactory`.
Shipments part (Serve the shipments AsyncAPI document and Scalar in Shipments.Api):
- `Sample/ECommerce/Shipments/Shipments.Api/Program.cs`: Swashbuckle as in Payments.Api before the Payments part; controller `Controllers/ShipmentsController.cs`. Module `Sample/ECommerce/Shipments/Shipments`.
- JVM document `eventcatalog/specs/asyncapi-shipments.json`: 3 channels, 10 operations, 9 messages.
- Use the AsyncAPI conventions and the Scalar wiring the Payments part put in `ECommerce.ServiceDefaults`; the shipments texts (descriptions) stay in Shipments.Api. Payments does not change.
- Point `launchUrl` in Shipments.Api `Properties/launchSettings.json` at `scalar/`.
- Same registration as the Payments part: `AddOpenApi()` before `AddAsyncApi("shipments", ...)`, no `MapOpenApi()`, `MapAsyncApi()`, `MapScalarApiReference` with the shipments AsyncAPI document.
- Module documentation tests: port the JVM `shipments/ShipmentsDocumentationTests` (step 1) into Shipments.Api.Tests with the existing `ShipmentsApi` spec. Port the JVM document-reading helpers they use into Shipments.Api.Tests, as its own copy (Q19).
- Comparison test: in ECommerce.Tests, add a reference to `Shipments.Api` (`Aliases="shipments"`), a `ShipmentsApi` spec, and `ConnectionStrings__ShipmentsDatabase` to the Postgres fixture (see `Sample/ECommerce/Shipments/Shipments.Api.Tests/Settings.cs`).
Carts OpenAPI part (Serve the shopping-cart OpenAPI document in Carts.Api):
- `Sample/ECommerce/Carts/Carts.Api/Program.cs`: Swashbuckle (`AddSwaggerGen` with `MetadataOperationFilter`, `UseSwagger`, `UseSwaggerUI` at `/`), controllers under `api/[controller]`. No old route matches `/customers/...`.
- JVM endpoints, from `eventcatalog/specs/openapi-shopping_carts.json` and the JVM `shoppingcarts/ShoppingCartsController.java`: GET `/customers/{customerId}/shopping-carts/current` (`Cart`), POST and DELETE `.../current/product-items` (`AddProductItemToShoppingCart`, `RemoveProductItemFromShoppingCart`), POST `.../current/checkout` (`CheckOutShoppingCart`). Copy each endpoint's query and header parameters, request body, statuses and headers from the JVM document.
- Request and response records go into the Carts module in a new feature folder: `AddProductItemRequest`, `Cart` with `Line`, with the JVM property names and types; `customerId` and `productId` are GUIDs, `shoppingCartId` is a string. Carts already has types with some of these names in other namespaces; do not change them.
- Stub endpoints are minimal API endpoints mapped in Carts.Api, each returning `Results.Problem(statusCode: 501)`. Their documented responses and headers come from endpoint metadata (`WithName`, `WithTags`, `Produces<T>`, `ProducesProblem`, header parameters) plus transformers, not from what the stub returns. 501 is not documented.
- OpenAPI: remove Swashbuckle (`AddSwaggerGen`, `UseSwagger`, `UseSwaggerUI`, the package reference) from Carts.Api. Register `AddOpenApi("shopping_carts", ...)`, include only the stub endpoints in the document (for example give them the document's group name and filter on it with `ShouldInclude`, so the old controllers stay unchanged), and `MapOpenApi()` (pattern `/openapi/{documentName}.json`). Settings and transformers, from the spec's "OpenAPI generation" decision: strict JSON number handling for the stub endpoints' JSON options, so numbers are not documented as `["integer","string"]`; `info.title` `E-Commerce` and `info.version` `1.0.0`; operation ids, the tag and its description as in the JVM document; `x-eventcatalog-message-type` `query` for GET and `command` for the rest; response headers `ETag` and `Location` where the JVM document has them; `If-Match` parameters `required: true`; error responses with `application/problem+json` ProblemDetails. Put the module-independent transformers in `ECommerce.ServiceDefaults`, next to the Payments part's AsyncAPI conventions, so the Orders OpenAPI part reuses them for Orders; the cart texts stay in Carts.Api.
- Point `launchUrl` in Carts.Api `Properties/launchSettings.json` at `scalar/`.
- Scalar: `MapScalarApiReference(o => o.AddDocument("shopping_carts", ..., "openapi/shopping_carts.json"))`, using the Payments part's shared Scalar wiring.
- `Core.WebApi`'s Swashbuckle support stays unchanged; other samples use it.
- Module documentation tests: port the tests of the JVM `shoppingcarts/ShoppingCartsDocumentationTests` (step 1) that read the OpenAPI document into Carts.Api.Tests, using the existing `ApiFixture` and `ApiTest` base.
- Comparison test: in ECommerce.Tests, add a reference to `Carts.Api` (`Aliases="carts"`), a `CartsApi` spec, and `ConnectionStrings__carts` to the Postgres fixture. Carts.Api.Tests replaces `IProductPriceCalculator` in `ShoppingCartsApplicationFactory` (`ApiTest.cs`); do the same in ECommerce.Tests if Carts.Api does not start without it.
Carts AsyncAPI part (Serve the shopping-cart AsyncAPI document in Carts.Api):
- Carts.Api after the Carts OpenAPI part: Microsoft.AspNetCore.OpenApi with the `shopping_carts` document, Scalar with it.
- JVM document `eventcatalog/specs/asyncapi-shopping_carts.json`: 1 channel, 1 operation (send), 1 message. Its payload is the shopping-cart shape: `shoppingCartId`, the priced product items (each with `productItem` holding `productId` and `quantity`, plus `unitPrice`), and the other JVM fields. Carts already has a `PricedProductItem` in `Carts.ShoppingCarts.Products` with another shape; the new record and its nested types go into a new feature folder and namespace.
- Carts module: the `ShoppingCartCheckedOut` record and one stub handler class `[AsyncApi("shopping_carts")]` with the send operation and the JVM operation id.
- Carts.Api: `AddAsyncApi("shopping_carts", ...)` after the existing `AddOpenApi(...)`, the shared conventions from `ECommerce.ServiceDefaults` (the Payments part), `MapAsyncApi()`, and the AsyncAPI document added to the existing Scalar registration.
- Module documentation tests: port the tests of `ShoppingCartsDocumentationTests` that read the AsyncAPI document into Carts.Api.Tests.
Orders OpenAPI part (Serve the orders OpenAPI document in Orders.Api):
- `Sample/ECommerce/Orders/Orders.Api/Program.cs`: Swashbuckle as Carts.Api had before the Carts OpenAPI part, Kafka consumer and producer, controllers under `api/[controller]`.
- JVM endpoints, from `eventcatalog/specs/openapi-orders.json` and the JVM `orders/OrdersController.java`: GET `/customers/{customerId}/orders` (`CustomerOrders`), GET `.../orders/{orderId}` (`OrderStatus`), POST `.../cancel` (`CancelOrder`), POST `.../retry-payment` (`RetryOrderPayment`), POST `.../payments/{paymentId}/checkout-session` (`CreateCheckoutSession`). Copy parameters, bodies, statuses and headers from the JVM document.
- Records go into the Orders module in a new feature folder: `CustomerOrder`, `OrderStatus` with `PricedProductItem` (Orders' top-level type: flat `productId`, `quantity`, `unitPrice`), enums `Progress` (AwaitingPayment, PaymentFailed, OutOfStock, Processing, Shipped, Completed, Canceled, ClosedUnpaid) and `OrderAction` (PayNow, RetryPayment, CancelOrder), with the JVM property names and types. URN ids (`orderId`, `paymentId`, `shoppingCartId`) are strings; `customerId` and `productId` are GUIDs.
- Point `launchUrl` in Orders.Api `Properties/launchSettings.json` at `scalar/`.
- Same approach as the Carts OpenAPI part: minimal API stub endpoints returning `Results.Problem(statusCode: 501)`, Swashbuckle removed, `AddOpenApi("orders", ...)` with the shared transformers from `ECommerce.ServiceDefaults` (the Carts OpenAPI part) and the order texts in Orders.Api, only the stub endpoints in the document, `MapOpenApi()`, Scalar with the orders OpenAPI document.
- Module documentation tests: port the tests of the JVM `orders/OrdersDocumentationTests` (step 1) that read the OpenAPI document into Orders.Api.Tests, using the existing `OrdersApi` spec.
- Comparison test: in ECommerce.Tests, add a reference to `Orders.Api` (`Aliases="orders"`), an `OrdersApi` spec, and `ConnectionStrings__orders` to the Postgres fixture.
Orders AsyncAPI part (Serve the orders AsyncAPI document in Orders.Api):
- Orders.Api after the Orders OpenAPI part: Microsoft.AspNetCore.OpenApi with the `orders` document, Scalar with it.
- JVM document `eventcatalog/specs/asyncapi-orders.json`: 6 channels, 31 operations, 21 messages. Operation ids follow the JVM handler names, for example `orders-shopping_carts-external_receive_onShoppingCartCheckedOut`.
- Orders module: its own copies of the payments, shipments and shopping-cart messages it reads or sends (modules do not reference each other), plus its internal commands. Its top-level `PricedProductItem` exists from the Orders OpenAPI part; the shopping-cart shape is nested in Orders' copy of `ShoppingCartCheckedOut`, as the spec decides. One stub method per JVM operation (31) on classes marked `[AsyncApi("orders")]`.
- Channel descriptions for the bound queues come from the transformer with the JVM texts: ``Bound to `payments-responses` with `ecommerce.order.*`.``, ``Bound to `shipments-responses` with `ecommerce.order.*`.``, ``Bound to `shopping_carts-external` with `#`.``; `orders-internal` has none.
- Orders.Api: `AddAsyncApi("orders", ...)` after `AddOpenApi(...)`, shared conventions from `ECommerce.ServiceDefaults`, `MapAsyncApi()`, the AsyncAPI document added to Scalar.
- Module documentation tests: port the tests of `OrdersDocumentationTests` that read the AsyncAPI document into Orders.Api.Tests.

Similar code
Comparison-helper part (Compare a document with its JVM copy):
- Project file: copy `Sample/ECommerce/Carts/Carts.Api.Tests/Carts.Api.Tests.csproj` (xunit.v3, Shouldly, Microsoft.NET.Test.Sdk, GitHubActionsTestLogger, TrxReport, `OutputType` Exe, Core.Testing reference), without the API reference.
- Assertion style: Shouldly, as in the existing `*.Tests` projects.
Payments part (Serve the payments AsyncAPI document and Scalar in Payments.Api):
- `Sample/ECommerce/Payments/Payments.Api.Tests/PaymentsApi.cs` and `Settings.cs` for the app fixture and the Postgres assembly fixture.
- `Sample/ECommerce/Carts/Carts.Api.Tests/ShoppingCarts/ShoppingCartsApi.cs` for request steps built with `Request((client, ctx) => ...)`.
- The JVM `payments/PaymentsDocumentationTests.java` from step 1 and its helpers.
Shipments part (Serve the shipments AsyncAPI document and Scalar in Shipments.Api):
- The Payments part's Payments.Api changes and tests.
- `Sample/ECommerce/Shipments/Shipments.Api.Tests/ShipmentsApi.cs` and `Settings.cs`.
Carts OpenAPI part (Serve the shopping-cart OpenAPI document in Carts.Api):
- The JVM `shoppingcarts/ShoppingCartsDocumentationTests.java` from step 1.
- The Payments and Shipments parts tests.
- `Sample/ECommerce/Carts/Carts.Api.Tests/ApiTest.cs`.
Carts AsyncAPI part (Serve the shopping-cart AsyncAPI document in Carts.Api):
- The Shipments part's Shipments.Api AsyncAPI registration, stub handlers and tests.
Orders OpenAPI part (Serve the orders OpenAPI document in Orders.Api):
- The Carts OpenAPI part's Carts.Api changes and tests.
- `Sample/ECommerce/Orders/Orders.Api.Tests/OrdersApi.cs` and `Settings.cs`.
Orders AsyncAPI part (Serve the orders AsyncAPI document in Orders.Api):
- The Shipments and Carts AsyncAPI parts AsyncAPI registrations, stub handlers and tests.

Blocked by
Step 2

Existing tests this step breaks
Payments part (Serve the payments AsyncAPI document and Scalar in Payments.Api):
None expected: no existing test reads Swagger. If one does, it reads a route this step removes on purpose; report it instead of changing its scenario.
Carts OpenAPI part (Serve the shopping-cart OpenAPI document in Carts.Api):
None expected. The existing tests use `/api/...` routes, which do not change.
Orders OpenAPI part (Serve the orders OpenAPI document in Orders.Api):
None expected. The existing tests use `/api/...` routes, which do not change.

Existing tests this step changes
Carts AsyncAPI part (Serve the shopping-cart AsyncAPI document in Carts.Api):
The the Carts OpenAPI part Scalar listing test, as described under 12.9.
Orders AsyncAPI part (Serve the orders AsyncAPI document in Orders.Api):
The the Orders OpenAPI part Scalar listing test, as described under 15.10.

Acceptance criteria
- 6.1. GIVEN the JVM `openapi-orders.json` AND a copy of it with the `trackingNumber` property removed from the `OrderStatus` response WHEN the comparison helper compares them THEN it fails and names the path `/customers/{customerId}/orders/{orderId}`, the operation and the field `trackingNumber`.
- 6.2. GIVEN the JVM `asyncapi-payments.json` AND a copy of it without the `TimeOutPayment` message on `payments-internal` WHEN the comparison helper compares them THEN it fails and names the channel `payments-internal` and the message `TimeOutPayment`.
- 7.1. GIVEN Payments.Api is running WHEN a reader requests `GET /asyncapi/payments.json` THEN `asyncapi` is `3.1.0`, AND the channels map to message titles as: `payments-requests` → AuthorizePayment, CapturePayment, CancelPayment; `payments-responses` → PaymentAuthorized, PaymentCaptured, PaymentFailed; `payments-internal` → ConfirmPaymentAuthorization, ConfirmPaymentCapture, FailPaymentCapture, TimeOutPayment, ExpirePaymentAuthorization.
- 7.2. GIVEN the `payments` document WHEN a reader groups operations by channel and action THEN `payments-requests` is receive, `payments-responses` send and `payments-internal` receive, and no other channel has an operation.
- 7.3. GIVEN the `payments` document WHEN a reader reads the `payments-requests` description THEN it is empty or missing.
- 7.4. GIVEN the `payments` document WHEN a reader reads `x-eventcatalog-message-type` on messages THEN AuthorizePayment and ConfirmPaymentAuthorization are `command` and PaymentAuthorized is `event`.
- 7.5. GIVEN the `payments` document WHEN a reader reads the server protocols THEN they are exactly `in-memory`, `kafka` and `amqp`.
- 7.6. GIVEN the `payments` document WHEN a reader reads the binding names of every operation and every message THEN each is exactly `x-in-memory`.
- 7.7. GIVEN the `payments` document WHEN a reader counts messages per operation THEN every operation has exactly one message.
- 7.8. GIVEN the `payments` document WHEN a reader reads operation and message descriptions THEN no operation description is blank or `Auto-generated description`, AND no message description is blank.
- 7.9. GIVEN the `payments` document WHEN a reader reads `info.description` THEN it is non-blank.
- 7.10. GIVEN Payments.Api is running WHEN a reader requests `GET /openapi/payments.json` THEN the response is 404.
- 7.11. GIVEN Payments.Api is running WHEN a reader requests `GET /swagger/v1/swagger.json` THEN the response is 404.
- 7.12. GIVEN Payments.Api is running WHEN a person opens `/scalar/` THEN Scalar is served with status 200, AND the page lists `/asyncapi/payments.json` and no `/openapi/` document.
- 7.13. GIVEN Payments.Api is running WHEN a person opens `/` THEN the response is 404: Swagger UI is no longer served.
- 7.14. GIVEN `eventcatalog/specs/asyncapi-payments.json` AND Payments.Api's `/asyncapi/payments.json` WHEN both are normalized by the rules in Implementation Decisions THEN they are equal.
- 7.15. GIVEN the JVM `payments/PaymentsDocumentationTests` from criterion 2.1 WHEN its tests are ported THEN `Payments.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass.
- 7.16. Criteria 7.10, 7.11 and 7.13, and the document list in 7.12, have no JVM counterpart. They are extra tests in `Payments.Api.Tests`. Criterion 7.14 is a test in `ECommerce.Tests`, next to the comparison helper.
- 9.1. GIVEN Shipments.Api is running WHEN a reader requests `GET /asyncapi/shipments.json` THEN the channels map as: `shipments-requests` → ReserveStock, RequestFulfillment, ReleaseStock; `shipments-responses` → StockReserved, PackageWasSent, ShipmentFailed; `shipments-internal` → ConfirmPackageSent, RejectFulfillment, DeliverPackage.
- 9.2. GIVEN the `shipments` document WHEN a reader groups operations by channel and action THEN `shipments-requests` is receive, `shipments-responses` send and `shipments-internal` receive, and no other channel has an operation.
- 9.3. GIVEN the `shipments` document WHEN a reader reads the server protocols THEN they are exactly `in-memory`, `kafka` and `amqp`.
- 9.4. GIVEN the `shipments` document WHEN a reader reads the binding names of every operation and every message THEN each is exactly `x-in-memory`.
- 9.5. GIVEN the `shipments` document WHEN a reader counts messages per operation THEN every operation has exactly one message.
- 9.6. GIVEN the `shipments` document WHEN a reader reads operation and message descriptions THEN no operation description is blank or `Auto-generated description`, AND no message description is blank.
- 9.7. GIVEN the `shipments` document WHEN a reader reads `info.description` THEN it is non-blank.
- 9.8. GIVEN Shipments.Api is running WHEN a reader requests `GET /openapi/shipments.json` THEN the response is 404.
- 9.9. GIVEN Shipments.Api is running WHEN a reader requests `GET /swagger/v1/swagger.json` THEN the response is 404.
- 9.10. GIVEN Shipments.Api is running WHEN a person opens `/scalar/` THEN Scalar is served with status 200, AND the page lists `/asyncapi/shipments.json` and no `/openapi/` document.
- 9.11. GIVEN Shipments.Api is running WHEN a person opens `/` THEN the response is 404: Swagger UI is no longer served.
- 9.12. GIVEN `eventcatalog/specs/asyncapi-shipments.json` AND Shipments.Api's `/asyncapi/shipments.json` WHEN both are normalized by the rules in Implementation Decisions THEN they are equal.
- 9.13. GIVEN the JVM `shipments/ShipmentsDocumentationTests` from criterion 2.1 WHEN its tests are ported THEN `Shipments.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass.
- 9.14. Criteria 9.8, 9.9 and 9.11, and the document list in 9.10, have no JVM counterpart. They are extra tests in `Shipments.Api.Tests`. Criterion 9.12 is a test in `ECommerce.Tests`.
- 11.1. GIVEN Carts.Api is running WHEN a reader requests `GET /openapi/shopping_carts.json` THEN the response is 200, AND its `openapi` starts with `3.1`, AND it has exactly the paths `/customers/{customerId}/shopping-carts/current`, `/customers/{customerId}/shopping-carts/current/product-items` and `/customers/{customerId}/shopping-carts/current/checkout`.
- 11.2. GIVEN Carts.Api is running WHEN a reader requests `GET /swagger/v1/swagger.json` THEN the response is 404.
- 11.3. GIVEN the `shopping_carts` document WHEN a reader reads its info and operation ids THEN `info.title` is `E-Commerce`, `info.version` is `1.0.0`, AND the operation ids are `Cart` (GET current), `AddProductItemToShoppingCart` (POST product-items), `RemoveProductItemFromShoppingCart` (DELETE product-items) and `CheckOutShoppingCart` (POST checkout).
- 11.4. GIVEN the `shopping_carts` document WHEN a reader reads `POST .../checkout` THEN it has response 202 and no response 200.
- 11.5. GIVEN the `shopping_carts` document WHEN a reader reads `x-eventcatalog-message-type` THEN it is `query` on GET current and `command` on POST product-items, DELETE product-items and POST checkout.
- 11.6. GIVEN the `shopping_carts` document WHEN a reader reads its tags THEN the first tag is `Shopping carts` with description `The customer's current shopping cart and its checkout`, AND every operation has the tag `Shopping carts`.
- 11.7. GIVEN the `shopping_carts` document WHEN a reader reads GET current THEN response 200 has header `ETag` and content, AND response 304 exists.
- 11.8. GIVEN the `shopping_carts` document WHEN a reader reads POST and DELETE product-items THEN each response 200 has header `ETag`, AND DELETE has responses 412 and 428.
- 11.9. GIVEN the `shopping_carts` document WHEN a reader reads POST checkout THEN response 202 has header `Location`, response 409 has header `ETag`, AND responses 412 and 428 exist.
- 11.10. GIVEN the `shopping_carts` document WHEN a reader reads every parameter named `If-Match` THEN each is `required: true`.
- 11.11. GIVEN the `shopping_carts` document WHEN a reader reads every 4xx and 5xx response that the JVM reference document lists THEN it has content of media type `application/problem+json` with a schema that has the properties `type`, `title`, `status`, `detail` and `instance`.
- 11.12. GIVEN Carts.Api is running WHEN a person opens `/scalar/` THEN Scalar is served with status 200, AND the page lists `/openapi/shopping_carts.json`.
- 11.13. GIVEN Carts.Api is running WHEN a person opens `/` THEN the response is 404: Swagger UI is no longer served.
- 11.14. GIVEN `eventcatalog/specs/openapi-shopping_carts.json` AND Carts.Api's `/openapi/shopping_carts.json` WHEN both are normalized by the rules in Implementation Decisions THEN they are equal.
- 11.15. GIVEN the JVM `shoppingcarts/ShoppingCartsDocumentationTests` from criterion 2.1 WHEN its tests that read the OpenAPI document are ported THEN `Carts.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass.
- 11.16. Criteria 11.2 and 11.13, and the document list in 11.12, have no JVM counterpart. They are extra tests in `Carts.Api.Tests`. Criterion 11.14 is a test in `ECommerce.Tests`.
- 12.1. GIVEN Carts.Api is running WHEN a reader requests `GET /asyncapi/shopping_carts.json` THEN the only channel is `shopping_carts-external` → ShoppingCartCheckedOut.
- 12.2. GIVEN the `shopping_carts` document WHEN a reader groups operations by channel and action THEN `shopping_carts-external` is send, and no other channel has an operation.
- 12.3. GIVEN the `shopping_carts` document WHEN a reader reads ShoppingCartCheckedOut THEN its `x-eventcatalog-message-type` is `event`.
- 12.4. GIVEN the `shopping_carts` document WHEN a reader reads the server protocols THEN they are exactly `in-memory`, `kafka` and `amqp`.
- 12.5. GIVEN the `shopping_carts` document WHEN a reader reads the binding names of every operation and every message THEN each is exactly `x-in-memory`.
- 12.6. GIVEN the `shopping_carts` document WHEN a reader counts messages per operation THEN every operation has exactly one message.
- 12.7. GIVEN the `shopping_carts` document WHEN a reader reads operation and message descriptions THEN no operation description is blank or `Auto-generated description`, AND no message description is blank.
- 12.8. GIVEN the `shopping_carts` document WHEN a reader reads `info.description` THEN it is non-blank.
- 12.9. GIVEN Carts.Api is running WHEN a person opens `/scalar/` THEN the page lists both `/openapi/shopping_carts.json` and `/asyncapi/shopping_carts.json`.
- 12.10. GIVEN `eventcatalog/specs/asyncapi-shopping_carts.json` AND Carts.Api's `/asyncapi/shopping_carts.json` WHEN both are normalized by the rules in Implementation Decisions THEN they are equal.
- 12.11. GIVEN the JVM `shoppingcarts/ShoppingCartsDocumentationTests` from criterion 2.1 WHEN its tests that read the AsyncAPI document are ported THEN `Carts.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass.
- 12.12. The document list in 12.9 has no JVM counterpart. It is an extra test in `Carts.Api.Tests`. Criterion 12.10 is a test in `ECommerce.Tests`.
- 14.1. GIVEN Orders.Api is running WHEN a reader requests `GET /openapi/orders.json` THEN the response is 200, AND it has exactly the paths `/customers/{customerId}/orders`, `/customers/{customerId}/orders/{orderId}`, `/customers/{customerId}/orders/{orderId}/cancel`, `/customers/{customerId}/orders/{orderId}/retry-payment` and `/customers/{customerId}/orders/{orderId}/payments/{paymentId}/checkout-session`.
- 14.2. GIVEN Orders.Api is running WHEN a reader requests `GET /swagger/v1/swagger.json` THEN the response is 404.
- 14.3. GIVEN the `orders` document WHEN a reader reads its operation ids THEN they are `CustomerOrders`, `OrderStatus`, `CancelOrder`, `RetryOrderPayment` and `CreateCheckoutSession` on the matching paths.
- 14.4. GIVEN the `orders` document WHEN a reader reads `POST .../cancel` and `POST .../retry-payment` THEN each has response 202 and no response 200.
- 14.5. GIVEN the `orders` document WHEN a reader reads `x-eventcatalog-message-type` THEN it is `query` on both GET operations and `command` on cancel, retry-payment and checkout-session.
- 14.6. GIVEN the `orders` document WHEN a reader reads its tags THEN the first tag is `Orders` with description `The customer's orders: their status, canceling, paying again and the checkout page of a payment`, AND every operation has the tag `Orders`.
- 14.7. GIVEN the `orders` document WHEN a reader reads GET `/customers/{customerId}/orders/{orderId}` THEN response 200 has header `ETag` and content, responses 304 and 404 exist, AND response 503 has header `Retry-After`.
- 14.8. GIVEN the `orders` document WHEN a reader reads every parameter named `If-Match` THEN each is `required: true` (The JVM orders document has none today, so this holds while none is added.)
- 14.9. GIVEN the `orders` document WHEN a reader reads every 4xx and 5xx response that the JVM reference document lists THEN it has content of media type `application/problem+json` with a schema that has the properties `type`, `title`, `status`, `detail` and `instance`.
- 14.10. GIVEN Orders.Api is running WHEN a person opens `/scalar/` THEN Scalar is served with status 200, AND the page lists `/openapi/orders.json`.
- 14.11. GIVEN Orders.Api is running WHEN a person opens `/` THEN the response is 404: Swagger UI is no longer served.
- 14.12. GIVEN `eventcatalog/specs/openapi-orders.json` AND Orders.Api's `/openapi/orders.json` WHEN both are normalized by the rules in Implementation Decisions THEN they are equal.
- 14.13. GIVEN the JVM `orders/OrdersDocumentationTests` from criterion 2.1 WHEN its tests that read the OpenAPI document are ported THEN `Orders.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass.
- 14.14. Criteria 14.2 and 14.11, and the document list in 14.10, have no JVM counterpart. They are extra tests in `Orders.Api.Tests`. Criterion 14.12 is a test in `ECommerce.Tests`.
- 15.1. GIVEN Orders.Api is running WHEN a reader requests `GET /asyncapi/orders.json` THEN the channels map as: `orders-internal` → PlaceOrder, RecordOrderPaymentAuthorization, RecordOrderStockReservation, RecordOrderPackageSent, RecordOrderPaymentCapture, RecordOrderPaymentFailure, RecordOrderShipmentFailure, CloseUnpaidOrder; `orders-shopping_carts-external` → ShoppingCartCheckedOut; `orders-payments-responses` → PaymentAuthorized, PaymentCaptured, PaymentFailed; `orders-shipments-responses` → StockReserved, PackageWasSent, ShipmentFailed; `payments-requests` → AuthorizePayment, CapturePayment, CancelPayment; `shipments-requests` → ReserveStock, RequestFulfillment, ReleaseStock.
- 15.2. GIVEN the `orders` document WHEN a reader groups operations by channel and action THEN `orders-internal` is send and receive, `orders-shopping_carts-external`, `orders-payments-responses` and `orders-shipments-responses` are receive, and `payments-requests` and `shipments-requests` are send, and no other channel has an operation.
- 15.3. GIVEN the `orders` document WHEN a reader reads channel descriptions THEN `orders-payments-responses` is ``Bound to `payments-responses` with `ecommerce.order.*`.``, `orders-shipments-responses` is ``Bound to `shipments-responses` with `ecommerce.order.*`.``, `orders-shopping_carts-external` is ``Bound to `shopping_carts-external` with `#`.``, AND `orders-internal` has an empty or missing description.
- 15.4. GIVEN the `orders` document WHEN a reader reads operation ids THEN they include `orders-shopping_carts-external_receive_onShoppingCartCheckedOut`, `orders-internal_send_onShoppingCartCheckedOut`, `payments-requests_send_onOrderPlaced`, `shipments-requests_send_onOrderPlaced`, `orders-payments-responses_receive_onPaymentAuthorized` and `payments-requests_send_onOrderCanceled`.
- 15.5. GIVEN the `orders` document WHEN a reader reads the server protocols THEN they are exactly `in-memory`, `kafka` and `amqp`.
- 15.6. GIVEN the `orders` document WHEN a reader reads the binding names of every operation and every message THEN each is exactly `x-in-memory`.
- 15.7. GIVEN the `orders` document WHEN a reader counts messages per operation THEN every operation has exactly one message.
- 15.8. GIVEN the `orders` document WHEN a reader reads operation and message descriptions THEN no operation description is blank or `Auto-generated description`, AND no message description is blank.
- 15.9. GIVEN the `orders` document WHEN a reader reads `info.description` THEN it is non-blank.
- 15.10. GIVEN Orders.Api is running WHEN a person opens `/scalar/` THEN the page lists both `/openapi/orders.json` and `/asyncapi/orders.json`.
- 15.11. GIVEN `eventcatalog/specs/asyncapi-orders.json` AND Orders.Api's `/asyncapi/orders.json` WHEN both are normalized by the rules in Implementation Decisions THEN they are equal.
- 15.12. GIVEN the JVM `orders/OrdersDocumentationTests` from criterion 2.1 WHEN its tests that read the AsyncAPI document are ported THEN `Orders.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass.
- 15.13. The document list in 15.10 has no JVM counterpart. It is an extra test in `Orders.Api.Tests`. Criterion 15.11 is a test in `ECommerce.Tests`.
- 4.1. GIVEN the existing tests in `Carts.Api.Tests`, `Carts.Tests`, `Orders.Api.Tests`, `Orders.Tests`, `Payments.Api.Tests`, `Payments.Tests`, `Shipments.Api.Tests` and `Shipments.Tests` WHEN they run after this change THEN they all pass without changes to their scenarios. (Protects existing behaviour.) (no existing project changes in this step)
- 5.3. GIVEN the ported documentation tests that check the generated documents (groups 7, 9, 11, 12, 14, 15 and 17) WHEN they run THEN they run and pass, not skipped, except the ones criterion 17.5 and 17.6 name, and the port of the JVM test that checks the real error body of a cart endpoint (it calls a stub endpoint, so it is skipped as `Not implemented` until the endpoint is implemented, Q19).

Tests
Comparison-helper part (Compare a document with its JVM copy):
All on documents in memory: the JVM files read from the output folder, edited with `JsonNode` in the test, or small documents written in the test.
- 6.1: ComparingAnOrderStatusWithoutTrackingNumberNamesThePathTheOperationAndTheField - GIVEN `openapi-orders.json` and a copy with `trackingNumber` removed from the `OrderStatus` response schema WHEN compared THEN the comparison fails and the message contains `/customers/{customerId}/orders/{orderId}`, `get` (or the operation id `OrderStatus`) and `trackingNumber`.
- 6.2: ComparingPaymentsWithoutTimeOutPaymentNamesTheChannelAndTheMessage - GIVEN `asyncapi-payments.json` and a copy without the `TimeOutPayment` message on `payments-internal` WHEN compared THEN it fails and the message contains `payments-internal` and `TimeOutPayment`.
- extra: EachJvmDocumentEqualsItself - for each of the six JVM files, comparing it with an unchanged copy passes.
- extra: ComponentNamesAndUnusedComponentsDoNotMatter - renaming the ProblemDetails component (and its `$ref`s) and adding an unused component passes.
- extra: DroppedFieldsDoNotMatter - changing descriptions, summaries, examples, schema titles, `style`, `x-generator`, document `id`, server hosts, OpenAPI `servers`, AsyncAPI message `name`, operation `title` and message headers passes.
- extra: OpenApiVersionsAreComparedByTheir31Prefix - `3.1.0` against `3.1.1` passes; `3.0.1` against `3.1.0` fails naming `openapi`.
- extra: NullInATypeArrayIsIgnored - `"type": ["string", "null"]` against `"type": "string"` passes.
- extra: SchemaRequiredArraysAreIgnored - a schema with and without a `required` array passes.
- extra: AConstEqualsASingleValueEnum - `const: "x"` against `enum: ["x"]` passes; against `enum: ["y"]` fails.
- extra: ProblemDetailsAreComparedOnTheStandardMembersOnly - an extra `properties` member and a different `format` on `status` pass; a missing `detail` fails naming `detail`.
- extra: TheSpringdocEmptyBodyPlaceholderIsDropped - a 202 with `content: {"*/*": {"schema": {"type": "object"}}}` against a 202 with no content passes.
- extra: NotModifiedIsComparedByStatusAndHeadersOnly - a 304 with and without a body passes; a 304 without its `ETag` header against one with it fails.
- extra: SuccessMediaTypesAreNotCompared - a 200 body under `*/*` against the same schema under `application/json` passes.
- extra: ThePayloadIsTakenFromInsideTheSchemaFormatWrapper - a message payload `{"schemaFormat": "...", "schema": {...}}` against the bare schema passes.
- extra: AChangedPropertyTypeFailsNamingTheProperty - `quantity` as `integer` against `string` fails naming the path to `quantity`.
- extra: AMissingPathOrOperationFails - removing a path, or one method of a path, fails naming it.
Payments part (Serve the payments AsyncAPI document and Scalar in Payments.Api):
Module documentation tests in Payments.Api.Tests, one per JVM test of `PaymentsDocumentationTests`, named after the JVM test in PascalCase. The behaviour each covers (use the step 1 JVM names):
- 7.1: DocumentsItsRequestsResponsesAndInternalChannels - asserts `asyncapi` is `3.1.0` and the channel address → message titles map equals exactly the 7.1 map, resolving each channel message `$ref` to its `components.messages` entry's `title`.
- 7.2: HasOnlyItsOwnOperations - asserts the channel → actions map is exactly `payments-requests` {receive}, `payments-responses` {send}, `payments-internal` {receive}.
- 7.3: RequestsChannelShowsNoBinding - asserts the `payments-requests` description is empty or missing.
- 7.4: CommandsAndEventsAreMarkedForEventCatalog - asserts `AuthorizePayment` and `ConfirmPaymentAuthorization` are `command` and `PaymentAuthorized` is `event`.
- 7.5: ListsTheKafkaAndRabbitMQServersNextToInMemory - asserts the server protocols are exactly `in-memory`, `kafka`, `amqp` in any order.
- 7.6: EachOperationAndMessageHasTheInMemoryBinding - asserts every operation's and every `components.messages` entry's binding names are exactly `x-in-memory`.
- 7.7: EachOperationHasOneMessage - asserts every operation has exactly one message.
- 7.8: EachOperationAndMessageIsDescribed - asserts no operation description is blank or `Auto-generated description` and no message description is blank.
- 7.9: DescribesItsModule - asserts `info.description` is non-blank.
- 7.15: the run shows one .NET test per JVM test of `PaymentsDocumentationTests`, all running and passing.
Extra tests in Payments.Api.Tests:
- 7.10: ServesNoOpenApiDocument - `GET /openapi/payments.json` THEN 404.
- 7.11: NoLongerServesTheSwaggerDocument - `GET /swagger/v1/swagger.json` THEN 404.
- 7.12: ScalarListsOnlyThePaymentsAsyncApiDocument - `GET /scalar/` THEN 200 and the `url`s in the page's embedded `sources` are exactly `asyncapi/payments.json`.
- 7.13: NoLongerServesSwaggerUiAtTheRoot - `GET /` THEN 404.
In ECommerce.Tests:
- 7.14: PaymentsAsyncApiDocumentMatchesTheJvmDocument - asserts the comparison helper finds no difference between `/asyncapi/payments.json` and `eventcatalog/specs/asyncapi-payments.json`.
- 4.1: the existing Payments.Api.Tests and Payments.Tests pass unchanged; the existing payments endpoints still answer as before.
Shipments part (Serve the shipments AsyncAPI document and Scalar in Shipments.Api):
Module documentation tests in Shipments.Api.Tests, one per JVM test of `ShipmentsDocumentationTests`, named after the JVM test in PascalCase (use the step 1 JVM names):
- 9.1: DocumentsItsRequestsResponsesAndInternalChannels - asserts the channel → message titles map equals exactly the 9.1 map.
- 9.2: HasOnlyItsOwnOperations - asserts `shipments-requests` {receive}, `shipments-responses` {send}, `shipments-internal` {receive}.
- 9.3: ListsTheKafkaAndRabbitMQServersNextToInMemory.
- 9.4: EachOperationAndMessageHasTheInMemoryBinding.
- 9.5: EachOperationHasOneMessage.
- 9.6: EachOperationAndMessageIsDescribed.
- 9.7: DescribesItsModule - `info.description` non-blank.
- 9.13: the run shows one .NET test per JVM test of `ShipmentsDocumentationTests`, all running and passing.
Extra tests in Shipments.Api.Tests:
- 9.8: ServesNoOpenApiDocument - `GET /openapi/shipments.json` THEN 404.
- 9.9: NoLongerServesTheSwaggerDocument - `GET /swagger/v1/swagger.json` THEN 404.
- 9.10: ScalarListsOnlyTheShipmentsAsyncApiDocument - `GET /scalar/` THEN 200 and the embedded `sources` `url`s are exactly `asyncapi/shipments.json`.
- 9.11: NoLongerServesSwaggerUiAtTheRoot - `GET /` THEN 404.
In ECommerce.Tests:
- 9.12: ShipmentsAsyncApiDocumentMatchesTheJvmDocument - comparison helper finds no difference with `eventcatalog/specs/asyncapi-shipments.json`.
- 4.1: existing Shipments.Api.Tests and Shipments.Tests pass unchanged.
Carts OpenAPI part (Serve the shopping-cart OpenAPI document in Carts.Api):
Module documentation tests in Carts.Api.Tests, one per JVM OpenAPI test of `ShoppingCartsDocumentationTests`, named after the JVM test in PascalCase (use the step 1 JVM names):
- 11.1: HasItsOwnOpenApiDocument - asserts 200, the checkout path is present and `/customers/{customerId}/orders` is absent. The `3.1` version prefix and the exact path set are checked by 11.14.
- 11.3: TheOperationsAreNamedAfterTheCommandsAndTheViews - asserts `info.title` `E-Commerce`, `info.version` `1.0.0` and the four operation ids on their paths and methods.
- 11.4: CheckingOutACartIsDocumentedAsAccepted - asserts 202 and no 200 on POST checkout.
- 11.5: ReadsAreQueriesAndChangesAreCommandsForEventCatalog - asserts `query` on GET current and `command` on the other three.
- 11.6: TheOperationsAreTaggedWithTheirModule - asserts `tags[0].name` `Shopping carts`, its exact description, and the tag on every operation.
- 11.7: ReadingACartDocumentsItsVersionAndTheWaitForANewerOne - asserts the GET current 200 has the `ETag` header and content, and 304 exists.
- 11.8, 11.9, 11.10: ChangingACartDocumentsTheNewVersionAndTheAnswersToAMissingOrOldOne - asserts `ETag` on POST and DELETE product-items 200, 412 and 428 on DELETE, `Location` on checkout 202, `ETag` on checkout 409, 412 and 428 on checkout, and every `If-Match` parameter `required: true`.
- 11.11: the step 1 cart tests, as step 1 moved them, one .NET test each: ErrorsOfRemovingAProductItemAreDocumentedAsProblemDetails, ErrorsOfCheckingOutAreDocumentedAsProblemDetailsAndTheConflictKeepsItsETag, AnInvalidProductItemIsDocumentedAsProblemDetails, AMissingCartIsDocumentedAsProblemDetails - each asserts its 1.1 to 1.4 error responses have `application/problem+json` with the five standard members; plus SuccessResponsesKeepTheirBodies.
- 11.15: TheRealErrorBodyMatchesTheDocumentedOne (step 1's runtime check) is ported too; it calls a stub endpoint, so it is skipped with `Not implemented: shopping carts module` until the endpoint is implemented (Q19, the exception in 5.3).
- 11.15: the run shows one .NET test per JVM OpenAPI test of `ShoppingCartsDocumentationTests`, all running and passing.
Extra tests in Carts.Api.Tests:
- 11.2: NoLongerServesTheSwaggerDocument - `GET /swagger/v1/swagger.json` THEN 404.
- 11.12: ScalarListsTheShoppingCartsOpenApiDocument - `GET /scalar/` THEN 200 and the embedded `sources` `url`s are exactly `openapi/shopping_carts.json`.
- 11.13: NoLongerServesSwaggerUiAtTheRoot - `GET /` THEN 404.
In ECommerce.Tests:
- 11.14: ShoppingCartsOpenApiDocumentMatchesTheJvmDocument - comparison helper finds no difference with `eventcatalog/specs/openapi-shopping_carts.json`.
- 4.1: existing Carts.Api.Tests pass unchanged, so the old `api/...` endpoints still work.
- extra (Carts.Api.Tests): TheOldCartEndpointsAreNotInTheOpenApiDocument - asserts no path starts with `/api/`.
- extra (Carts.Api.Tests): CartNumbersAreDocumentedAsNumbersOnly - asserts `quantity` in `AddProductItemRequest` has `type` `integer` and `unitPrice` in `Line` has `type` `number`, not a type array with `string`.
Carts AsyncAPI part (Serve the shopping-cart AsyncAPI document in Carts.Api):
Module documentation tests in Carts.Api.Tests (use the step 1 JVM names):
- 12.1: DocumentsItsExternalEvents - asserts the channel map is exactly `shopping_carts-external` → `ShoppingCartCheckedOut`.
- 12.2: HasOnlyItsOwnOperations - asserts `shopping_carts-external` {send} only.
- 12.3: CheckedOutIsMarkedAsAnEventForEventCatalog - asserts `ShoppingCartCheckedOut` is `event`.
- 12.4: ListsTheKafkaAndRabbitMQServersNextToInMemory.
- 12.5: EachOperationAndMessageHasTheInMemoryBinding.
- 12.6: EachOperationHasOneMessage.
- 12.7: EachOperationAndMessageIsDescribed.
- 12.8: DescribesItsModule - `info.description` non-blank.
- 12.11: the run shows one .NET test per JVM AsyncAPI test of `ShoppingCartsDocumentationTests`, all running and passing.
Extra test in Carts.Api.Tests:
- 12.9: ScalarListsTheShoppingCartsOpenApiDocument (the Carts OpenAPI part) changes to ScalarListsBothShoppingCartDocuments - asserts the embedded `sources` `url`s are exactly `openapi/shopping_carts.json` and `asyncapi/shopping_carts.json`.
In ECommerce.Tests:
- 12.10: ShoppingCartsAsyncApiDocumentMatchesTheJvmDocument - comparison helper finds no difference with `eventcatalog/specs/asyncapi-shopping_carts.json`.
- 11.x: all the Carts OpenAPI part tests still pass with AsyncAPI added.
- 4.1: existing Carts.Api.Tests and Carts.Tests pass unchanged.
Orders OpenAPI part (Serve the orders OpenAPI document in Orders.Api):
Module documentation tests in Orders.Api.Tests, one per JVM OpenAPI test of `OrdersDocumentationTests` (use the step 1 JVM names):
- 14.1: HasItsOwnOpenApiDocument - asserts 200, the checkout-session path is present and `/customers/{customerId}/shopping-carts/current` is absent. The exact path set is checked by 14.12.
- 14.3: TheOperationsAreNamedAfterTheCommandsAndTheViews - asserts the five operation ids on their paths and methods.
- 14.4: CancelingAnOrderIsDocumentedAsAccepted and RetryingAPaymentIsDocumentedAsAccepted - each asserts 202 exists and 200 does not.
- 14.5: ReadsAreQueriesAndChangesAreCommandsForEventCatalog - asserts `query` on both GETs and `command` on cancel, retry-payment and checkout-session.
- 14.6: TheOperationsAreTaggedWithTheirModule - asserts `tags[0].name` `Orders`, its exact description, and the tag on every operation.
- 14.7: ReadingAnOrderDocumentsItsVersionAndTheWaitForANewerOne - asserts GET order status 200 has `ETag` and content, 304 and 404 exist, and 503 has `Retry-After`.
- 14.9: AMissingOrUnavailableOrderStatusIsDocumentedAsProblemDetails (the step 1 test for order status) - asserts the 404 and 503 responses have `application/problem+json` with the five standard members and 503 keeps `Retry-After`.
- 14.13: the run shows one .NET test per JVM OpenAPI test of `OrdersDocumentationTests`, all running and passing.
Extra tests in Orders.Api.Tests:
- 14.2: NoLongerServesTheSwaggerDocument - `GET /swagger/v1/swagger.json` THEN 404.
- 14.8: no own test. The JVM orders document has no `If-Match` parameter, so the 14.12 comparison covers it.
- 14.10: ScalarListsTheOrdersOpenApiDocument - `GET /scalar/` THEN 200 and the embedded `sources` `url`s are exactly `openapi/orders.json`.
- 14.11: NoLongerServesSwaggerUiAtTheRoot - `GET /` THEN 404.
In ECommerce.Tests:
- 14.12: OrdersOpenApiDocumentMatchesTheJvmDocument - comparison helper finds no difference with `eventcatalog/specs/openapi-orders.json`.
- 4.1: existing Orders.Api.Tests pass unchanged, so the old `api/...` endpoints still work.
- extra (Orders.Api.Tests): TheOldOrderEndpointsAreNotInTheOpenApiDocument - asserts no path starts with `/api/`.
Orders AsyncAPI part (Serve the orders AsyncAPI document in Orders.Api):
Module documentation tests in Orders.Api.Tests (use the step 1 JVM names):
- 15.1: DocumentsItsInternalChannelAndItsOwnQueues - asserts the channel map equals exactly the 15.1 map.
- 15.2: HasOnlyItsOwnOperations - asserts the channel → actions map as listed in 15.2.
- 15.3: PaymentsResponsesShowsItsBindingToPaymentsResponses - asserts the `orders-payments-responses` description contains `payments-responses` and `ecommerce.order.*`; and EachQueueThatReadsAnotherChannelShowsItsBindingAndTheOthersShowNone - asserts the exact descriptions of `orders-shipments-responses` and `orders-shopping_carts-external`, and an empty or missing description on `orders-internal`.
- 15.4: OperationsAreNamedAfterTheirHandlers - asserts the operation ids include the six listed in 15.4.
- 15.5: ListsTheKafkaAndRabbitMQServersNextToInMemory.
- 15.6: EachOperationAndMessageHasTheInMemoryBinding.
- 15.7: EachOperationHasOneMessage.
- 15.8: EachOperationAndMessageIsDescribed.
- 15.9: DescribesItsModule - `info.description` non-blank.
- 15.12: the run shows one .NET test per JVM AsyncAPI test of `OrdersDocumentationTests`, all running and passing.
Extra test in Orders.Api.Tests:
- 15.10: ScalarListsTheOrdersOpenApiDocument (the Orders OpenAPI part) changes to ScalarListsBothOrderDocuments - asserts the embedded `sources` `url`s are exactly `openapi/orders.json` and `asyncapi/orders.json`.
In ECommerce.Tests:
- 15.11: OrdersAsyncApiDocumentMatchesTheJvmDocument - comparison helper finds no difference with `eventcatalog/specs/asyncapi-orders.json`.
- 4.1: existing Orders.Api.Tests and Orders.Tests pass unchanged.
```

---

## Step 4. Copy the JVM API, app-level documentation and purchase tests

```text
Use the `implement-step` skill.

What to build
This is copy work: follow the copy rule in "Rules every step keeps" of the plan; add nothing it does not name.

A developer implementing payments later finds all 21 JVM payments scenarios in Payments.Api.Tests as Ogooreck tests, skipped with a `Not implemented` reason where the stubs make them fail, so implementing payments means turning them on.

A developer implementing shipments later finds all 16 JVM shipments scenarios in Shipments.Api.Tests as Ogooreck tests, skipped where the stubs make them fail.

A developer implementing shopping carts later finds all 39 JVM shopping-cart scenarios in Carts.Api.Tests as Ogooreck tests against the new `/customers/...` routes, skipped where the stubs make them fail.

A developer implementing orders later finds all 46 JVM order scenarios in Orders.Api.Tests as Ogooreck tests, skipped where the stubs make them fail.

A reader finds the JVM documentation tests about the whole app in ECommerce.Tests: the four module descriptions differ, the docs answer the JVM questions across modules, and each API serves its UI. Publishing from the UI and the combined OpenAPI document are ported and skipped.

A developer turning on the whole purchase later finds all 28 JVM purchase scenarios in ECommerce.Tests as Ogooreck tests, ported once (not once per bus), skipped where the stubs make them fail.

Context
Payments-tests part (Port the JVM payments tests):
- JVM source: `src/test/java/io/eventdriven/ecommerce/payments/PaymentsApiTests.java` (21 tests in nested classes AuthorizingPayment 4, CapturingPayment 2, CancelingPayment 3, TimingOut 5, ExpiringAuthorization 6, SandboxCheckoutPage 1). It sends commands on the bus, lets time pass, and checks appended events, published messages, calls to the sandbox payment gateway and one HTTP page.
- Payments.Api.Tests (`Sample/ECommerce/Payments/Payments.Api.Tests`) has `PaymentsApi` (an `ApiSpecification<Program>` with the Marten plugin) and the Postgres fixture. The ported tests go next to the existing tests, in a new folder, one class per JVM nested class.
- The message records exist from step 3. Types the tests need that are not contracts are added as the smallest stubs that let the tests compile, as the spec decides: the internal events (`PaymentAuthorizationRequested`, `PaymentCaptureRequested`, `PaymentCanceled`, `PaymentCaptureFailed`, `PaymentTimedOut`, `PaymentAuthorizationExpired`), the payment id and the sandbox payment gateway go into the Payments module next to the step 3 contracts (where the JVM keeps them in main code); test-only helpers (the JVM `OutsideWorld`, a controllable clock) go into Payments.Api.Tests. Use `Microsoft.Extensions.TimeProvider.Testing` (already in `Directory.Packages.props`) for the clock. Stubs are not in the AsyncAPI document and nothing in product code calls them.
- Map the JVM steps: `send(command)` → Ogooreck `Publish(...)` (a message from another module); time passing → `Action(...)` on the fake clock; `expectAppended` → `ExpectAppended`; published external events → `ExpectPublished`; HTTP page → a request step.
- How to decide skips: write each test, run it unskipped once, then add `Skip = "Not implemented: payments module"` to each test that fails. A test that passes against the stubs stays running (5.2).
Shipments-tests part (Port the JVM shipments tests):
- JVM source: `src/test/java/io/eventdriven/ecommerce/shipments/ShipmentsApiTests.java` (16 tests: ReservingStock 4, RequestingFulfillment 5, SendingThePackage 2, DeliveringThePackage 2, ReleasingStock 3). It sends `ReserveStock`, `RequestFulfillment`, `ReleaseStock`, checks appended events and published `ShipmentFailed`, and uses the sandbox warehouse and the clock.
- Shipments.Api.Tests (`Sample/ECommerce/Shipments/Shipments.Api.Tests`) has `ShipmentsApi` and the Postgres fixture.
- Message records exist from step 3. Smallest stubs, as the spec decides: internal events (`FulfillmentRejected`, `FulfillmentRequested`, `PackageWasDelivered`, `ProductWasOutOfStock`, `StockReleased`), the shipment id and the sandbox warehouse go into the Shipments module next to the step 3 contracts; test-only helpers (outside world, fake clock with `Microsoft.Extensions.TimeProvider.Testing`) go into Shipments.Api.Tests.
- Same mapping and skip procedure as the payments-tests part, with `Skip = "Not implemented: shipments module"`.
Cart-tests part (Port the JVM shopping-cart tests):
- JVM source: `src/test/java/io/eventdriven/ecommerce/shoppingcarts/ShoppingCartsApiTests.java` (39 tests: AddingProductItem 5, RemovingProductItem 8, CheckingOut 11, GettingCart 6, CartPages 8, ReceivingMessages 1). It calls the HTTP endpoints with `If-Match` and ETags, checks responses and published `ShoppingCartCheckedOut`, and opens shop pages.
- Carts.Api.Tests (`Sample/ECommerce/Carts/Carts.Api.Tests`): `ApiFixture`, `ShoppingCartsApplicationFactory`, `ApiTest` base class in `ApiTest.cs`; request helpers in `ShoppingCarts/ShoppingCartsApi.cs` (old routes). Add request helpers for the new routes in a new file; do not change the old helpers.
- The endpoints and request/response records exist from step 3, `ShoppingCartCheckedOut` from step 3. Smallest stubs, as the spec decides: the JVM `ChangeablePrices` and `DemoProducts` (main code in the JVM) go into the Carts module next to the new contracts; test-only helpers (outside world, fake clock) go into Carts.Api.Tests.
- Skip reason: `Not implemented: shopping carts module`. Same skip procedure as the payments-tests part.
Order-tests part (Port the JVM order tests):
- JVM source: `src/test/java/io/eventdriven/ecommerce/orders/OrdersApiTests.java` (46 tests: CancellingOrder 4, ReceivingMessages 1, RetryingOrderPayment 3, PayingNow 7, GettingCustomerOrders 2, GettingOrderStatus 10, OrderPages 17, OrderGauges 2). It calls the order endpoints, receives `ShoppingCartCheckedOut`, `PaymentFailed` and other messages, checks published `AuthorizePayment` and `ReleaseStock`, opens order pages and reads gauges.
- Orders.Api.Tests (`Sample/ECommerce/Orders/Orders.Api.Tests`): `OrdersApi` spec and the Postgres fixture.
- The endpoints and records exist from step 3, Orders' message copies from step 3. The JVM test also uses other modules' types that Orders has no copy of (`Payment` id, `Shipment` id, `ShipmentRequests`, `ShoppingCart` id, `SandboxPaymentGateway`). Modules do not reference each other, so these smallest stubs go into Orders.Api.Tests. Orders' own internal types the tests need go into the Orders module next to the step 3 contracts.
- Skip reason: `Not implemented: orders module`. Same skip procedure as the payments-tests part.
App-level part (Port the app-level JVM documentation tests):
- JVM source: `ECommerceDocumentationTests.java` after step 1, which keeps only the app-level tests (criterion 2.3).
- ECommerce.Tests references all four APIs from step 3, with one spec per API.
- `EachToolsQuestionIsAnsweredByTheDocs` reads `eventcatalog/domains/orders/services/orders-service/index.mdx`, `domains/shipments/services/shipments-service/index.mdx` and `domains/payments/ubiquitous-language.mdx`: link these copied catalog files into the test output, as step 3 links `specs`.
- The publishing tests use `Shipment` id and `ConfirmPackageSent` from the Shipments module (step 3 and the shipments-tests part). Skip reason: `Not implemented: publishing from the AsyncAPI UI`. The combined-document test: `Not implemented: no combined OpenAPI document; each API serves its own`.
Purchase part (Port the JVM purchase tests):
- JVM source: `src/test/java/io/eventdriven/ecommerce/PurchaseTests.java` (abstract, 28 tests). It adds a product to the cart, checks out, and follows the order through payment and shipment, using the sandbox payment gateway, the sandbox warehouse, message faults (`MessageFaults`, `FaultyMessageBus`, `HeldMessages`), `OrderFacade` and the clock. The per-bus subclasses and `DurablePurchaseTests` are out of scope.
- ECommerce.Tests references all four APIs, with the `carts`, `orders`, `payments` and `shipments` aliases and one spec per API.
- Port each scenario as the JVM writes it (Q12, Q18), against the stub endpoints and messages that step 3 added: every JVM step goes to the API that owns it (cart requests to Carts.Api, order requests to Orders.Api, messages to the module that receives them) and every JVM expectation is checked on the API that produces it. Do not replace another module's part with a faked message. The tests fail against the stubs and are skipped; each starts passing when the behaviour it covers is implemented and its skip is removed.
- Smallest stubs, as the spec decides: test-only helpers (message faults, held messages, outside world, fake clock) go into ECommerce.Tests; module types the JVM keeps in main code go into their module if an earlier step has not added them.
- Skip reason: `Not implemented: purchase`. Same skip procedure as the payments-tests part.

Similar code
Payments-tests part (Port the JVM payments tests):
- `.agents/skills/ogooreck-tests/SKILL.md` (messages from other systems, time, expectations).
- Existing tests in `Sample/ECommerce/Payments/Payments.Api.Tests/Payments/`.
Shipments-tests part (Port the JVM shipments tests):
- The payments-tests part's ported payments tests.
Cart-tests part (Port the JVM shopping-cart tests):
- `Sample/ECommerce/Carts/Carts.Api.Tests/ShoppingCarts/AddingProduct/` and the other existing scenario folders, for HTTP steps with `If-Match`.
- The payments-tests part's ported tests.
Order-tests part (Port the JVM order tests):
- The cart-tests part's ported shopping-cart tests (HTTP plus messages).
- Existing tests in `Sample/ECommerce/Orders/Orders.Api.Tests/Orders/`.
App-level part (Port the app-level JVM documentation tests):
- Step 3's ECommerce.Tests fixtures and module documentation tests.
Purchase part (Port the JVM purchase tests):
- The cart-tests and order-tests parts' ported tests.

Blocked by
Step 3

Acceptance criteria
- 8.1. GIVEN the JVM `PaymentsApiTests` (21 tests) WHEN they are ported THEN `Payments.Api.Tests` has 21 Ogooreck tests with the same scenarios.
- 10.1. GIVEN the JVM `ShipmentsApiTests` (16 tests) WHEN they are ported THEN `Shipments.Api.Tests` has 16 Ogooreck tests with the same scenarios.
- 13.1. GIVEN the JVM `ShoppingCartsApiTests` (39 tests) WHEN they are ported THEN `Carts.Api.Tests` has 39 Ogooreck tests with the same scenarios.
- 16.1. GIVEN the JVM `OrdersApiTests` (46 tests) WHEN they are ported THEN `Orders.Api.Tests` has 46 Ogooreck tests with the same scenarios.
- 17.1. GIVEN the JVM `ECommerceDocumentationTests` after criterion 2.3 WHEN its tests are ported THEN `ECommerce.Tests` has one test per JVM test with the same scenario, using each module's API.
- 17.2. GIVEN the four documents WHEN a reader reads `info.description` THEN each is non-blank AND the four are different.
- 17.3. GIVEN the copied EventCatalog pages and Orders.Api's documents WHEN a reader asks the JVM `AnsweringFromTheDocsOnly` questions THEN the orders service page says it receives `PaymentFailed`, the shipments service page names the `shipments` team as owner, the payments ubiquitous language has `Capture`, the `orders-payments-responses` channel is ``Bound to `payments-responses` with `ecommerce.order.*`.``, AND the orders OpenAPI document has response 202 on `POST .../cancel`.
- 17.4. GIVEN each of the four APIs is running WHEN a person opens `/scalar/` THEN it answers 200; this is the .NET form of the JVM tests that the AsyncAPI UI and Swagger UI are served.
- 17.5. GIVEN the JVM tests of publishing from the AsyncAPI UI WHEN they are ported THEN they are skipped by criterion 5.1, because publishing from the UI is out of scope.
- 17.6. GIVEN the JVM test of the combined `/v3/api-docs` document WHEN it is ported THEN it is skipped by criterion 5.1, because .NET serves one document per API and no combined one.
- 18.1. GIVEN the JVM abstract `PurchaseTests` (28 tests) WHEN they are ported THEN `ECommerce.Tests` has 28 Ogooreck tests with the same scenarios, ported once and not once per bus.
- 4.1. GIVEN the existing tests in `Carts.Api.Tests`, `Carts.Tests`, `Orders.Api.Tests`, `Orders.Tests`, `Payments.Api.Tests`, `Payments.Tests`, `Shipments.Api.Tests` and `Shipments.Tests` WHEN they run after this change THEN they all pass without changes to their scenarios. (Protects existing behaviour.) (Payments.Api.Tests and Payments.Tests)
- 5.1. GIVEN all ported tests WHEN the CI-equivalent run executes them THEN none fails, AND every ported test that would fail against the stubs is skipped with a reason that starts with `Not implemented`.
- 5.2. GIVEN a ported test that passes against the stubs WHEN the CI-equivalent run executes it THEN it runs and is not skipped.
- 5.3. GIVEN the ported documentation tests that check the generated documents (groups 7, 9, 11, 12, 14, 15 and 17) WHEN they run THEN they run and pass, not skipped, except the ones criterion 17.5 and 17.6 name, and the port of the JVM test that checks the real error body of a cart endpoint (it calls a stub endpoint, so it is skipped as `Not implemented` until the endpoint is implemented, Q19).

Tests
Payments-tests part (Port the JVM payments tests):
- 8.1: one ported test per JVM test in `PaymentsApiTests`, 21 in all, named after the JVM method in PascalCase (for example `AuthorizePayment_RecordsTheRequestAndAsksTheProviderForNothing_UntilTheCustomerPays`), grouped in classes AuthorizingPayment (4), CapturingPayment (2), CancelingPayment (3), TimingOut (5), ExpiringAuthorization (6) and SandboxCheckoutPage (1). Each has the JVM Given steps (the `requestedPayment`, `authorizedPayment`, `capturedPayment` scenarios built from the same commands and values: amount 62.5, payment validity 24 hours, authorization validity 7 days, a new order URN per test), the JVM When step, and asserts what the JVM test asserts.
- 5.1: the test run reports 21 tests in the new classes; every skipped one has a reason starting with `Not implemented`; none fails.
- 4.1: the existing Payments.Api.Tests pass unchanged.
- extra: none. The step adds no behaviour; the stubs exist only so the tests compile.
Shipments-tests part (Port the JVM shipments tests):
- 10.1: one ported test per JVM test in `ShipmentsApiTests`, 16 in all, named after the JVM method in PascalCase, grouped in classes ReservingStock (4), RequestingFulfillment (5), SendingThePackage (2), DeliveringThePackage (2) and ReleasingStock (3), each with the JVM Given / When / Then, the same values, and the JVM assertions.
- 5.1: the run reports 16 tests in the new classes; every skipped one has a reason starting with `Not implemented`; none fails.
- 4.1: the existing Shipments.Api.Tests pass unchanged.
- extra: none. The step adds no behaviour.
Cart-tests part (Port the JVM shopping-cart tests):
- 13.1: one ported test per JVM test in `ShoppingCartsApiTests`, 39 in all, named after the JVM method in PascalCase, grouped in classes AddingProductItem (5), RemovingProductItem (8), CheckingOut (11), GettingCart (6), CartPages (8) and ReceivingMessages (1), each with the JVM Given / When / Then (same product, quantity and price values, a new customer id per test) and the JVM assertions (statuses, ETags, bodies, `Location`, published messages).
- 5.1: the run reports 39 tests in the new classes; every skipped one has a reason starting with `Not implemented`; none fails.
- 4.1: the existing Carts.Api.Tests pass unchanged.
- extra: none. The step adds no behaviour.
Order-tests part (Port the JVM order tests):
- 16.1: one ported test per JVM test in `OrdersApiTests`, 46 in all, named after the JVM method in PascalCase, grouped in classes CancellingOrder (4), ReceivingMessages (1), RetryingOrderPayment (3), PayingNow (7), GettingCustomerOrders (2), GettingOrderStatus (10), OrderPages (17) and OrderGauges (2), each with the JVM Given / When / Then, the same values, and the JVM assertions (statuses, bodies, headers, published messages, gauge values).
- 5.1: the run reports 46 tests in the new classes; every skipped one has a reason starting with `Not implemented`; none fails.
- 4.1: the existing Orders.Api.Tests pass unchanged.
- extra: none. The step adds no behaviour.
App-level part (Port the app-level JVM documentation tests):
In ECommerce.Tests, one per JVM test left in `ECommerceDocumentationTests` after step 1 (use those names):
- 17.1: the run shows one .NET test per JVM test of the app-level class.
- 17.2: EachDocumentDescribesItsModuleDifferently - asserts the four `info.description` values (from each API's `/asyncapi/{name}.json`) are non-blank and four distinct.
- 17.3: EachToolsQuestionIsAnsweredByTheDocs - asserts the orders service page's text after `receives:` contains `io.eventdriven.ecommerce.payments.external.PaymentExternalEvent.PaymentFailed`, the shipments service page matches `owners:\s+- shipments`, the payments ubiquitous language contains `name: Capture`, Orders.Api's `orders-payments-responses` description is exactly ``Bound to `payments-responses` with `ecommerce.order.*`.``, AND Orders.Api's OpenAPI document has response 202 on POST `.../cancel`.
- 17.4: the UI tests (JVM AsyncAPI UI and Swagger UI) - assert `GET /scalar/` answers 200 on each of the four APIs.
- 17.5: TheUiCanPublishOnTheInMemoryBus, AMessagePublishedFromTheUiReachesTheBus, AMessagePublishedFromTheUiKeepsTheIdsGivenInItsHeaders, AMessageTheBusCannotRouteIsRefusedSayingWhy (skipped) - each keeps the JVM request (route `/springwolf/plugin/x-in-memory/publish`, topic, JSON body with `type`, `payload` and `headers`) against Shipments.Api and the JVM assertions.
- 17.6: TheOpenApiDocumentDescribesTheCustomersEndpointsOnly (skipped) - keeps the JVM request to `/v3/api-docs` and its assertions.
- 5.1: skipped tests have reasons starting with `Not implemented`; none fails.
- extra: none.
Purchase part (Port the JVM purchase tests):
- 18.1: one ported test per JVM test in `PurchaseTests`, 28 in all, in one non-abstract class `PurchaseTests`, named after the JVM method in PascalCase, each with the JVM Given / When / Then, the same values (a new customer per test, shoes with quantity 2, the default unit price, payment validity 24 hours, time to pay 7 days, authorization validity 7 days) and the JVM assertions.
- 5.1: the run reports 28 tests in `PurchaseTests`; every skipped one has a reason starting with `Not implemented`; none fails.
- extra: none. The step adds no behaviour.
```

---

## Steps 5 and 6: shopping carts behaviour (Q24)

Steps 5 and 6 are copy work too. Copy the JVM shopping carts module (`EventSourcing.JVM/samples/e-commerce/src/main/java/io/eventdriven/ecommerce/shoppingcarts` and its tests) as it is: the same types, rules, messages, error texts, versions and status codes. Adjust it only to the local conventions: C# records, Marten for the event store and the read models, minimal API endpoints, Razor, Kafka through `Core.Kafka`, Ogooreck tests with the Marten and Kafka plugins. Add only what the JVM module has and these steps name. Do not port other modules, change Payments or Shipments, change Orders beyond what step 5 names, or turn on the purchase tests. If something cannot be copied as it is, stop and report it instead of inventing a solution. Do not read the JVM `workshop/**` folders.

For the carts projects, criterion 19.4 replaces 4.1: the old cart tests are deleted with the old model. 4.1 still holds for the other modules. The JVM `ShoppingCartContractTests` and `CartContractTests` (contract-registry snapshots) are not ported.

---

## Step 5. Port the shopping cart behaviour behind the cart API

```text
Use the `implement-step` skill.

What to build
A customer adds products to their current cart, removes them, reads the cart and checks it out through the four `/customers/{customerId}/shopping-carts/current` endpoints, exactly as in the JVM sample. Checking out publishes `ShoppingCartCheckedOut` to the `shopping_carts-external` Kafka topic, and Orders starts an order from it, as it did from the old `CartFinalized`. The old cart model is gone.

Context
- JVM source to copy: `shoppingcarts/ShoppingCart.java` (state, evolve, `Id` URN, `Status`), `ShoppingCartDecider.java`, `ShoppingCartCommand.java`, `ShoppingCartEvent.java`, `ShoppingCartFacade.java` (stream id `ShoppingCart-<tail>`, cart number from the count of the customer's carts, prices and `now` resolved at the edge), `ShoppingCartsController.java` (status codes, ETag and If-Match rules, `IF_MATCH_NEEDS_THE_VERSION` text, 409 with ETag on a price change, 202 with `Location: /customers/{c}/orders/{tail}`), `ShoppingCartsConfig.java` (routes: only `ShoppingCartExternalEvent.ShoppingCartCheckedOut` goes to `shopping_carts-external`, keyed by the cart id), `productitems/*`, `pricing/*`, `getcart/*` (`Cart` read model with version), `currentcart/*` (`currentOf`, `countOf`), `external/*` (summary projection and the forwarder that refuses a summary that has not reached the event's position). The JVM core helpers it uses (`io.eventdriven.core.commands.CommandHandler` with its retry on a conflict and its refusal of a negative expected version, `io.eventdriven.core.http.ConditionalRead`, `PreconditionRequiredException`, `io.eventdriven.core.projections.LongPolling`, `api.long-polling.deadline`) are copied too, as far as these endpoints use them.
- .NET today: `Sample/ECommerce/Carts`. The step 3 stubs are `Carts.Api/CurrentShoppingCarts/CurrentShoppingCartEndpoints.cs` (keep the routes, names and metadata; replace the `NotImplemented()` bodies), `Carts/CurrentShoppingCarts/` (`Cart`, `AddProductItemRequest`, `DemoProducts`) and `Carts/Messaging/` (`ShoppingCartId`, `ShoppingCartCommand`, `ShoppingCartEvent`, `ShoppingCartCheckedOut`, `ShoppingCartsMessageHandlers`). Keep these types and namespaces, because the documents and the ported tests use them; complete them from the JVM (all four events, all three commands). Put the rest in folders that follow the JVM packages.
- Delete the old model (19.4): `Carts.Api/Controllers/ShoppingCartsController.cs`, `Carts.Api/Requests/`, `Carts/ShoppingCarts/**`, the old `Carts/Pricing/` (replaced by the JVM pricing), `Carts.Api.Tests/ShoppingCarts/**`, `Carts.Tests/**` old tests and stubs, and whatever in `Program.cs` and `Config.cs` only they use. Move the skipped error-body test out of `Carts.Api.Tests/ShoppingCarts/Opening/OpenShoppingCartTests.cs` into `Carts.Api.Tests/CurrentShoppingCarts/ShoppingCartsDocumentationTests.cs`, point it at `ShoppingCartRequests.GetCart` and unskip it.
- Orders (19.6, Q25): `Orders/Orders/Orders/OrderSaga.cs` starts the order from `CartFinalized` (`Orders/Orders/ShoppingCarts/FinalizingCart/ShoppingCartFinalized.cs`, registered in `Orders/Orders/Orders/Config.cs`), delivered by the Kafka consumer in `Orders.Api/Program.cs` from the old `Carts` topic. Replace it: the consumer also reads `shopping_carts-external`, and the saga handles `Orders/Messaging/ShoppingCartCheckedOut` with the same order initialization, mapping the customer, product items and total price; delete `CartFinalized`. Leave the rest of Orders as it is.
- Marten: string stream identity, the decider appends through Marten with the expected version from If-Match where the JVM passes one. `Cart` and the customer's carts are async projections run by the daemon, as the JVM subscribes them to the store. The summaries and the forwarder run in one Marten subscription, as the JVM `subscribe("shopping-carts-external", summaries, forwarder)`: for each event it updates the summary, then forwards. The forwarder publishes through the Kafka producer and carries `traceparent`.
- Tests: `Carts.Api.Tests/ApiTest.cs` registers one `FakeTimeProvider` and the `ChangeablePrices` double (unknown products cost `DefaultUnitPrice`) in the test host, and `Time` and `ChangeablePrices` read them (Q23 point 2). Add `Ogooreck.Kafka` 1.3.0 to `Directory.Packages.props` and use its plugin next to `EventStore.Marten`; `Carts.Api.Tests/Settings.cs` adds `Core.Testing`'s `KafkaContainerFixture` next to `TestPostgres`. The test host sets the long-polling deadline to 50ms, as the JVM test config does. `ReceivingMessages` sends the command through the app's publisher, which refuses any message without a route and names its type in an `InvalidOperationException`, as the JVM bus does.

Similar code
- Marten async single-stream projections: `Sample/ECommerce/Orders/Orders/Orders/GettingOrderStatus/OrderDetails.cs`, `Sample/Helpdesk/Helpdesk.Api/Incidents/GetIncidentDetails/IncidentDetails.cs`.
- If-Match and ETag: `Core.WebApi/Headers/ETagExtensions.cs`.
- Kafka publishing: `Core.Kafka/Producers/KafkaProducer.cs`.
- Ogooreck with Marten and Kafka: `.agents/skills/ogooreck-tests/SKILL.md`, sections on plugins, `PublishingTo` and `PublishingWith`.

Blocked by
None.

Acceptance criteria
- 19.1. GIVEN the ported `ShoppingCartsApiTests` in `Carts.Api.Tests` (`AddingProductItem`, `RemovingProductItem`, `CheckingOut`, `GettingCart` and `ReceivingMessages`) WHEN they run THEN they run and pass, not skipped.
- 19.2. GIVEN the JVM tests of the shopping carts module `ShoppingCartTests`, `ProductItemTests`, `ProductItemsTests`, `RandomProductPriceCalculatorTests`, `CartsTests`, `CustomerShoppingCartsTests`, `ShoppingCartSummariesTests` and `ShoppingCartExternalEventForwarderTests` WHEN they are ported THEN `Carts.Tests` or `Carts.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass. `ShoppingCartFacadeTests` is deleted in the JVM and not ported (Q26).
- 19.7. GIVEN the JVM `core/commands/CommandHandlerTests` WHEN the tests of what the copied `Core.Marten` `CommandHandler` does are ported THEN `Marten.Integration.Tests/Commands/CommandHandlerTests` has one test per JVM test with the same scenario, the competing writer being a Marten session listener, AND they run and pass. The JVM tests of spans, metrics and continuing a trace are not ported, because the .NET handler has none of them (Q26).
- 19.3. GIVEN the JVM `ShoppingCartsDocumentationTests.theRealErrorBodyMatchesTheDocumentedOne` WHEN its .NET port runs THEN it runs and passes, not skipped.
- 19.4. GIVEN the old cart model (the `api/Carts` endpoints, the `ShoppingCart` aggregate with Open, Confirm and Cancel, its projections, `CartFinalized`) WHEN this group is done THEN it and its tests are deleted.
- 19.5. GIVEN the six document comparison tests in `ECommerce.Tests` WHEN they run after this group THEN they still pass.
- 19.6. GIVEN a customer checked out a cart WHEN Orders reads `ShoppingCartCheckedOut` from the `shopping_carts-external` Kafka topic THEN the existing order saga starts an order, as it did from `CartFinalized` (Q25).
- 4.1 for Orders (except the `CartFinalized` start that 19.6 replaces), Payments and Shipments; 5.1 and 5.2.

Tests
- 19.1: the 31 tests of the five nested classes, with `Skip` removed and scenarios unchanged - assert the JVM responses, ETags, appended and published messages.
- 19.2: the JVM tests listed above, ported one to one: `ShoppingCartTests`, `ProductItemTests`, `ProductItemsTests` and `RandomProductPriceCalculatorTests` (including the concurrent case) in `Carts.Tests`, without a database; `CartsTests`, `CustomerShoppingCartsTests` and `ShoppingCartSummariesTests` in `Carts.Api.Tests` against Marten, asserting through the same queries as the JVM (`get`, `currentOf`, `countOf`); `ShoppingCartExternalEventForwarderTests` in `Carts.Api.Tests` against Marten.
- 19.7: the 12 JVM `CommandHandlerTests` of folding, appending, client versions, conflict retries, the stream-start collision and reading, with the same `Counter` decider and the JVM names in PascalCase. Versions follow Marten (first event 1, no stream 0). A store-level `IDocumentSessionListener` appends the competing event in `BeforeSaveChangesAsync`, as the JVM `CompetingWriterEventStore` does before the append.
- 19.3: `TheRealErrorBodyMatchesTheDocumentedOne` - asserts 404, `application/problem+json`, `title`, `status`, `detail`, no `null` field.
- 19.4: no test; the old files are gone and the build passes.
- 19.5: the existing `JvmDocumentsComparisonTests`, unchanged.
- 19.6: in `Orders.Api.Tests`, `CheckedOutCart_StartsAnOrder` - publishes `ShoppingCartCheckedOut` (one product, quantity 2, unit price 50, total 100) and asserts the order the existing saga initializes, with the customer, the product items and the total, through the existing Orders API or appended events.
- The `CartPages` tests stay skipped until step 6.
```

---

## Step 6. Port the shop pages

```text
Use the `implement-step` skill.

What to build
A customer logs in, opens the products page, adds a product, sees the cart page, removes a product, checks out and logs out through HTML forms, exactly as in the JVM sample.

Context
- JVM source to copy: `shop/ShopPages.java` (`/shop`, login, logout, the login cookie and the layout data from `shop.grafana-url`, `shop.eventcatalog-url` and the logged-in customer), `templates/shop/login.html`, `shop/DemoProducts.java` as far as the pages use it beyond the existing `DemoProducts`, the tests `shop/ShopPagesTests.java` with its helpers `ShopRequests`, `ShopVisitor` and `Customer`; and `shoppingcarts/ShoppingCartPages.java` (routes under `/shop`, redirects, flash messages, the written-version wait with `LongPolling.retryUntil`), templates `src/main/resources/templates/shoppingcarts/products.html`, `shoppingcarts/cart.html` and the shared `shop/fragments.html` (layout, which loads the htmx script). The header keeps every JVM link (Q25), including Swagger UI, Springwolf, `/sandbox/*` and `/developer-tools`, whose pages are not ported. The checkout redirect goes to `/shop/customers/{c}/orders/{tail}`; that page belongs to orders and is not part of this step. `ShopInBrowserTests` is not ported (Q25).
- .NET today: Carts.Api after step 5; `Carts/CurrentShoppingCarts/DemoProducts.cs` holds the demo products.
- Razor in Carts.Api (Q24): an MVC controller with Razor views, as the JVM Spring controller with Thymeleaf templates. Like the JVM forms, they carry no antiforgery token, so the copied tests post plain forms. The cart pages have no `hx-` attributes; the layout loads htmx as the JVM one does, from `htmx.min.js` served as a static file in `wwwroot`, and links `css/shop.css`, copied from the JVM `static/css/shop.css`. Htmx.Net is used where a page has `hx-` attributes, so it is not needed in this step. Flash attributes become TempData.

Similar code
- The step 5 endpoints and the shopping cart facade for the actions.
- `Carts.Api.Tests/CurrentShoppingCarts/ShoppingCartRequests.cs` for the form posts the tests send.

Blocked by
Step 5.

Acceptance criteria
- 20.1. GIVEN the ported `CartPages` tests in `Carts.Api.Tests` WHEN they run THEN they run and pass, not skipped.
- 20.2. GIVEN the JVM templates `shoppingcarts/products.html`, `shoppingcarts/cart.html` and the shared `shop/fragments.html` WHEN they are ported THEN Carts.Api renders them as Razor pages with the same content, forms and links, AND a page that uses htmx in the JVM uses Htmx.Net.
- 20.3. GIVEN the JVM `ShopPages` (login, logout and the layout data: customer name, Grafana and EventCatalog URLs from config) and its `ShopPagesTests` (12 tests) WHEN they are ported THEN Carts.Api serves them, the header keeps every JVM link, AND the 12 tests run and pass (Q25).
- 19.5, 4.1 for Orders, Payments and Shipments; 5.1 and 5.2.

Tests
- 20.1: the 8 `CartPages` tests with `Skip` removed and scenarios unchanged - assert the HTML content and the redirects.
- 20.2: covered by the 8 tests through the rendered HTML.
- 20.3: the 12 `ShopPagesTests`, ported one to one into `Carts.Api.Tests/Shop/` with the same scenarios, including `TheHeaderShowsWhoIsLoggedInAndHowToLogOut` and `TheHeaderLinksTheOrdersAndTheDeveloperTools`.
```

---

## Step 7. Set Kafka up as in the JVM (Q26)

```text
Use the `implement-step` skill.

What to build
A developer runs the sample and its tests against a broker that creates no topics by itself. Each app declares its topics at startup, and every message is keyed by the entity id the JVM routes by, with its type in a header. This is a separate pull request from steps 5 and 6.

Context
- JVM source: `docker-compose.yml` (`KAFKA_AUTO_CREATE_TOPICS_ENABLE=false`), `src/test/java/io/eventdriven/testing/TestDatabases.java` (the same for the test broker), `core/messaging/kafka/KafkaMessageBus.java` (declares channels, keys records by `RoutingTarget.key()`, writes the type to the `TYPE_ID` header) and `KafkaVersionedMessageConverter.java` (reads the type from that header), `ShoppingCartsConfig.java` (checkouts keyed by `Urns.routingKeyOf(cartId)`), and the tests `KafkaMessageBusTests.brokerDoesNotCreateATopicThatAProducerSendsToWithoutDeclaringIt` and `publishToAnUndeclaredChannelFailsAndCreatesNoTopic`.
- .NET today: the root `docker-compose.yml` Kafka (`confluentinc/confluent-local`) leaves auto-create on; `Core.Testing/Fixtures/KafkaContainerFixture`; `Core.Kafka/Producers/KafkaProducer.cs` keys each message by its type name and `Core.Kafka/Consumers/KafkaConsumer.cs` reads the type from the key; `Core.Testing/TestWebApplicationFactory.cs` replaces the producer and the consumer for every host.
- Consumers of `Core.Kafka`: ECommerce, Helpdesk, Helpdesk.Wolverine and MeetingsManagement. Each must keep passing.

Acceptance criteria
- 21.1, 21.2, 21.3, 21.4; 5.1 and 5.2.

Tests
- 21.1 and 21.2: the two JVM `KafkaMessageBusTests` ported into `Core.Kafka.Tests`.
- 21.3: a `Core.Kafka.Tests` test that publishes a message and reads its key and type header from the topic; the Carts checkout test asserts the cart id as the key.
- 21.4: the module API tests keep their replacements; `ECommerce.Tests` hosts keep real Kafka. No purchase test is turned on by this step.
```

## Not planned yet

- 22.1 (the Shipments call): planned and tested with the step that implements Shipments (Q26).
