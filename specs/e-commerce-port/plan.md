# Plan: E-commerce port, step 1: the same API contracts as the JVM sample

Revision: 17. Steps 1 to 7 are built from spec r11 and are done. Steps 8 to 11 are built from spec r18 and cover the messaging milestone (groups 23 to 33). 33.6 is ported in step 11 and stays skipped until the Aspire and Grafana discussion sets up Grafana. r14 applies the resolutions of `reviews/20261206T220408_plan_r13_review.md`. r16 merges the payments, shipments and orders steps into step 11. r17 moves the `Messaging:Bus` switch into `Core` and makes a module declare another module's channel it publishes to, checked at start and never created (spec r18, 24.1, 25.4). r18 moves step 10, the JVM work, to the very end: after step 11 and the alignment listed in "Not planned yet", including Aspire, Grafana and the workshop (Oskar: "move step 10 at the very end, so after all alignment here (including aspire, workshop etc)").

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

## Steps 8 to 11: the messaging milestone (spec r16, groups 23 to 33)

These steps are copy work too. Port the JVM messaging core (`EventSourcing.JVM/samples/e-commerce/src/main/java/io/eventdriven/core/messaging`, `core/processing/MessageProcessor.java`, `core/eventstore/faults/SubscriptionFaults.java`) and the JVM payments, shipments and orders modules (`ecommerce/payments`, `ecommerce/shipments`, `ecommerce/orders`) as they are: the same types, rules, messages, routes, error texts and status codes. Adjust them only as the spec's "A port, the .NET way" says: DI registrations instead of Spring beans, hosted services instead of lifecycle beans, `Activity` and `Baggage` instead of Micrometer tracing, Polly for retries, Marten for the event store and the read models, minimal API endpoints, Razor, Ogooreck tests. Add only what the JVM has and these steps name. Do not design new abstractions. If something cannot be copied as it is, stop and report it instead of inventing a solution. Do not read the JVM `workshop/**` folders, any `workshop/**/SOLUTION.md` or `src/main/java/io/eventdriven/ecommerce/workshop/Scenarios.java`.

Each step keeps these rules:

- 4.1 holds for every module until its own group deletes its old code and tests (30.4, 31.3, 32.5). The other samples' existing tests pass unchanged (29.1), except the HotelManagement test that 28.2 changes.
- A ported test is skipped only while the code it tests does not work. The step that makes the code work removes the `Skip` and keeps the scenario (open-decisions Q8). A test that needs a check Ogooreck cannot make yet runs with the closest check, and `todo.md` keeps the exact check for after Ogooreck issues 51, 52 and 53 (33.5).
- Every step ends with the CI-equivalent run from `AGENTS.md`. From step 9 on, the Kafka and RabbitMQ Compose services the tests use are running.
- Step 10 is JVM work and runs last, after step 11 and the alignment listed in "Not planned yet"; it blocks no .NET step (spec "JVM changes"). Step 11 does not wait for any JVM result: where it needs one, such as the JVM Payments OpenAPI document, `todo.md` keeps the part that needs it until step 10 lands.

Where a step delivers only part of a criterion, it copies the whole criterion and says which part it delivers. Group 23 starts with the renames in their own pull request, as the spec decides. The brokers and fixtures of 25.5 come with step 9, and the purchase tests use them in step 11. 30.3 has a JVM part (step 10) and a .NET part (step 11). 33.6 is ported in step 11 and runs once Grafana is set up (see "Not planned yet").

32.9 is already met: step 5 ported `LongPollingTests` (3 tests) and `ConditionalReadTests` (4 JVM tests, plus 2 .NET-only edge cases) into `Core.Tests/Projections` and `Core.Tests/Http`, and they run in CI. No step repeats it.

### Terms for steps 8 to 11

- **Bus**: one class per transport that implements `IMessageBus`, `IEventBus` and `ICommandBus`, registered once in DI under all three, as the JVM `MessageBus` with `InMemoryMessageBus`, `KafkaMessageBus` and `RabbitMQMessageBus`.
- **Transport**: in-memory (in `Core`), Kafka (in `Core.Kafka`) or RabbitMQ (in the new `Core.RabbitMQ`). `Core` owns the `Messaging:Bus` switch: it reads the setting and picks among the transports the app registered, with `kafka` as the default. `Core.Kafka` and `Core.RabbitMQ` register their transports into it, and `Core` references neither. Apps register the transports they can run on and call the switch once; they do not copy it (24.1).
- **Declarations**: what a module registers, as the JVM beans: channels (`MessageChannel`), routes from a message type to a channel and key (`MessageRoutes`) and type names (`MessageMapping`). What an app listens to is declared when it registers a broker, in that broker's terms: on RabbitMQ its own queues bound to an exchange with a routing pattern; on Kafka its own consumer groups on a topic with a key pattern; the in-memory bus has no queues (25.1). The owner of a channel declares only its exchange or topic; each reader declares and binds its own queue or consumer group; a module that sends to another module routes to that module's published address with the URN key and declares that address only as a channel it publishes to, which the bus never creates: publishing to it fails until the owner creates it (25.4) (spec r24 "Who declares what").
- **Route opt-out**: `Messaging:InMemory:Routes=none`, set only by the single-process samples of 24.7. Their in-memory bus delivers each message to the handlers of its type, as today's `EventBus`, and they subscribe handlers without a queue. Everywhere else a missing route fails.
- **Store subscriptions**: the Marten and KurrentDB subscriptions call their handlers directly, as the JVM event store subscriptions; the bus carries only explicit messages (29.5).
- **Handlers**: `services.AddEventHandler<TEvent, THandler>()` and `services.AddCommandHandler<TCommand, THandler>()`, sugar over `AddMessageHandler<TMessage, THandler>()`, by message type for the whole app (spec r24, 27.1; this replaces open-decisions Q15's `Subscribe<TMessage, THandler>(queue)`). Registering a whole projection or saga at once is a follow-up (`to-discuss.md` 19).
- **Type mapper**: the app's own `EventTypeMapper` instance, registered in DI, not `EventTypeMapper.Instance`.
- **Module API tests**: the `*.Api.Tests` projects. They run their app on the in-memory bus with the app's declarations (33.4). The in-memory Ogooreck plugin in `Core.Testing` records what the app publishes, and hands a message that another module would send to the app's handlers of its type, as the broker would deliver it through the app's queue or consumer group, for example `PaymentAuthorized` to Orders' saga. End-to-end tests (`ECommerce.Tests`) run on Kafka and RabbitMQ only.

---

## Step 8. Rename the envelope to the JVM names

```text
Use the `implement-step` skill.

What to build
A developer reading Core finds one envelope for every message under the JVM names: `MessageEnvelope<T>`, `IMessageEnvelope` and `MessageMetadata`, with the payload in `Message` and the id in `MessageId`. Nothing else changes. This is its own pull request, before any other messaging work (open-decisions Q7).

Context
- In progress on branch `e-commerce-message-envelope`: `Core/Events/EventEnvelope.cs` is replaced by `Core/Events/MessageEnvelope.cs`, `Core.Kafka/Events/EventEnvelopeExtensions.cs` by `MessageEnvelopeExtensions.cs`, and the users in Core, Core.Kafka, Core.KurrentDB, Core.Marten, Core.ElasticSearch, Core.EntityFramework, Core.Scheduling, Core.Testing and the samples are being renamed. Finish the renames, including `Data` to `Message` and `EventId` to `MessageId`, and the READMEs that show the changed code.
- Leave alone the workshops' and the EventsVersioning sample's own envelope and metadata types (23.5).

Similar code
The branch's finished renames.

Blocked by
None.

Acceptance criteria
- 23.1. GIVEN Core's envelope WHEN a developer reads it THEN the types are `MessageEnvelope<T>`, `IMessageEnvelope` and `MessageMetadata`, the envelope's payload is `Message`, AND the metadata's id is `MessageId`.
- 23.5. GIVEN the workshops and the EventsVersioning sample WHEN this group is done THEN their own envelope and metadata types are unchanged.

Tests
- 23.1: no new test; the root solution builds and every existing test passes with the renamed types.
- 23.5: no new test; `git diff` shows no change under `Workshops/` or `Sample/EventsVersioning/`.
```

---

## Step 9. One bus with three transports for every sample

```text
Use the `implement-step` skill.

What to build
A developer of any sample that uses Core's buses publishes events and sends commands through one bus, ported from the JVM, and picks its transport in configuration: in-memory, Kafka or RabbitMQ. Each app declares its channels, queues, routes and type names, and subscribes its handlers per queue and message type; the single-process samples opt out of routes and keep delivering by type. Publishing a message without a route, or to a channel the app does not declare, fails with the JVM messages; a channel of another module that the app publishes to is checked at start and never created. Store subscriptions call their handlers directly, so saved events no longer go through the bus. Every message carries the JVM metadata. On Kafka and RabbitMQ the bus declares its topics, or its exchanges and queues, before the app takes requests, keys each message by its route, sends its type and id in headers, and retries a failing handler with the JVM back-off before dead-lettering it; the in-memory bus does not retry, and store subscriptions retry a failing event. `EventBus`, `InMemoryCommandBus`, `IExternalEvent`, `EventBusDecoratorWithExternalProducer`, `IExternalEventProducer`, `KafkaConsumer`, `EventBusBatchHandler` and the async command bus are gone, and the module API tests run on the in-memory bus.

Context
- JVM source to copy:
  - Bus core: `core/messaging/MessageBus.java`, `MessageRouter.java`, `MessageRoutes.java`, `RoutingTarget.java`, `RoutingPattern.java`, `MessageChannel.java`, `MessageQueue.java`, `MessageEnvelope.java`, `MessageMetadata.java`, `MessageSource.java`, `MessageContext.java`, `MessageValues.java`, `UnreadableMessageException.java`, `MessageFailureStrategy.java`, `ConsumersPerQueue.java`, `versioning/*` (`MessageTypeMapper`, `MessageMapping`, `MessageTransformer`, `MessageSerializer`), `faults/FaultyMessageBus.java`, `faults/MessageFaults.java`, `core/processing/MessageProcessor.java` (one span per handler) and `core/processing/RetryBackOff.java` (as Polly).
  - Transports: `inmemory/InMemoryMessageBus.java`; `kafka/KafkaMessageBus.java` (channel topics and `<queue>-dlt` topics with 3 partitions and 1 replica; consumer groups reading the channel's topic; its queue topics and routing consumers are not ported, 25.2), `kafka/KafkaVersionedMessageConverter.java`; `rabbitmq/RabbitMQMessageBus.java`, `rabbitmq/RabbitMQVersionedMessageConverter.java`.
  - Settings: the `messaging.*` entries in `src/main/resources/application.properties` (`messaging.bus=kafka`, `messaging.kafka.publish-timeout=10s`, `messaging.rabbitmq.publish-timeout=10s`, `messaging.retry.initial-interval=1s`; the `messaging.routing.*` entries belong to the routing consumers and are not ported); the JVM `docker-compose.yml` RabbitMQ service and `src/test/java/io/eventdriven/testing/TestDatabases.java` for the test brokers.
  - Do not port `whenCaughtUp`, `use` (middleware) or `subscribe` returning the bus (24.6).
- .NET today:
  - `Core/Events/EventBus.cs` and `Core/Commands/InMemoryCommandBus.cs` accept a Polly `AsyncPolicy` in `AddEventBus` and `AddInMemoryCommandBus`, but no caller passes one, so nothing retries today. The in-memory bus does not retry: a failing handler's exception reaches the caller, as the JVM `InMemoryMessageBus` (24.2). `AddEventHandler<,>` and `AddCommandHandler<,>` in `Core/Events/Config.cs` and `Core/Commands/Config.cs` are replaced by `Subscribe<,>`. `Core/Config.cs` `AddCoreServices` stops registering the buses and `EventTypeMapper.Instance`; `Core` gets the `Messaging:Bus` switch and the in-memory transport; `Core.Kafka` and `Core.RabbitMQ` register their transports into it, and each app calls the switch once (24.1). `ICommandBus.TrySend` is deleted (27.2).
  - `Core/Events/EventTypeMapper.cs` becomes the app's injected mapper with trusted namespaces and old names with transformers (26.3, 26.4, 26.6). `Core/Events/MessageEnvelope.cs` gains correlation id, causation id and customer id, and the stream id, stream position and log position as flat fields for events read from a store (23.2); no source type and no transaction id.
  - `Core.Kafka/Producers/KafkaProducer.cs` takes the `KafkaTemplate` role: it sends to the topic and key it is given, with headers, and declares nothing. `Core.Kafka/Consumers/KafkaConsumer.cs`, `Core/Events/External/*`, `Core/Events/IExternalEvent.cs`, `Core.Testing/DummyExternalEventPublisher.cs` and `DummyExternalEventConsumer.cs` are deleted (25.7). `Core.Kafka/KafkaTopics.cs` (step 7's topic creation) is reused for declaring. Step 7's `Core.Kafka.Tests/KafkaProducerTests.cs` tests become the ported `KafkaMessageBusTests` they came from.
  - Store subscriptions (29.5): `Core.Marten/Subscriptions/MartenEventPublisher.cs` calls the `IEventHandler<T>` handlers registered for each saved event directly, with the stream source in the metadata, instead of `IEventBus.Publish`; its failures are retried as the JVM event store subscriptions retry (1 second, exponential, 3 attempts, then reported), with Marten's subscription error handling (check the API through Context7). `Core.Marten/ExternalProjections/MartenExternalProjection.cs` and `Core.ElasticSearch/Projections/ElasticSearchProjection.cs` become `IEventBatchHandler`s that the KurrentDB subscription calls, as `Core.EntityFramework/Projections/EntityFrameworkProjection.cs` already is; `Core/Events/EventBusBatchHandler.cs` is deleted. The KurrentDB serializer and event filters use the app's mapper.
  - Processors (29.6, 29.7): `Core/Events/IEventBatchHandler.cs` becomes `Core/Messaging/IMessageProcessor.cs`, as the JVM `core/processing/MessageProcessor.java`: what it handles, its kind (`processor` by default) and its name, and `Handle` over a batch of messages. `Core.KurrentDB/Subscriptions/Batch/EventsBatchProcessor.cs` gives each processor only the messages it handles, in one batch span named with the kind's verb and the processor's name, linked to each message's trace context. `MessageProcessorBatchHandler` becomes the processor of the `IEventHandler<T>` handlers, kind `processor`, which handles messages one by one as today ("handle {Message}" and "process {Handler}"). `Core.EntityFramework/Projections/EntityFrameworkProjection.cs` and `Core.Marten/ExternalProjections/MartenExternalProjection.cs` are projections: one processor per view that loads each of the batch's views once (EF in one query, Marten by id), applies each message in a span of its own under the message's trace context, linked to the batch span, and saves once. `Project<TEvent, TView>` keeps its signature and adds the event to its view's projection, so KurrentDB Carts doesn't change. `Core.ElasticSearch/Projections/ElasticSearchProjection.cs`, which no sample uses, becomes a projection the same way, indexing each message as today. The span and metric helpers go into `Core/Messaging/MessageContext.cs`, next to `Handle` and `Process`. Nothing else: no Reactor or Forwarder types until something uses them, no propagation modes, and none of the rest of Emmett's telemetry spec.
    - Tests, in `Core.KurrentDB.Tests/Subscriptions/KurrentDBSubscriptionToAllTests.cs`: a processor gets only the messages it handles; the batch span links to the trace context of each message. In `Core.EntityFramework.Tests/EntityFrameworkProjectionTests.cs`: each applied message has a span in its own trace, linked to the batch span. The existing EF, KurrentDB Carts and KurrentDB Simple ECommerce tests pass unchanged.
  - Publishers and listeners that stay on the bus (29.5): `Core.Scheduling/PassageOfTimeJob.cs`, `Core.Testing/EventListener.cs` and `TestWebApplicationFactory.cs`.
  - Async command bus (28.1, 28.2), deleted here because step 9 removes `TrySend`, `EventBus` and `InMemoryCommandBus`, which it uses: `Core/Commands/IAsyncCommandBus.cs`, `Core/Commands/CommandForwarder.cs`, `Core.Marten/Commands/MartenAsyncCommandBus.cs`, `Core.KurrentDB/Commands/KurrentDBAsyncCommandBus.cs`, the `useExternalBus` parameter in `Core.Marten/MartenConfig.cs`, `Core/Requests/ExternalCommandBus.cs` and its registration in `Core/Config.cs`, `Core.Testing/DummyExternalCommandBus.cs` and its use in `TestWebApplicationFactory.cs`, and the tests `Marten.Integration.Tests/Commands/MartenAsyncCommandBusTests.cs` and `Core.KurrentDB.Tests/Commands/KurrentDBAsyncCommandBusTests.cs`. The old Orders handlers that use `IExternalCommandBus` (`RequestPayment.cs`, `SendPackage.cs`) send through `ICommandBus` with routes. HotelManagement's `Sagas/GroupCheckouts/GroupCheckoutSaga.cs` and `Choreography/GroupCheckouts/GroupCheckoutDomainService.cs` send through `ICommandBus`, and `HotelManagement.Tests/Sagas/GroupCheckouts/GroupCheckoutSagaTests.cs` checks the sent commands through the in-memory bus (a subscribed recording handler) instead of its hand-written stub.
- New: a `Core.RabbitMQ` project next to `Core.Kafka`, with `Core.RabbitMQ.Tests`, both added to `EventSourcing.NetCore.slnx`. Pin `RabbitMQ.Client` and `Testcontainers.RabbitMq` in `Directory.Packages.props` (check the current versions through Context7). Add a `rabbitmq` service to the root `docker-compose.yml` in the `rabbitmq` and `ci` profiles, and `Core.Testing/Fixtures/RabbitMQContainerFixture.cs` that reuses it or starts a Testcontainer, as `KafkaContainerFixture` does (25.5).
- `Messaging:Bus` (24.1): `in-memory`, `kafka` or `rabbitmq`; missing means `kafka`; any other value fails the start naming it and the allowed values; a known value whose transport the app did not register fails the start naming it. `Core` reads it (24.1). The samples of 24.7 set `in-memory` and `Messaging:InMemory:Routes=none` in their `appsettings.json`.
- Channels of another module (25.4): a module declares another module's channel it publishes to, for example Orders' `payments-requests` for `AuthorizePayment`. On Kafka and RabbitMQ the bus never creates it; publishing to it fails naming it until the owner creates it, and the sender retries. On the in-memory bus the declaration only lets the route pass.
- Samples to move (29.1, each with its own `Config.cs` or `Program.cs`): `Sample/AsyncProjections/SmartHome.*`, `Sample/Tickets`, `Sample/KurrentDB/ECommerce`, `Sample/KurrentDB/Simple`, `Sample/KurrentDB/DataAnalytics/MarketBasketAnalytics`, `Sample/HotelManagement` and `Sample/MeetingsManagement`. The single-process samples opt out of routes (24.7) and keep their handlers, subscribed without a queue; their saved events reach their handlers through the store subscriptions. MeetingsManagement's two apps exchange events through the Kafka bus with routes, and its controllers call their command handlers directly (29.2). Leave `EventPipelines`, `Helpdesk`, `Helpdesk.Wolverine`, `Warehouse*` and the workshops alone (29.3). Update every README that shows the changed registrations (29.4).
- E-commerce apps: `Carts/Carts/Messaging/MessageBus.cs` becomes the `shopping_carts-external` channel, the `orders-shopping_carts-external` queue on it bound with `#` (Carts owns the channel, so it declares its readers' queues on RabbitMQ; on Kafka Orders' consumer group `orders-shopping_carts-external` reads the `shopping_carts-external` topic, 25.9), and the `ShoppingCartCheckedOut` route keyed by `RoutingKeyOf(cartId)`; the forwarder publishes through `IMessageBus`. The e-commerce apps have no `IEventHandler` for their saved events, so `MartenEventPublisher` calls nothing for them. The old Orders, Payments and Shipments handlers subscribe per queue and type, with routes for the explicit messages they publish. The old Orders subscribes its checkout handler on `orders-shopping_carts-external` and registers the stable name `shopping_carts.shopping_cart_checked_out:v1`, which the shopping carts app also registers, for its own `ShoppingCartCheckedOut` (26.4, Q18). The old Payments and Shipments external events (`PaymentFinalized`, `PaymentFailed`, `PackageWasSent`, `ProductWasOutOfStock`) get routes to their apps' channels, those apps declare the Orders queues on them, and Orders subscribes to them, so the old flow keeps working until steps 11 and 12 replace it. `Orders.Api/Program.cs`, `Payments.Api/Program.cs`, `Shipments.Api/Program.cs` and `Carts.Api/Program.cs` drop `AddKafkaProducerAndConsumer` and `AddKafkaProducer`.
- Module API tests (33.4): `TestWebApplicationFactory` sets `Messaging:Bus=in-memory` for the module test hosts; `Carts.Api.Tests/Settings.cs` drops `KafkaContainerFixture`; the `ECommerce.Tests` hosts keep Kafka (`replacesKafka: false` becomes `Messaging:Bus=kafka`). Add the in-memory Ogooreck plugin to `Core.Testing`, an `ISpecificationPlugin` (Ogooreck's `Recording(...)`, `CatchUp(...)` and `Publishing(...)`): it wraps the app's bus to record each published message with its trace context, has nothing to catch up, and hands a `Publish` step's message to the app's handlers of its type (25.1, 27.1). Carts.Api.Tests uses it instead of `Ogooreck.Kafka`; Orders.Api.Tests use it instead of `PublishingWith<IEventBus>`.
- Tests: the abstract JVM base classes `MessageBusTests`, `BrokerMessageBusTests`, `MessageFaultsTests` and `BrokerMessageFaultsTests` go to `Core.Testing`, and each transport's test project inherits them, as the JVM subclasses do. The JVM tests wait with `bus.whenCaughtUp()`, which is not ported: the Kafka and RabbitMQ tests run the bus in a small test host as Ogooreck specifications with the `Ogooreck.Kafka` or `Ogooreck.RabbitMQ` plugin, which waits for the consumers; the bus gets its Kafka consumers from DI so the plugin can wrap them. `FaultyMessageBus` and `MessageFaults` go to `Core.Testing` too and replace the placeholders in `Sample/ECommerce/ECommerce.Tests/Purchase/MessageFaults.cs`.

Similar code
- `Core/Events/EventBus.cs` for scopes and activities.
- `Core.EntityFramework/Projections/EntityFrameworkProjection.cs` and `Core.KurrentDB/Config.cs` for a batch handler the KurrentDB subscription calls directly.
- `.agents/skills/ogooreck-tests/SKILL.md` for plugins, `CatchUp(...)` and the Kafka and RabbitMQ plugins.
- `Core.OpenTelemetry` (`ActivityScope`, `TelemetryPropagator`) for spans and the trace context.
- `Core.Kafka/KafkaTopics.cs` for creating topics with the admin client; `Core.Testing/Fixtures/KafkaContainerFixture.cs` for a test broker.
- `Sample/ECommerce/Carts/Carts/Messaging/MessageBus.cs` for today's routing by type and key.

Blocked by
Step 8.

Acceptance criteria
- 23.2. GIVEN a message published through the bus WHEN a handler receives it THEN its metadata has the message id, the correlation id, the causation id, the customer id when the message belongs to a customer, the trace context, as the JVM `MessageMetadata`. GIVEN an event read by a store subscription WHEN a handler receives it THEN its metadata also has the stream id, the stream position and the log position, as flat fields, as Emmett's recorded message metadata (`streamName`, `streamPosition`, `globalPosition`); a message read from a bus has none of them, as nothing reads a broker source, and the URN in the message and the key taken from it say where it came from (25.9). There is no source type: no queue, channel or unrouted source and no append time (Oskar: "What is the value of sending the source?", "we have urn, right?", "And why do we need to have source ?!", "just check emmett metadata"). The JVM transaction id is not ported: it orders the checkpoints of the JVM PostgreSQL event store, which is Marten's job here.
- 23.3. GIVEN a message published while another message is handled WHEN the handler is retried after a failure and publishes again THEN the republished message has the same message id, derived from the handled message id, the message type and its position in the published list, as in the JVM `MessageContext`.
- 24.1. GIVEN an app WHEN it starts THEN it registers one bus that implements `IMessageBus`, `IEventBus` and `ICommandBus`, AND the transport is in-memory, Kafka or RabbitMQ as its `Messaging:Bus` setting says, `kafka` when the setting is missing. Core reads the setting and picks among the transports the app registered: the in-memory transport from `Core`, Kafka and RabbitMQ registered by `Core.Kafka` and `Core.RabbitMQ`; an unknown value fails the start naming it and the allowed values, AND a known value whose transport the app did not register fails the start naming it (Oskar, on the bus switch: "The code should be that there's a core tha tboth messaging rely on and it does the switch, why would we have umbrella on top?!").
- 24.2. GIVEN the in-memory bus WHEN a message is published or a command is sent THEN the handlers run inside the call, AND a failing handler's exception reaches the caller without a retry, as the JVM `InMemoryMessageBus`; the retry happens where the message is consumed: in the Kafka and RabbitMQ consumers (26.5) and in the store subscriptions, which retry a failing event as the JVM event store subscriptions do (`eventstore.subscriptions.retry.initial-interval=1s`, `eventstore.subscriptions.failed-after-attempts=3`) (plan r13 review, Steps-5). After the 3rd failed attempt, an event that fails for good (unreadable, or a database error that a retry cannot fix) goes to Marten's dead letters and the subscription goes on with the next event; on any other error the subscription keeps retrying the event, with the delay growing up to a cap, until the handler succeeds or the app stops, as the JVM `SubscriptionProgress.failed`; the retry uses Polly (open-decisions Q17).
- 24.3. GIVEN the Kafka or RabbitMQ bus WHEN a message is published or a command is sent THEN the call returns once the broker has accepted it, AND the handler runs later in the consumer of the queue the message reaches.
- 24.4. GIVEN `IMessageBus.Publish` on Kafka or RabbitMQ with a list of messages WHEN one of them has no route THEN none of them is sent, as the JVM Kafka and RabbitMQ buses route the whole list first; the in-memory bus routes and handles each message before the next, as the JVM `InMemoryMessageBus`.
- 24.5. GIVEN an app on the in-memory bus WHEN it publishes THEN messages reach only handlers of the same app; `ECommerce.Tests` does not use the in-memory bus (plan r13 review).
- 24.6. GIVEN the JVM core messaging tests (`MessageBusTests`, `BrokerMessageBusTests`, `MessageRouterTests`, `MessageFailureStrategyTests`, `InMemoryMessageBusTests`, `InMemoryMessageBusValuesTests`, `KafkaMessageBusTests`, `KafkaMessageBusFailureTests`, `RoutingAttemptsTests`, `RabbitMQMessageBusTests`, `RabbitMQMessageBusFailureTests`, `RabbitMQMessageBusRestartTests`, `MessageTypeMapperTests`, `MessageSerializerTests`, `MessageProcessorTests` (one span per handler that handles a message, none for a handler that does not, an error on the span of a failing handler), and the fault tests `MessageFaultsTests`, `InMemoryMessageFaultsTests`, `BrokerMessageFaultsTests`, `KafkaMessageFaultsTests`, `RabbitMQMessageFaultsTests`) WHEN they are ported THEN the Core test projects have one test per JVM test with the same scenario, against the .NET class each one tests, AND they run and pass. Tests of `whenCaughtUp`, `use` (middleware) and `subscribe` returning the bus are not ported, because the .NET bus has none of them (open-decisions Q8, Q13); thread-interrupt tests become cancelled-token tests.
- 24.7. GIVEN a sample whose messages never leave its process (Tickets, SmartHome, KurrentDB ECommerce, KurrentDB Simple ECommerce, MarketBasketAnalytics, HotelManagement) WHEN it starts with its own configuration THEN it runs on the in-memory bus and needs no broker, AND it may opt out of routes with `Messaging:InMemory:Routes=none`: the bus then delivers each message to the handlers subscribed to its type, as today's `EventBus`, and handlers are subscribed without a queue. Without that setting a message with no route fails as in 25.3. Kafka and RabbitMQ always need routes. The JVM has no such mode (plan r13 review: "then do it").
- 25.1. GIVEN a module WHEN it is registered THEN it declares its channels, its routes (for each message type: the channel and the key) and its type names, as the JVM `MessageChannel`, `MessageRoutes` and `MessageMapping`, AND what it reads in its transport's own terms: on RabbitMQ and the in-memory bus, queues bound to a channel with a routing pattern, as the JVM `MessageQueue`; on Kafka, which has no queues, consumer groups subscribed to topics (Oskar, on Kafka queues: "Kafka doesn't have queue concept and we shouldn't do it like that", "we shouldn't flat understanding of transports", "ok, let's start with first, we'll need to also adjust JVM").
- 25.2. GIVEN an app on Kafka WHEN it starts THEN, once the broker answers, every channel it declares exists as a topic, AND each of its consumer groups has a dead-letter topic `<group>-dlt`, all with 3 partitions and 1 replica. A consumer group reads its topic directly; no topic is created per reader and no consumer copies records between topics. The JVM `KafkaMessageBus`, which today gives a queue with a narrower pattern than `#` its own topic filled by a routing consumer, changes the same way (Oskar, on Kafka queues: "Kafka doesn't have queue concept and we shouldn't do it like that", "we shouldn't flat understanding of transports", "ok, let's start with first, we'll need to also adjust JVM").
- 25.3. GIVEN a message type with no route WHEN it is published THEN publishing fails with "No route for message type ...".
- 25.4. GIVEN a message routed to a channel that the app declares neither as its own nor as another module's channel it publishes to WHEN it is published THEN publishing fails with "Channel '...' of message type ... is not declared", AND no topic or exchange is created. GIVEN an app that declares another module's channel it publishes to, such as Orders' `payments-requests`, that does not exist WHEN it publishes to it on Kafka or RabbitMQ THEN publishing fails naming the channel, AND the channel is not created; the publish is retried by the subscription or handler that sent it, as for any failed publish. An app never creates another module's channel (plan r13 review, Spec-1). GIVEN an app on RabbitMQ whose queue is bound to another module's exchange that does not exist WHEN it starts THEN it creates nothing for that queue until the owner creates the exchange, then declares, binds and reads the queue; on Kafka a consumer group on another module's topic waits for the owner to create it, as before. GIVEN the broker is down WHEN an app starts THEN it starts and takes requests, AND its bus keeps trying to create its own channels; a publish waits for that within the publish timeout, then fails naming the channel. No app waits for another app to start (Oskar: "modules should only provision their own stuff", "It should wait for payments to set it up. or it should be some dedicated \"provisiioner\"", "We should allow taking requests if broker is down", "Should I build point 1 as described, including changing those three start tests? - yes").
- 25.5. (This step: the Compose services and fixtures, used by the bus tests.) GIVEN the root Compose Kafka and `KafkaContainerFixture` WHEN they start THEN the broker creates no topic by itself (21.1). GIVEN a RabbitMQ service in the root Compose file, in the `rabbitmq` and `ci` profiles as in the JVM Compose file, and a RabbitMQ fixture in `Core.Testing` that reuses it or starts a Testcontainer, as the Kafka fixture does WHEN the purchase tests and the RabbitMQ bus tests run THEN they use it.
- 25.6. GIVEN a queue on RabbitMQ or the in-memory bus bound with the pattern `#` WHEN a message reaches its channel THEN the queue gets it; GIVEN a narrower pattern such as `ecommerce.order.*` WHEN a message reaches the channel THEN the queue gets it only when the key matches (`*` one word, `#` any number), as the JVM `RoutingPattern`. On Kafka a consumer group gets every record of its topic (25.9).
- 25.7. GIVEN the samples that used `IExternalEvent`, `EventBusDecoratorWithExternalProducer`, `IExternalEventProducer` or `KafkaConsumer` WHEN this group is done THEN they declare routes instead, AND those four types are deleted.
- 25.8. GIVEN an app on RabbitMQ WHEN it starts THEN each declared channel exists as a durable topic exchange and each queue as a durable quorum queue bound to its channel's exchange with its routing pattern, before the app takes requests, AND each queue has a dead-letter exchange `<queue>-dlx` routing to a quorum queue `<queue>-dlq`, as the JVM `RabbitMQMessageBus`.
- 25.9. (This step: a consumer group reads every record of its topic; the order saga's check is step 11.) GIVEN Orders' consumer group `orders-payments-responses` on Kafka, subscribed to the `payments-responses` topic WHEN a payment reply arrives THEN Orders acts on it only when its key, taken from the reference URN, is an order's (`ecommerce.order.*`), AND skips the others, as the article's requester checks the source of a reply; the same holds for `orders-shipments-responses` on `shipments-responses` (Oskar, on Kafka queues: "Kafka doesn't have queue concept and we shouldn't do it like that", "we shouldn't flat understanding of transports", "ok, let's start with first, we'll need to also adjust JVM").
- 26.1. GIVEN a routed message WHEN it is sent to Kafka THEN its key is the route's key, AND messages with the same key keep their order.
- 26.2. GIVEN a message WHEN it is sent THEN its type name travels in the `__TypeId__` header and its message id in the `messageId` header, as the JVM `KafkaMessageBus`.
- 26.3. GIVEN a type name WHEN it is written THEN it is the message class's full name, unless the module registered an explicit name for it.
- 26.4. GIVEN a received message WHEN its type name is read THEN it resolves only to a type the reading app registered by name or whose namespace the app trusts, AND otherwise the message is unreadable. A message between apps has an explicit stable name with its version after a colon, `<writing module>.<message in snake case>:v<version>`, registered by the writing app and by every reading app (Q18).
- 26.5. GIVEN a handler on Kafka or RabbitMQ that keeps failing WHEN the message is handled THEN it is retried twice, first after 1 second and then after 2 seconds, each with up to half a second of jitter, AND then it goes to the queue's or consumer group's dead-letter destination; an unreadable message goes there at once, as the JVM `MessageFailureStrategy.retryUnlessUnreadable` with `RetryBackOff.exponential` and `messaging.retry.initial-interval=1s`.
- 26.6. GIVEN four apps in one test process WHEN each registers its type names THEN each app has its own type mapper, AND one app's names do not change another's.
- 26.7. Removed: Kafka has no routing consumers (25.2).
- 27.1. GIVEN handlers registered by message type WHEN a message is read from a RabbitMQ queue or a Kafka consumer group, or published on the in-memory bus THEN the bus calls the handlers registered for its type, AND skips a message whose type has none, as `MessageBusTests.messageWithNoSubscriberInTheQueueIsSkippedAndTheNextOneIsHandled`. Handlers must be idempotent (`to-discuss.md` 21).
- 27.2. GIVEN `ICommandBus.Send` WHEN the command has no route THEN it fails as in 25.3; `ICommandBus.TrySend` is deleted.
- 28.1. GIVEN `IAsyncCommandBus`, its Marten and KurrentDB implementations, `CommandForwarder`, the `useExternalBus` flag, and `IExternalCommandBus` with `ExternalCommandBus` and `DummyExternalCommandBus` WHEN this group is done THEN they and their tests are deleted; nothing uses them once 32.5 deletes the old Orders handlers.
- 28.2. GIVEN HotelManagement's group checkout saga and its choreography domain service WHEN they send commands THEN they use `ICommandBus`, AND `GroupCheckoutSagaTests` checks the sent commands through the in-memory bus instead of a hand-written stub.
- 29.1. GIVEN MeetingsManagement, Tickets, SmartHome, KurrentDB ECommerce, KurrentDB Simple ECommerce, MarketBasketAnalytics and HotelManagement WHEN this group is done THEN they use the bus, the single-process ones with routes opted out (24.7), AND their existing tests pass unchanged, except the HotelManagement test changed by 28.2. KurrentDB Simple ECommerce and MarketBasketAnalytics are in the list because their KurrentDB subscriptions publish through `IEventBus`.
- 29.2. GIVEN MeetingsManagement, whose two apps exchange events through Kafka WHEN this group is done THEN the events go through the Kafka bus with routes, its controllers call their command handlers directly, as the e-commerce endpoints do (27.3), so a response still follows the handling, AND its tests pass.
- 29.3. GIVEN EventPipelines (its own `EventBus` is what it teaches), Helpdesk and Helpdesk.Wolverine (their own Kafka producer, or Wolverine) and the workshops WHEN this group is done THEN they are unchanged.
- 29.4. GIVEN a sample's README WHEN it shows code that changed THEN its example is updated.
- 29.5. GIVEN `Core.Scheduling` and `Core.Testing`, which publish through or listen to `IEventBus` today WHEN this group is done THEN they use the bus through `IEventBus`, AND the samples' tests that use them pass. GIVEN the Marten and KurrentDB store subscriptions, which publish saved events through `IEventBus` today WHEN this group is done THEN they call their handlers directly, as the JVM event store subscriptions do: `MartenEventPublisher` calls the event handlers registered for the event, `MartenExternalProjection` and `ElasticSearchProjection` become batch handlers that the KurrentDB subscription calls, as `EntityFrameworkProjection` already is, and `EventBusBatchHandler` is deleted, AND the samples' tests that use them pass (plan r13 review, Spec-2 and Spec-6).
- 33.4. GIVEN the module API tests WHEN they run THEN they use the in-memory bus, with messages sent through Ogooreck into the app's bus; only `ECommerce.Tests` starts Kafka and RabbitMQ (21.4). `Carts.Api.Tests`, which starts a Kafka container today, no longer does.
- 4.1.

Tests
- In-memory, in `Core.Tests/Messaging` (24.2, 24.4, 24.6, 25.3, 25.4, 25.6, 27.1, 27.2): `MessageBusTests` (15; 24.6 excludes `runsMiddlewareAlsoForMessagesWithoutSubscribers`, `middlewareSeesAMessageWithoutARouteBeforeThePublishFails` and `subscribeReturnsTheSameBusSoWiringChains`) through `InMemoryMessageBusTests` (2 of its own; 24.6 excludes `runsMiddlewareForEveryMessageBeforeSubscribersInRegistrationOrder`), `InMemoryMessageBusValuesTests` (6) and `MessageRouterTests` (14), ported one to one, including `MessageWithNoSubscriberInTheQueueIsSkippedAndTheNextOneIsHandled`, the unrouted and undeclared-channel failures and the routing-pattern cases.
- 23.2, 23.3: the `BrokerMessageBusTests` and `InMemoryMessageBusValuesTests` cases on ids, correlation, causation and the derived id of a republished message; extra: `ASavedEventReachesAHandlerWithItsStreamAndPositions` in `Marten.Integration.Tests` - an event saved through Marten reaches a subscribed handler with the stream id and the stream and log positions.
- 24.2: extra: `AFailingHandlerFailsThePublishWithoutARetry` in `Core.Tests/Messaging` - the handler is called once and `Publish` throws its exception; extra: `ASubscriptionRetriesAFailingHandlerBeforeReportingIt` in `Marten.Integration.Tests` - a handler that fails twice then succeeds handles the event once it succeeds; one that keeps failing is reported after 3 attempts.
- 26.3, 26.4, 26.6: `MessageTypeMapperTests` (5) and `MessageSerializerTests` (11) ported; extra: `EachAppHasItsOwnTypeNames` - two mappers register different names for the same type and each resolves only its own.
- 24.6 spans: `MessageProcessorTests` (3) in `Marten.Integration.Tests`, against `MartenEventPublisher` calling several handlers - one span per handler that handles a saved event, none for a handler that does not, an error on the span of a failing handler.
- 29.5: extra: `ASavedEventReachesItsHandlerWithoutARoute` in `Marten.Integration.Tests` - an app that declares no route for a saved event still gets it in its handler. The KurrentDB ECommerce, MeetingsSearch and MarketBasketAnalytics tests cover the batch-handler projections.
- 24.7: extra: `AnAppWithRoutesOptedOutDeliversByType` and `AnAppWithoutTheOptOutFailsOnAMissingRoute` in `Core.Tests/Messaging`.
- 25.4: extra: `AnotherModulesChannelThatExistsIsPublishedToWithoutBeingCreated` and `AnotherModulesChannelThatDoesNotExistFailsTheStartNamingIt` in `Core.Kafka.Tests/Messaging` and `Core.RabbitMQ.Tests`.
- Kafka, in `Core.Kafka.Tests/Messaging` (24.3, 24.4, 25.2, 25.4, 26.1, 26.2): `BrokerMessageBusTests` (13; 24.6 excludes `aQueueThatIsNoLongerSelectedDuringTheWaitIsNotWaitedFor`) through `KafkaMessageBusTests` (12 of its own; 24.6 excludes `waitingForCatchUpFailsNamingTheGroupWhenAHandlerDoesNotFinish`), including step 7's `BrokerDoesNotCreateATopicThatAProducerSendsToWithoutDeclaringIt` and `PublishToAnUndeclaredChannelFailsAndCreatesNoTopic`, which replace `KafkaProducerTests`.
- 26.5 on Kafka: `KafkaMessageBusFailureTests` (14; 24.6 excludes `aDeadLetteredMessageLeavesTheQueueCaughtUp`) and `MessageFailureStrategyTests` (2) - retried then dead-lettered to `<queue>-dlt`, unreadable dead-lettered at once. The delays are Polly's and are not asserted on their own (open-decisions Q13).
- 25.9: extra, in `Core.Kafka.Tests/Messaging`: `AConsumerGroupReadsEveryRecordOfItsTopic`. Not ported, as Kafka has no routing consumers (25.2): `RoutingAttemptsTests`, `KafkaMessageBusTests.routingConsumerKeepsKeyTypeHeadersAndBody`, `routingConsumerWritesAResponseAfterAFailedSendBeforeTheCommit` and `aRoutingContainerFailingOnEveryAttemptIsFailed`; `BrokerMessageBusTests.aQueueBoundToAChannelDeclaredByALaterModuleGetsItsMessages`, which binds a narrower pattern, moves to `RabbitMQMessageBusTests`.
- RabbitMQ, in `Core.RabbitMQ.Tests` (24.3, 24.4, 25.4, 25.8): `BrokerMessageBusTests` (13) through `RabbitMQMessageBusTests` (7 of its own; 24.6 excludes `waitingForCatchUpFailsNamingTheQueueWhenAHandlerDoesNotFinish`); 26.5 on RabbitMQ: `RabbitMQMessageBusFailureTests` (13; 24.6 excludes `aDeadLetteredMessageCountsAsCaughtUp`) - retried then dead-lettered to `<queue>-dlq`, unreadable dead-lettered at once; `RabbitMQMessageBusRestartTests` (1).
- 24.6 faults: `MessageFaultsTests` (8) through `InMemoryMessageFaultsTests` (1), `BrokerMessageFaultsTests` (2) through `KafkaMessageFaultsTests` (1) and `RabbitMQMessageFaultsTests` (1).
- 24.1: extra, next to the switch and the transports, as the JVM `ECommerceSettingsTests` cover its switch: in `Core.Tests/Messaging`, `AMissingBusSettingSelectsKafka` (fails naming `kafka` as not registered when only in-memory is), `AnInMemoryBusSettingSelectsTheInMemoryBus`, `AnUnknownBusSettingFailsTheStartNamingItAndTheAllowedValues`; in `Core.Kafka.Tests/Messaging`, `AKafkaBusSettingSelectsTheKafkaBus`; in `Core.RabbitMQ.Tests`, `ARabbitMQBusSettingSelectsTheRabbitMQBus`. Each checks that `IMessageBus`, `IEventBus` and `ICommandBus` are the same instance of the chosen bus.
- 25.5: the Kafka and RabbitMQ tests run against the Compose services in CI and Testcontainers elsewhere.
- 25.7, 28.1: no test; the deleted types are gone and the build passes.
- 28.2: `GroupCheckoutSagaTests` with the same scenarios, asserting the sent commands through the bus.
- 26.4: step 5's `CheckedOutCart_StartsAnOrder` runs again, now on the bus, with the shopping carts' type name.
- 24.7, 29.1, 29.2, 29.3, 29.5: the samples' existing tests, unchanged, the in-memory ones without a broker in their fixtures.
- 33.4: `Carts.Api.Tests` runs without `KafkaContainerFixture`; the Carts checkout test asserts the published message through the in-memory plugin.
- 4.1: the e-commerce module tests pass; `Orders.Api.Tests/OrdersApi.cs` delivers messages through the in-memory plugin into Orders' queues.
```

---

## Step 11. Port the payments, shipments and orders modules and run the purchase across the four apps

```text
Use the `implement-step` skill.

What to build
Payments and Shipments work as in the JVM. Payments authorizes a payment requested by Orders through the sandbox gateway, captures it, times it out or expires its authorization, publishes its responses keyed by the order, and opens a checkout session through `POST /payments/{paymentId}/checkout-session`. Shipments fulfils a shipment requested by Orders through the sandbox warehouse, publishes its responses keyed by the order, and runs in the Aspire AppHost. A tester switches the sandbox faults and stock on the sandbox pages. The old payments and shipments code is gone. Orders works as in the JVM: the order saga places an order from a checked-out cart, requests payment and shipment through the bus, reacts to their responses, closes unpaid orders, and the customer follows the order through the API and the order pages. Opening a checkout session calls Payments.Api over HTTP and redirects. A YARP gateway puts the cart and order pages on one origin, with one login. A customer buys across the four apps on Kafka and on RabbitMQ; the purchase survives subscription faults, and every message of the flow carries the customer id. A shopper's browser tests run through the gateway. The old orders code, the old topics and `init-kafka` are gone.

Context
- JVM payments and shipments source to copy:
  - `ecommerce/payments/**`, including the sandbox pages `SandboxPaymentsPage` and `SandboxCheckoutPage` with the templates `sandbox/payments.html` and `sandbox/checkout.html`, with `PaymentsConfig.java` (channels `payments-requests`, `payments-responses`, `payments-internal`; queues; routes keyed by the order; subscriptions per queue and type) and the checkout-session endpoint of 30.3, which the JVM gets only in step 10. On RabbitMQ and the in-memory bus, Payments declares only its own exchanges or topics; Orders declares its reply queue or consumer group ("Who declares what", spec r24).
  - `ecommerce/shipments/**`, including `SandboxWarehousePage` with `sandbox/warehouse.html`, with `ShipmentsConfig.java` (channels `shipments-requests`, `shipments-responses`, `shipments-internal`, the same shape as payments). Shipments declares only its own exchanges or topics.
- Payments and Shipments in .NET today:
  - `Sample/ECommerce/Payments` and `Sample/ECommerce/Shipments`. Keep the step 3 contract types and namespaces in `Payments/Messaging/` and `Shipments/Messaging/` and the stub handlers in `PaymentsMessageHandlers.cs` and `ShipmentsMessageHandlers.cs` that carry the AsyncAPI attributes (33.7); put the rest in folders that follow the JVM packages. Turn on the skipped `Payments.Api.Tests/Messaging/PaymentsApiTests.cs` and `Shipments.Api.Tests/Messaging/ShipmentsApiTests.cs`.
  - Delete the old models (30.4, 31.3): `Payments.Api/Controllers`, `Payments.Api/Requests`, `Payments/Payments/**`; `Shipments.Api/Controllers`, `Shipments/Packages`, `Shipments/Products`, `Shipments/Storage`, `Shipments/Migrations` and the EF Core references only they use; their tests; and the routes step 9 gave the old payments and shipments events. The old Orders' own copies of those events and its subscriptions go with the old orders code (32.5).
- Shipments moves from EF Core to Marten, as the JVM keeps it in its event store. Add `Shipments.Api` to `ECommerce.AppHost/Program.cs` with Postgres and Kafka references, as `Payments.Api` is added (31.3).
- The timeout and expiry workers copy the JVM shape: a worker class with `HandleAll`, run in production by a `BackgroundService` on a `PeriodicTimer` built with the app's `TimeProvider`, as the JVM `Scheduled*Worker` runs `handleAll` on a schedule. The test time step (`Payments.Api.Tests/Time.Passes`) moves the `FakeTimeProvider` and then calls each worker's `HandleAll` from DI, as the JVM `Time.moveBy`.
- Sandbox pages: Razor pages, as step 6 did for the shop pages. The sandbox tests (`SandboxPaymentGatewayTests`, `SandboxWarehouseTests`) build their subject on the in-memory bus with the module's declarations, not on a hand-written bus. Read models are Marten projections. Each forwarder runs in a Marten subscription that updates the summary and then publishes, as the shopping carts forwarder (step 5). The capture gateway client and the sandboxes publish through the bus (27.3).
- Payments.Api gets the `payments` OpenAPI document with the checkout-session endpoint (30.3). Add it to the Scalar sources. The JVM `openapi-payments.json` comes with step 10, which runs last, so `todo.md` lists copying it into `eventcatalog/specs` and adding the comparison test until then.
- JVM orders source to copy:
  - `ecommerce/orders/**`: `OrderSaga`, `OrderDecider`, `OrderFacade`, `OrdersController`, `OrderPages`, `OrderMetrics`, `OrdersConfig` (channel and queue `orders-internal`; subscriptions on `orders-shopping_carts-external`, `orders-payments-responses` and `orders-shipments-responses`, which Orders declares itself: queues bound to the owners' exchanges on RabbitMQ and consumer groups on the owners' topics on Kafka, with `ecommerce.order.*` for the replies (25.9); routes to `payments-requests` and `shipments-requests` keyed by the URN, which Orders declares as channels it publishes to (25.4)), the views in `getcustomerorders`, `getorderstatus`, `pending`, `unpaid` and the unpaid-orders worker.
  - `core/identifiers/Urns.java`, into `Core/Ids`; Orders uses it, and Carts' `RoutingKeyOf` moves to it.
  - The templates `orders/orders.html`, `orders/order-placing.html` and `orders/order-status.html`.
  - `ApiExceptionHandler.java` (`ViewNotCaughtUpException` to 503 with `Retry-After: 1`), not ported: 32.8 is dropped.
  - `core/eventstore/faults/SubscriptionFaults.java`.
  - The tests `OrderViewsFixture`, `PurchaseTests` (abstract, 28), `PurchaseOnKafkaTests`, `PurchaseOnRabbitMQTests`, `DurablePurchaseTests` (2), `ECommerceMessagingTests` (12), `SubscriptionFaultsTests` (4), `ShopInBrowserTests` and `ShopTelemetryInBrowserTests`, with the helpers `ECommerceMessages.java` and `OutsideWorld.java`. `PurchaseInMemoryTests` has no .NET counterpart (33.1).
- Orders in .NET today: `Sample/ECommerce/Orders`.
  - Keep the step 3 contracts: `Orders/Messaging/`, `Orders/CustomerOrders/`, `Orders.Api/CustomerOrders/CustomerOrderEndpoints.cs` (keep routes and metadata; replace the 501 bodies) and the stub handlers in `OrdersMessageHandlers.cs` (33.7). Turn on `Orders.Api.Tests/CustomerOrders/OrdersApiTests.cs`; the tests whose setup needs Payments or Shipments (`paidOrder`, `completedOrder`, `WarehouseIsOutOf`, the `payNow_*` tests) move to `ECommerce.Tests` (32.1).
  - Delete the old model (32.5): `Orders.Api/Controllers`, `Orders.Api/Requests`, the old folders `Orders/Orders/Orders`, `Payments`, `Shipments`, `Products` and `ShoppingCarts`, the old tests in `Orders.Api.Tests/Orders` and `Orders.Tests`, `ExternalServicesConfig`, the old `Orders`, `Payments`, `Shipments` and `Carts` topic settings, and the `init-kafka` service in the root `docker-compose.yml`. The ported `OrderSagaTests` replace step 5's `CheckedOutCart_StartsAnOrder`.
- 32.3: Orders.Api calls Payments.Api `POST /payments/{paymentId}/checkout-session` with a typed `HttpClient` whose base address comes from configuration (the AppHost passes the Payments.Api reference), then answers 303 to the session URL. Its 404, 409 and 502 answers map to the same statuses, as the JVM `openCheckout` gets them from the facade. `ECommerce.Tests` points that client at its `PaymentsApi` test server's handler.
- Pages (32.6): Razor views in Orders.Api, as step 6 did in Carts.Api; `order-status.html` has `hx-` attributes, so it uses Htmx.Net. The shared layout, header, `shop.css` and `htmx.min.js` move from Carts.Api into a Razor class library `Sample/ECommerce/Shop.Pages` that both apps reference (32.7, Q27).
- Gateway (32.7): a YARP project `Sample/ECommerce/ECommerce.Gateway`. It routes `/shop/customers/{c}/orders/**` to Orders.Api and the other `/shop/**` paths to Carts.Api, with the destinations from configuration, so it also runs without Aspire. Add it to the AppHost with references to both apps. The JVM has no gateway yet (JVM issue 97), so its test is new: in `ECommerce.Tests`, the gateway test host replaces YARP's `IForwarderHttpClientFactory` with one that returns an `HttpMessageInvoker` over each app's test server handler, picked by cluster id.
- Purchase in .NET today: `Sample/ECommerce/ECommerce.Tests/Purchase/PurchaseTests.cs` (skipped `NotImplemented` and `NeedsOgooreckCheck` tests), `PurchaseRequests.cs`, `CartsApi.cs`, `OrdersApi.cs`, `PaymentsApi.cs`, `ShipmentsApi.cs` and `Settings.cs`.
  - `PurchaseTests` becomes an abstract class with a Kafka and a RabbitMQ subclass, which use the Compose services through the fixtures.
  - `SubscriptionFaults` wraps Marten subscriptions, in `Core.Testing`, as the JVM wraps its event store subscriptions, and checkpoints are read from Marten (33.2).
  - `ECommerceMessagingTests` read each app's declarations from its test host's DI, and check them as "Who declares what" says: each module declares its own channels, and each app the queues or consumer groups it listens to.
- 32.8: dropped; see the acceptance criteria below.
- Browser tests: `ShopInBrowserTests` drive Playwright directly until Ogooreck issue 49, through the gateway, with the closest app setup that works; `ShopTelemetryInBrowserTests` (33.6) are ported and skipped with the reason `Grafana not set up yet`.
  - The customer id (23.4) is carried by step 9's `MessageContext` port.

Similar code
- The shopping carts module (`Sample/ECommerce/Carts/Carts`) for decider, facade, Marten projections, the subscription forwarder and the tests.
- Carts.Api for the OpenAPI document, its transformers and the Scalar sources.
- Step 5 and step 6 for endpoints, ETags, long polling and Razor pages; `Carts.Api.Tests/Shop/` for the page tests and the logged-in visitor.
- `.agents/skills/ogooreck-tests/SKILL.md` for the Kafka and Marten plugins and `WaitingOnlyFor`.

Blocked by
Step 9.

Acceptance criteria
- 30.1. GIVEN the ported `PaymentsApiTests` in `Payments.Api.Tests` WHEN they run THEN they run and pass, not skipped.
- 30.2. GIVEN the JVM payments tests `PaymentTests`, `PaymentContractTests`, `AuthorizedPaymentsTests`, `PendingPaymentsTests`, `PaymentExternalEventForwarderTests`, `PaymentSummariesTests`, `SandboxPaymentGatewayTests`, `SandboxPaymentsPageTests` and `SandboxCheckoutInBrowserTests`, with the sandbox pages they test, WHEN they are ported THEN `Payments.Tests` or `Payments.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass.
- 30.3. (This step: Payments.Api serves the endpoint.) GIVEN a pending payment WHEN Payments.Api gets `POST /payments/{paymentId}/checkout-session` with `{ referenceId, successUrl, cancelUrl }` THEN it reuses an open session or opens a new one, AND answers 200 with `{ url, expiresAt }`; it answers 404 when the payment does not exist or has another reference, 409 when it is not pending, and 502 when the gateway call fails, as the JVM `PaymentFacade.createCheckoutSession` and `ApiExceptionHandler`. The endpoint is listed in Payments' OpenAPI document `payments`, and the JVM gets the same endpoint (open-decisions Q16).
- 30.4. GIVEN the old payments code and endpoints WHEN this group is done THEN they and their tests are deleted.
- 31.1. GIVEN the ported `ShipmentsApiTests` in `Shipments.Api.Tests` WHEN they run THEN they run and pass, not skipped.
- 31.2. GIVEN the JVM shipments tests `ShipmentTests`, `ShipmentContractTests`, `ShipmentSummariesTests`, `SandboxWarehouseTests` and `SandboxWarehousePageTests`, with the sandbox page it tests, WHEN they are ported THEN `Shipments.Tests` or `Shipments.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass.
- 31.3. GIVEN the old shipments code and endpoints WHEN this group is done THEN they and their tests are deleted, AND Shipments runs in the Aspire AppHost.
- 32.1. GIVEN the ported `OrdersApiTests` in `Orders.Api.Tests` WHEN they run THEN they run and pass, not skipped. The ported tests whose setup needs Payments or Shipments, such as those that send `ConfirmPaymentAuthorization` or open a checkout session in Payments, are in `ECommerce.Tests` instead, and the JVM moves the same tests out of its `OrdersApiTests` (plan r13 review, Oskar: "YES, SAME IN JVM").
- 32.2. GIVEN the JVM orders tests `OrderTests`, `OrderContractTests`, `OrderIdSerializationTests`, `OrderSagaTests`, `CustomerOrderContractTests`, `CustomerOrdersTests`, `OrderStatusContractTests`, `OrderStatusesTests`, `PendingOrdersTests`, `OrdersAwaitingPaymentTests` and `UrnsTests` WHEN they are ported THEN `Orders.Tests` or `Orders.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass.
- 32.3. GIVEN a customer opening a checkout session for an order's payment WHEN Orders.Api handles `POST /customers/{customerId}/orders/{orderId}/payments/{paymentId}/checkout-session` THEN it calls Payments.Api over HTTP while the request waits, AND redirects to the session URL (JVM issue 101).
- 32.4. GIVEN the order saga WHEN it reacts to shopping carts, payments and shipments messages THEN it publishes the same commands as the JVM `OrderSaga` through the bus, AND it subscribes as the JVM `OrdersConfig` does.
- 32.5. GIVEN the old orders code and endpoints, the old `Orders`, `Payments`, `Shipments` and `Carts` topics and the `init-kafka` Compose service WHEN this group is done THEN they and their tests are deleted.
- 32.6. GIVEN the JVM order templates `orders/orders.html`, `orders/order-placing.html` and `orders/order-status.html` WHEN they are ported THEN Orders.Api renders them as Razor pages with the same content, forms and links, a page that uses htmx in the JVM uses Htmx.Net, AND the page tests among the ported `OrdersApiTests` run and pass (open-decisions Q13).
- 32.7. GIVEN the shop pages of Carts.Api and Orders.Api WHEN a shopper uses them THEN one YARP gateway on one origin routes each shop path to the app that owns the page, the shared shop header and layout come from a Razor class library both apps reference, AND the shopper stays logged in across them (Q27).
- 32.8. Dropped: the Orders views are saved in the same transaction as the order's events, so an order whose status view has not caught up cannot happen; the 503 path and its test are removed, and the documented 503 of 14.7 stays (Oskar, on the 503 test that deletes the status view row: "then drop this test").
- 32.10. GIVEN the JVM `ShopInBrowserTests` WHEN they are ported THEN a real browser shops through the gateway, AND they run and pass; they drive Playwright directly until Ogooreck issue 49 adds a Playwright plugin, and how they start the apps is settled in the Aspire discussion (plan r13 review: "nothing stops you from porting them").
- 22.1. (This step: the saga sends `RequestFulfillment` to Shipments through the bus.) GIVEN an order whose payment is recorded WHEN the saga sends `SendPackage` THEN the request reaches the Shipments route that exists, Shipments runs in the Aspire AppHost, AND a test covers the call.
- 23.4. GIVEN a request that carries a customer WHEN it causes messages, and those cause more messages THEN every message of the flow carries that customer id (the four customer-id tests of `PurchaseTests`).
- 25.5. (This step: the purchase tests use them.) GIVEN the root Compose Kafka and `KafkaContainerFixture` WHEN they start THEN the broker creates no topic by itself (21.1). GIVEN a RabbitMQ service in the root Compose file, in the `rabbitmq` and `ci` profiles as in the JVM Compose file, and a RabbitMQ fixture in `Core.Testing` that reuses it or starts a Testcontainer, as the Kafka fixture does WHEN the purchase tests and the RabbitMQ bus tests run THEN they use it.
- 33.1. GIVEN the ported `PurchaseTests` in `ECommerce.Tests` WHEN they run on Kafka and on RabbitMQ THEN they run and pass, not skipped, as the JVM `PurchaseOnKafkaTests` and `PurchaseOnRabbitMQTests`; the JVM `PurchaseInMemoryTests` has no .NET counterpart, because end-to-end tests use real messaging (plan r13 review, Oskar: "Ecommerce.tests shouldn't use inmemory bus").
- 33.2. GIVEN the JVM `DurablePurchaseTests` WHEN they are ported THEN they run and pass on the transports the JVM runs them on, with the JVM `SubscriptionFaults` ported for Marten subscriptions, its `SubscriptionFaultsTests` ported, and checkpoints read from Marten.
- 33.3. GIVEN the JVM `ECommerceMessagingTests` WHEN they are ported THEN they check that each module declares its own channels, queues and type names, AND they run and pass.
- 33.6. (This step: ported and skipped until Grafana is set up.) GIVEN the JVM `ShopTelemetryInBrowserTests` WHEN they are ported THEN a real browser shops through the gateway on Kafka, the pages show no error while the views catch up, the order page updates in place, AND the purchase reaches Grafana as one trace, as metrics and as logs; they drive Playwright directly until Ogooreck issue 49 adds a Playwright plugin (open-decisions Q13, Q14).
- 33.5. GIVEN a ported test whose check Ogooreck cannot make exactly yet WHEN the behaviour it tests works THEN it runs with the closest check Ogooreck has, AND `todo.md` lists the exact check that replaces it once Ogooreck issues 51, 52 and 53 are fixed.
- 19.5, 20.1 and 20.3 (the cart pages keep passing with the layout from the class library).
- 25.9. (This step: the order saga skips replies that are not for an order.) GIVEN Orders' consumer group `orders-payments-responses` on Kafka, subscribed to the `payments-responses` topic WHEN a payment reply arrives THEN Orders acts on it only when its key, taken from the reference URN, is an order's (`ecommerce.order.*`), AND skips the others, as the article's requester checks the source of a reply; the same holds for `orders-shipments-responses` on `shipments-responses` (Oskar, on Kafka queues: "Kafka doesn't have queue concept and we shouldn't do it like that", "we shouldn't flat understanding of transports", "ok, let's start with first, we'll need to also adjust JVM").
- 27.3. GIVEN the e-commerce HTTP endpoints WHEN they change state THEN they call their module's code directly, as the JVM controllers call their facades; the code that publishes through the bus is what publishes in the JVM: the order saga, the external event forwarders, the timeout and expiry workers, the payments capture gateway client and the sandboxes.
- 33.7. (This step: with `PaymentsOpenApiMatchesTheJvmDocument` there are seven.) GIVEN the six document comparison tests in `ECommerce.Tests` WHEN they run after groups 30 to 32 THEN they still pass; the stub handlers that carry the AsyncAPI attributes stay, as in 19.5.

Tests
- 30.1: the 21 `PaymentsApiTests` with `Skip` removed and scenarios unchanged, plus the six checkout-session tests that step 10 lists for 30.3, written here first; step 10 copies them into the JVM.
- Sandbox pages: `SandboxPaymentsPageTests` (4) in `Payments.Api.Tests` and `SandboxWarehousePageTests` (17) in `Shipments.Api.Tests`, through the apps' HTTP endpoints; `SandboxCheckoutInBrowserTests` (3) drive Playwright directly until Ogooreck issue 49, with the closest app setup that works; how browser tests start the apps is settled in the Aspire discussion.
- 30.2: `PaymentTests` (33) and `PaymentContractTests` (4) in `Payments.Tests` without a database; `AuthorizedPaymentsTests` (5), `PendingPaymentsTests` (4), `PaymentExternalEventForwarderTests` (1) and `PaymentSummariesTests` (3) in `Payments.Api.Tests` against Marten; `SandboxPaymentGatewayTests` (8) in `Payments.Tests` on the in-memory bus.
- 30.3: the six checkout-session tests; extra: `PaymentsOpenApiMatchesTheJvmDocument` in `ECommerce.Tests/Documents`, as the other comparison tests, once the JVM document is copied.
- 31.1: the 16 `ShipmentsApiTests` with `Skip` removed and scenarios unchanged.
- 31.2: `ShipmentTests` (24) and `ShipmentContractTests` (4) in `Shipments.Tests`; `ShipmentSummariesTests` (4) in `Shipments.Api.Tests` against Marten; `SandboxWarehouseTests` (9) in `Shipments.Tests` on the in-memory bus, as they need no database.
- 30.4, 31.3: no test for the deletions; the build passes and the AppHost builds with Shipments in it.
- 27.3: covered by `PaymentsApiTests`, `ShipmentsApiTests` and `OrderSagaTests`, which assert the published messages through the bus.
- 25.9: extra, in `Orders.Api.Tests`: `AReplyForAnotherRequesterIsSkipped` - a `PaymentAuthorized` whose reference URN is not an order's, delivered into Orders' queue, changes no order.
- 32.1, 32.3, 32.6: the 46 `OrdersApiTests` with `Skip` removed and scenarios unchanged, split as 32.1 says: those whose setup needs Payments or Shipments, including the `payNow_*` tests through the Payments.Api test server, in `ECommerce.Tests`; the rest, including the order page tests, in `Orders.Api.Tests`, with messages from other modules delivered through the in-memory plugin. `APlacedOrderCountsAsInProgress` and `AnOrderWithAFailedPaymentCountsAsAwaitingPayment` run with the closest check and stay in `todo.md` for Ogooreck issue 51.
- 32.2: `OrderTests` (67), `OrderContractTests` (5), `OrderIdSerializationTests` (5), `OrderSagaTests` (19), `CustomerOrderContractTests` (1), and `OrderStatusContractTests` (2) in `Orders.Tests`; `UrnsTests` (16) in `Core.Tests`, with `Urns` in `Core/Ids`; `CustomerOrdersTests` (7), `OrderStatusesTests` (9), `PendingOrdersTests` (4) and `OrdersAwaitingPaymentTests` (5) in `Orders.Api.Tests` against Marten, with `OrderViewsFixture`.
- 32.4, 22.1: `OrderSagaTests`, which assert the commands published for each message, including `RequestFulfillment` to the shipments requests channel.
- 32.5: no test; the old files, topics and `init-kafka` are gone and the build passes.
- 32.7: in `ECommerce.Tests/Shop`, `AShopperLoggedInOnTheCartPagesSeesTheirOrdersThroughTheGateway` - logs in and checks out through the gateway, then opens the order page through the gateway and sees their name in the header; extra: `TheGatewaySendsOrderPagesToOrdersAndCartPagesToCarts` - one request per route, asserting which app answered.
- 32.8: dropped (Oskar, on the 503 test that deletes the status view row: "then drop this test").
- 33.6: `ShopTelemetryInBrowserTests`, skipped with `Grafana not set up yet`.
- 32.10: `ShopInBrowserTests` in `ECommerce.Tests/Shop`, through the gateway.
- 33.1: the 28 `PurchaseTests` with `Skip` removed and scenarios unchanged, run by `PurchaseOnKafkaTests` and `PurchaseOnRabbitMQTests`.
- 23.4: the four customer-id tests, with the closest check; `todo.md` keeps issue 53's exact check.
- 33.2: `DurablePurchaseTests` (2) on the transports the JVM runs them on; `ThereIsNoOrderMetricsSubscription` reads the gauges' values, the closest check until Ogooreck issue 51 is fixed; `SubscriptionFaultsTests` (4) in `Marten.Integration.Tests`.
- 33.3: `ECommerceMessagingTests` (12).
- 33.5: `AStockReservationThatArrivesAfterTheOrderWasCanceledIsReleased` with the closest check; `todo.md` keeps issue 52's exact check.
- 33.7, 19.5, 20.1, 20.3: the existing comparison tests and the `Carts.Api.Tests` page tests, unchanged.
```

## Not planned yet

- Running 33.6 (`ShopTelemetryInBrowserTests`, ported and skipped in step 11) and the rest of the Aspire and Grafana discussion: how the browser tests start the apps, the AppHost as the dev startup (RabbitMQ in it, Kafka auto-create off, the gateway's links), Grafana with the JVM dashboards, alerts and metric names, where the browser test finds Grafana, the dockerisation, the workshop, and the JVM tests no group names yet (spec Further Notes). They extend the spec first, then this plan.

---

## Step 10. JVM: the checkout-session endpoint and modules that stand on their own (runs last)

```text
Use the `implement-step` skill.

What to build
In the JVM sample, a client opens a checkout session for a pending payment through `POST /payments/{paymentId}/checkout-session`, the endpoint .NET ports in step 11 (open-decisions Q16), listed in a `payments` OpenAPI document. The four modules no longer rely on each other's classes or declarations: each module has its own copies of the messages it sends or reads, routes what it publishes, registers the type names it reads, and the module that owns a channel declares the queues of the modules that read it (spec "JVM changes", "Who declares what"). On Kafka, a reader is a consumer group reading the owner's topic directly: `KafkaMessageBus` no longer creates a topic per queue or runs routing consumers, and Orders acts only on replies whose URN names an order (spec 25.2, 25.9). The sandbox tests run on the real in-memory bus, and the orders API tests that need payments or shipments move out of `OrdersApiTests`, as in .NET (32.1).

This step is done in the EventSourcing.JVM repository (`samples/e-commerce`), on its own branch, following that repository's own AGENTS.md and rules; Oskar names the branch when the step starts, because creating branches needs his go-ahead (`AGENTS.md`). It runs after all the .NET alignment and blocks no .NET step. Splitting the JVM into four apps is JVM issue 102 and not part of this step.

Context
- `payments/PaymentFacade.java` `createCheckoutSession(CreateCheckoutSession(paymentId, referenceId, successUrl, cancelUrl))` returns `CheckoutSession(url, expiresAt)` and reuses an open session; it throws `NoSuchElementException` (missing payment or other reference), `IllegalStateException` (not pending) and `PaymentGateway.GatewayException`.
- `ApiExceptionHandler.java` maps them to 404, 409 and 502.
- `orders/OrdersController.java` `openCheckout` calls the facade in process; it stays as it is.
- Add a payments REST controller with the endpoint. The JVM writes one OpenAPI document per springdoc group, and only `shopping_carts` and `orders` exist (`application.properties` lines 59 to 62, `build.gradle` lines 240 and 241), so add a `payments` group, its Gradle output `openapi-payments.json` and its EventCatalog entry (`eventcatalog.config.js` marks payments `web: false`). Run `./gradlew eventCatalogGenerate` and keep the regenerated `eventcatalog` files in the change, as the CI drift check requires.
- Module separation: `orders/OrderSaga.java` imports `PaymentCommand` and `ShipmentCommand`, and `OrdersConfig.mapping()` trusts the payments, shipments and shopping carts packages. Orders gets its own copies of those messages, routes them to the owners' published addresses (`payments-requests`, `shipments-requests`) keyed by the URN, declares those addresses as channels it publishes to, which the bus never creates: publishing to it fails until the owner creates it (25.4), and registers the owners' type names for the copies it reads. `OrdersConfig` keeps its queues `orders-shopping_carts-external`, `orders-payments-responses` and `orders-shipments-responses`, as each reader declares and binds its own queue (spec r24 "Who declares what"). Handlers are registered by message type instead of `subscribe(queue, type, handler)`, and what an app listens to is declared per broker: a RabbitMQ queue with its binding, a Kafka consumer group on a topic with a key pattern, no queues in memory (25.1, 27.1). `ECommerceMessagingTests` follow: each module declares its own channels, and each app the queues or consumer groups it listens to.
- Kafka without queues (25.2, 25.9): `core/messaging/kafka/KafkaMessageBus.java` `declare(MessageQueue)` gives a queue with a narrower pattern than `#` its own topic and a routing container (`addRoutingContainer`, group `<queue>-<channel>-routing`), with `RoutingAttempts` and the `messaging.routing.*` settings. Remove them: every consumer group reads its channel's topic, keeps its `<group>-dlt`, and the catch-up wait no longer waits for routing groups. `OrderSaga` skips replies whose key is not an order's (`ecommerce.order.*`); RabbitMQ keeps its queues and bindings.
- `testing/messaging/DirectMessageBus.java` is a hand-written bus; `payments/sandbox/SandboxPaymentGatewayTests` and `shipments/sandbox/SandboxWarehouseTests` move to `InMemoryMessageBus` with the module's declarations.
- The `OrdersApiTests` whose setup needs payments or shipments (for example `paidOrder` publishing `ConfirmPaymentAuthorization`, `completedOrder` publishing `ConfirmPackageSent`, the `payNow_*` tests) move to an app-level test class next to `PurchaseTests`.

Similar code
- `orders/OrdersController.java` `openCheckout` and its tests `OrdersApiTests.payNow_*`, which open, reuse, renew and fail sessions through the sandbox gateway.

Blocked by
Step 11 and the alignment listed in "Not planned yet" (Aspire and Grafana, the dockerisation, the workshop). Step 10 runs last.

Acceptance criteria
- 30.3. (This step: the JVM endpoint and its `payments` document.) GIVEN a pending payment WHEN Payments.Api gets `POST /payments/{paymentId}/checkout-session` with `{ referenceId, successUrl, cancelUrl }` THEN it reuses an open session or opens a new one, AND answers 200 with `{ url, expiresAt }`; it answers 404 when the payment does not exist or has another reference, 409 when it is not pending, and 502 when the gateway call fails, as the JVM `PaymentFacade.createCheckoutSession` and `ApiExceptionHandler`. The endpoint is listed in Payments' OpenAPI document `payments`, and the JVM gets the same endpoint (open-decisions Q16).

Tests
- Module separation, sandbox tests and moved order tests: the existing JVM tests, with `ECommerceMessagingTests` updated to the new owners; the whole JVM suite passes.
- Channels of another module (25.4): `aChannelOfAnotherModuleThatDoesNotExistFailsTheStart` in `KafkaMessageBusTests` and `RabbitMQMessageBusTests`; in the one JVM app the owner declares the channel too, so the check passes.
- Kafka without queues: `RoutingAttemptsTests` and the three `KafkaMessageBusTests.routing*`/`aRoutingContainer*` tests are removed with the code they test; `BrokerMessageBusTests.aQueueBoundToAChannelDeclaredByALaterModuleGetsItsMessages` moves to `RabbitMQMessageBusTests`; new `KafkaMessageBusTests.aConsumerGroupReadsEveryRecordOfItsTopic` and an `OrdersApiTests` or saga test `aReplyForAnotherRequesterIsSkipped`.
- 30.3: in `PaymentsApiTests`: `aPendingPaymentOpensACheckoutSessionAtTheProvider` (200 with the url and expiry; the gateway got one call), `anOpenCheckoutSessionIsReturnedAgain` (the same url; no second gateway call), `aCheckoutSessionForAnUnknownPaymentIsNotFound` (404), `aCheckoutSessionForAnotherReferenceIsNotFound` (404), `aCheckoutSessionForAPaymentThatIsNotPendingConflicts` (409), `aCheckoutSessionFailsWithBadGatewayWhenTheProviderIsUnreachable` (502, nothing recorded).
```
