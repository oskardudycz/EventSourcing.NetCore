# Progress

## Step 1

Done in EventSourcing.JVM `samples/e-commerce`, uncommitted on branch `eda_sample_exercise_02_integration`.

- Every error response the documents list (400, 404, 409, 412 and 428 on the cart endpoints; 404 and 503 on order status) is now documented as `application/problem+json` with the `ProblemDetail` schema. The change is in the `@ApiResponse` annotations of `ShoppingCartsController` and `OrdersController`. The `ETag` and `Retry-After` headers are kept.
- `eventcatalog/specs` and `eventcatalog/domains` were regenerated. Regenerating again gives no difference.
- The documentation tests moved into `shoppingcarts/ShoppingCartsDocumentationTests`, `orders/OrdersDocumentationTests`, `payments/PaymentsDocumentationTests` and `shipments/ShipmentsDocumentationTests`. The shared AsyncAPI helpers are in `io.eventdriven.testing.documentation.ApiDocuments`. `ECommerceDocumentationTests` keeps only the app-level tests: the module descriptions are different, the AsyncAPI UI, the docs-only answers, the combined `/v3/api-docs`, the Swagger UI and publishing from Springwolf.
- Assertion count: 124 static assertions before the move and 144 after, which is 124 - 1 duplicate helper check + 21 from loops over the four groups that now run once in each module class.

Open, for the user (review `reviews/20261202T182239_step1_review.md`, tagged plan):
1. At runtime the app sends `"type":null,"properties":null` in its ProblemDetail body. The cause is Spring 7's null default type, and the custom `JsonMapper` bean seems to skip Spring's ProblemDetail mixin. So `theRealErrorBodyMatchesTheDocumentedOne` does not assert `type`. Decide whether to fix the runtime body or accept the difference.
2. Nothing checks that the orders 404/503 responses no longer point at `OrderStatus`, because spec 1.5 does not ask for it.
3. Criterion 1.7 says "committed", but the rules forbid committing unless asked. Nothing is committed.

Not finished: the second full `./gradlew build` after the review fixes, and the second review. Both were still running at hand-back.

## Step 2

The copy is done: `Sample/ECommerce/eventcatalog` holds 153 files, uncommitted. Step 1 is not finished, so the copy comes from the JVM working tree. The file list is `git ls-files --cached --others --exclude-standard` under the JVM `samples/e-commerce/eventcatalog`: 147 tracked files plus the 6 new `response-*.json` files from step 1. The JVM `.gitignore` is included.

- 3.1/3.2: the scratchpad `check.sh` compares the path lists and the bytes, rejects `dist/`, `node_modules/`, `.astro/` and `test-results/` paths, and checks the six spec names. It failed before the copy and passes after it.
- 3.3: `npm ci` and `npm run build` both exit 0, and the build makes 476 pages. Its warnings come from EventCatalog itself. After the build, `git status` shows only the 153 copied files, so the `.gitignore` covers the build outputs. Then `dist`, `node_modules` and `.astro` were deleted.
- No .NET project changed, so the CI-equivalent .NET run was not executed. Also, a separate, unfinished Ogooreck 1.1.1 -> 1.2.0 upgrade is in the working tree (`Directory.Packages.props`, `.config/dotnet-tools.json`, the ogooreck-tests skills).

Open (review `reviews/20261202T185044_step2_review.md`, Review: blocked):
1. Step-1 (implementation): if step 1 changes its regenerated files again, copy again and run `check.sh` again before ticking step 2.
2. Standards-1 (plan): the root `.editorconfig` sets `indent_size = 4`. The copied files use 2 spaces, which comes from the JVM `samples/e-commerce/.editorconfig`. That file is outside the copied folder, so it was not copied. Decision needed: add `Sample/ECommerce/eventcatalog/.editorconfig` with `indent_size = 2`, or not.
3. Standards-2 (plan): `.agents/hooks/edited-packages.ts` treats `.json` as a build input and does not ignore the catalog. So any edit-tool change to a catalog `.json` file starts the full root solution format and build. Decision needed: add the catalog folder to `ignoredFolders`, with a hook test, or not.

## Step 3

Done. Review clean after four rounds (`reviews/20261202T204332_step3_review.md`).

- Comparison helper: `Sample/ECommerce/ECommerce.Tests` with `Documents/DocumentComparison.cs` (normalizes both documents by the spec's rules, fails with the JSON path of the first difference) and `DocumentComparisonTests.cs` (6.1, 6.2 and the extra helper tests). The project references the four APIs with extern aliases `carts`, `orders`, `payments`, `shipments` and links `eventcatalog/specs/*.json`.
- Contract check (Q22): `JvmDocumentsComparisonTests.cs` compares all six generated documents with the JVM copies; all match.
- Shared conventions in `ECommerce.ServiceDefaults/ApiDocumentation.cs`: `AddECommerceOpenApi`, `AddECommerceAsyncApi`, `MapECommerceApiReference` (Scalar at `/scalar/`). A `ResponseHeader` declared on a status the endpoint does not produce makes the document request fail.
- Payments and Shipments: Swashbuckle removed; AsyncAPI document from `[AsyncApi]` stub handlers that throw `NotImplementedException` (13 and 10 operations); message records in `Messaging/`, as the JVM has them.
- Carts: minimal API stubs under `/customers/{customerId}/shopping-carts/current` returning 501 ProblemDetails, `CurrentShoppingCarts/` records, the `shopping_carts` OpenAPI and AsyncAPI documents.
- Orders: five minimal API stubs under `/customers/{customerId}/orders`, `CustomerOrders/` records, 31 stub handlers in six `[AsyncApi("orders")]` classes (one per channel), Orders' own copies of the other modules' messages (cart shape nested in `ShoppingCartCheckedOut`), channel descriptions from the transformer.
- `launchUrl` of all four APIs points at `/scalar/`.
- Q22: the per-field `Documentation/` test folders of the four API test projects are deleted. The skipped cart runtime error-body test is in `Carts.Api.Tests/ShoppingCarts/Opening/OpenShoppingCartTests.cs`, using the new `ShoppingCartsApi.GetCurrentShoppingCart` step.
- specs: Q22 in qa.md; "Dropped by Q22" in spec.md and plan.md, with the string-enum rule, the Scalar removal under Q21, 2.3/2.4 allowing the JVM deletions, and the JVM catalog tests kept for step 4 under 17.3.

Deviations:
- Operation and message descriptions are set with Bielu attributes, not a transformer (approved).
- String enums get `type: string` through the shared conventions (recorded in spec and plan).
- Orders' `ShoppingCartCheckedOut` keeps the JVM `cartId` property name.

Open for the coordinator: which branch or step deletes the JVM per-field document tests (Q22). Oskar should confirm that the JVM catalog tests are not "per-field document tests" and stay for 17.3.

Checks:
- `dotnet format` on the changed projects.
- `ogooreck_test_run` on `EventSourcing.NetCore.slnx`, Release, `Category!=SkipCI&FullyQualifiedName!~Marten.Integration.Tests`: passed, reported 713 total, 711 passed, 2 skipped. Its TRX-based counts varied between runs (669, 378, 713), so the same filter ran with plain `dotnet test --no-build` on that build: 819 total, 817 passed, 2 skipped, 0 failed.
- `ogooreck_test_run` on `Marten.Integration.Tests`, Release, `Category!=SkipCI`: passed, 26 total, 22 passed, 4 skipped.
- `Sample/ECommerce/eventcatalog` unchanged.

### Step 1 follow-up (Q21)

- Runtime ProblemDetail body fixed. Cause: the app's own `JsonMapper` bean makes Spring Boot back off its mapper, and Boot adds the ProblemDetail mixin only to its own mapper (`JacksonAutoConfiguration$JsonProblemDetailsConfiguration$ProblemDetailJsonMapperBuilderCustomizer`). Proof by run: before the fix the body was `{"detail":...,"instance":...,"properties":null,"status":404,"title":"Not Found","type":null}`. After `ECommerceApplicationConfig.jsonMapper()` registers `ProblemDetailJacksonMixin` it is `{"detail":...,"instance":...,"status":404,"title":"Not Found"}`. Messages never contain `ProblemDetail`, so their serialization does not change.
- `theRealErrorBodyMatchesTheDocumentedOne` checks that the body has no null field and no `type`. Spring 7's `ProblemDetail` has a null `type` by default and the mixin leaves it out, which RFC 9457 reads as `about:blank`. Oskar accepted that, so `ApiExceptionHandler` is unchanged.
- The orders 404/503 test also checks that the old `*/*` `OrderStatus` content is gone.
- `ShoppingCartsDocumentationTests` uses the same inline `andExpect` loop as `OrdersDocumentationTests`. The custom `ResultMatcher` is gone.
- Deleted tests that only echo the framework or the config: `theDocumentIsAsyncApi31`, `asyncApiListsTheKafkaAndRabbitMQServersNextToInMemory` (4 modules), `theDocumentDescribesItsModule` (4 modules), `eachOperationHasOneMessage` (3 modules; in orders only `eachOperationIsNamedAfterItsHandler` is left), `swaggerUiIsServed`.
- Also deleted, on Oskar's decision: `ECommerceDocumentationTests.eachModuleIsDescribedDifferently`, `theAsyncApiUiIsServed`, and the `info.title`/`info.version` checks in `ShoppingCartsDocumentationTests.theOperationsAreNamedAfterTheCommandsAndTheViews`.
- Q16/Q17 split on branch `e-commerce-problem-details`: the combined `/v3/api-docs` test became `theDocumentListsOnlyTheCustomersEndpoints` in the cart and orders classes. The docs-only answers moved to `OrdersDocumentationTests.theCatalogShowsThatOrdersReceivesPaymentFailed`, `ShipmentsDocumentationTests.theCatalogShowsThatTheShipmentsTeamOwnsTheShipmentsService` and `PaymentsDocumentationTests.theCatalogUbiquitousLanguageNamesCapture`. `ECommerceDocumentationTests` keeps only the Springwolf publishing tests.

## Step 4

Ported, uncommitted, without the app-level part (Q22). Review `reviews/20261202T210000_step4_review.md` (first review, re-review and coordinator decisions in the same file): clean after Q23.

- Payments.Api.Tests `Messaging/PaymentsApiTests.cs`: 21 tests (20 skipped `Not implemented: payments module`; `ACheckoutSessionThatDoesNotExistIsNotFound` passes because the route does not exist, so it runs).
- Shipments.Api.Tests `Messaging/ShipmentsApiTests.cs`: 16, all skipped.
- Carts.Api.Tests `CurrentShoppingCarts/ShoppingCartsApiTests.cs`: 39, all skipped; new-route helpers in `ShoppingCartRequests.cs`.
- Orders.Api.Tests `CustomerOrders/OrdersApiTests.cs`: 46, all skipped; stubs of other modules' ids, commands, sandbox gateway and requests in the same folder.
- ECommerce.Tests `Purchase/PurchaseTests.cs`: 28, all skipped; `MessageFaults`, `FaultyMessageBus`, `HeldMessages`, request copies next to it.
- Each JVM nested class is a nested class of an abstract outer class that holds the shared Given scenarios.
- Module stubs in `*/Messaging`: `PaymentId`, `PaymentEvent`, `SandboxPaymentGateway`; `ShipmentId`, `ShipmentEvent`, `SandboxWarehouse`; `ShoppingCartId`, `ShoppingCartEvent`, `ShoppingCartCommand`; `OrderId`, `OrderEvent`, `OrderFacade`, `RetryOrderPayment`, `CancelOrder`. `DemoProducts` in `Carts/CurrentShoppingCarts`. `Time` (FakeTimeProvider) in each test project.
- Every test was run once without Skip; all failed except the one named above.

Deviations:
- `ChangeablePrices` is in Carts.Api.Tests: the JVM keeps it in test code, not main code as the plan says.
- Purchase Given steps go to their own API through a test step `On(api, step)` that runs a nested Ogooreck scenario on that API. Expectations stay on the When step's API.

Ogooreck gaps (tests skipped as `Not implemented: ...; needs an Ogooreck check that it cannot make yet`, helpers throw `NotImplementedException`):
1. A gauge's value after the Given steps (`ExpectMetric` checks only the increase during When): OrderGauges ×2.
2. The customer id in message metadata: 3 `...CarriesTheCustomerIdOfTheRequest` tests and `MessagesCausedByTheProvidersConfirmation...`.
3. A Given step that skips catching up (`waitingForNothing`) and a Given step repeated until it succeeds (`repeatedUntilSuccessful`; `Eventually` is When-only): `AStockReservationThatArrivesAfterTheOrderWasCanceledIsReleased`.
4. A scenario across several apps: all purchase tests.

Decided (Q23, coordinator decisions under the copy rule):
1. Keep `On` in PurchaseTests.
2. Sharing the clock, prices, gateway and warehouse with the app host is work for when a module is implemented.
3. Orders tests keep publishing Payments' and Shipments' commands as the JVM does; whether they switch to Orders' own copies is decided when orders is implemented.
4. Keep the nested-class layout.

Deviations 1 and 2 above and the Ogooreck-gap skips are accepted.

Checks:
- `dotnet format` on the 9 changed projects.
- `ogooreck_test_run` on `EventSourcing.NetCore.slnx`, Release, CI filter: passed, 826 total, 715 passed, 111 skipped (MCP totals unstable again). Plain `dotnet test --no-build` on that build: 969 total, 818 passed, 151 skipped, 0 failed (819 + 150 new; 2 + 149 skipped).
- `ogooreck_test_run` on `Marten.Integration.Tests`, Release, `Category!=SkipCI`: passed, 26 total, 22 passed, 4 skipped.

## Step 5

Ported in PR #321, not reviewed yet.

- Carts: the JVM shopping carts module in `Carts/` (`ShoppingCart`, `ShoppingCartDecider`, `ShoppingCartFacade`, `Products/`, `Pricing/`, `GettingCart/`, `CurrentCart/`, `External/`, `Messaging/MessageBus.cs`), the four endpoints in `Carts.Api/CurrentShoppingCarts/CurrentShoppingCartEndpoints.cs`, `Carts.Api/ApiExceptionHandler.cs`. The copied core helpers: `Core.Marten/Commands/CommandHandler.cs`, `Core.WebApi/Http/`, `Core/Projections/LongPolling.cs`.
- Old cart model and its tests deleted (19.4).
- Carts.Tests: `ShoppingCartTests` (12), `ProductItemTests` (2), `ProductItemsTests` (11), `RandomProductPriceCalculatorTests` (3).
- Carts.Api.Tests: `ShoppingCartsApiTests` (30), `ShoppingCartsDocumentationTests.TheRealErrorBodyMatchesTheDocumentedOne`, `GettingCart/CartsTests` (6), `CurrentCart/CustomerShoppingCartsTests` (5), `External/ShoppingCartSummariesTests` (5). These read-model tests are Ogooreck scenarios on the shared `ApiFixture`: Given appends events with `AppendToStream`, Then checks the GET response, the appended event or the published summary. `CartPages` stays skipped for step 6.
- Core helpers rewritten after Oskar's review: `LongPolling` and the `CommandHandler` conflict retry use Polly; `ConditionalRead.NewerThan` takes a document that is `IVersioned` and sets the ETag through `ETagExtensions.WithETag`; `ETagExtensions.TryGetVersion` reads If-Match and If-None-Match versions. Core.Tests: `LongPollingTests` (3), `ConditionalReadTests` (6, the 4 JVM ones plus `*` and a non-numeric If-None-Match, both 400 as in the JVM).
- Marten.Integration.Tests (19.7): `Commands/CommandHandlerTests` (12), the JVM `CommandHandlerTests` of what the copied handler does; a store-level `IDocumentSessionListener` is the competing writer. The handler refuses a client version below 1 (Marten's first event), so a client sending the "no stream" version 0 gets a conflict before deciding, as the JVM does for -1; the negative-version test runs with 0 and -1. The JVM and .NET `ShoppingCartFacadeTests` are deleted (Q26).
- Orders (19.6): the Kafka consumer also reads `shopping_carts-external`; `OrderSaga` handles `Orders.Messaging.ShoppingCartCheckedOut`; `CartFinalized` deleted. `Orders.Api.Tests/Orders/InitializingOrder/CheckedOutCartTests.CheckedOutCart_StartsAnOrder` publishes the checkout in When through the app's `IEventBus` (`PublishingWith<IEventBus>`) and expects the appended `OrderInitiated`. The test host replaces `IIdGenerator` with `OrderIds`, so the test knows the order id the saga picks, and registers the shared Orders test clock (`Time.Clock`) as the app's `TimeProvider`, as Carts.Api.Tests does.

Deviations:
- Ogooreck.Kafka 1.4.0, not 1.3.0, to match Ogooreck 1.4.0.
- `ShoppingCartsApiTests` has 30 tests, not 31: the empty If-Match test is dropped on Oskar's decision, because TestServer drops empty headers.
- Orders calls Payments through Core's `IExternalCommandBus`, now built on `IHttpClientFactory` with Aspire service discovery; `PaymentsApiClient` is deleted. Orders tests then need neither Payments nor Kafka (approved by Oskar).
- JVM `CartsTests.removingAProduct…` checks two states, so it is two tests (one When each). JVM `CustomerShoppingCartSummariesTests` tests 1 and 6 are one scenario seen through the API, so they are one test. JVM `checkingOutMarksTheCartCheckedOut` checks the 404 a client gets, because no endpoint shows `checkedOut`.
- Versions follow Marten's storage, as Oskar decided: a cart's first event is version 1, so its first ETag is `W/"1"`, while the JVM stores keep counting from 0. `CommandHandler` passes Marten's versions through without shifting them.
- The cart stream is keyed by the cart id (`urn:ecommerce:cart:{customerId}-{n}`), not by the JVM's `ShoppingCart-<tail>`, so that `Cart` and `CustomerShoppingCart` are single-stream projections whose document id is the cart id and whose `Version` is the cart's stream version (Oskar's decision). `CustomerShoppingCart` has no `Version`, because nothing reads it.
- The summary is a Marten `SingleStreamProjection` run `Live`, not the JVM's hand-written `ShoppingCartSummaries` (Oskar's decision). The subscription takes only `ShoppingCartCheckedOut`, and the forwarder aggregates the cart's stream up to the checkout's version, so a summary can't be behind its event and Marten's daemon handles redelivery. The JVM tests `ShoppingCartExternalEventForwarderTests` (summary behind) and `redeliveredEventIsAppliedOnlyOnce` have no .NET counterpart. The skipped step 6 `PurchaseTests` trace still expects the JVM's `project ShoppingCartSummaries` span.
- Orders changes beyond what step 5 names, each needed to make 19.6 pass: `OrderDetails` now sets `TotalPrice` from `OrderInitiated` (every order read a total of 0 before), and `Orders.Products.PricedProductItem` is a record, because System.Text.Json could not deserialize `OrderInitiated` with its private constructor.

Checks:
- `ogooreck_test_run` on `EventSourcing.NetCore.slnx`, Release, `Category!=SkipCI&FullyQualifiedName!~Marten.Integration.Tests`: passed, 1007 total, 888 passed, 119 skipped, 0 failed.
- `ogooreck_test_run` on `Marten.Integration.Tests`, Release, `Category!=SkipCI`: passed, 39 total, 35 passed, 4 skipped, 0 failed.

## Step 6

Implemented, not reviewed or committed yet.

- Carts.Api: `Shop/ShopController.cs` (`/shop`, login, logout, the `customer` cookie and the layout data), `CurrentShoppingCarts/ShoppingCartsController.cs` (the products and cart pages and their form posts), the Razor views in `Views/Shop/` (`_Layout`, `_Header`, `Login`) and `Views/ShoppingCarts/` (`Products`, `Cart`), `wwwroot/htmx.min.js` and `wwwroot/css/shop.css`. `Program.cs` adds controllers with views, static files and the `Shop` section of `appsettings.json` (`GrafanaUrl`, `EventCatalogUrl`), read into `ShopLayout` with `GetRequiredConfig`.
- Carts.Api.Tests: the 8 `CartPages` tests run, not skipped (20.1). `Shop/ShopPagesTests` (12), with the helpers `ShopRequests` and `ShopVisitor`; `ShopVisitor` reuses the request steps of `ShopRequests` and `ShoppingCartRequests` and only adds the login cookie, as the JVM `loggedIn` does (20.3).

Deviations:
- Htmx.Net (`Htmx.TagHelpers` 2.0.0-preview.2) is referenced on Oskar's decision. Its `htmx-config` tag helper writes the layout's `morphIgnore` config, which the JVM `fragments.html` writes by hand, because the JVM's htmx library has no helper for it. The ported pages have no `hx-` attributes yet.
- The pages are MVC controllers with Razor views, not minimal API endpoints as the plan says (Oskar's decision). MVC is the closest match to the JVM's Spring MVC page classes and gives the redirects their flash messages through TempData. There is one controller per JVM page class: `ShopController` for `ShopPages` and `ShoppingCartsController` for `ShoppingCartPages`.
- `CartProjection` and `CustomerShoppingCartProjection` are `Inline`, not async as step 5 planned (Oskar's decision), as the views Helpdesk and Orders read after a write. The JVM runs them async, through polling subscriptions into a separate projections database; Marten updates inline views in the append's transaction. With them inline, the cart page reads the cart right after the redirect. The JVM passes the written version in a flash attribute and the cart page waits for it; the .NET pages don't need that. The Carts store keeps Marten's default Quick append mode: `Cart.Version` is mapped to Marten's `Revision` metadata, as the Marten docs advise for inline single-stream projections, so Marten sets the stream version and the projection doesn't read event versions. Step 5's `RetryIfNotFound` on the cart writes is removed, as the inline views leave it nothing to wait for (Oskar's decision); long polling returns with the order pages. The failure messages after a redirect are TempData, the ASP.NET Core counterpart of the JVM flash attributes (Oskar's decision). Logout clears TempData, as the JVM logout drops the session.
- Two tests beyond the JVM ones, added to the JVM `ShoppingCartsApiTests.CartPages` too (Oskar's decision): `CheckingOutAfterAPriceChangeAsksToCheckTheNewPrices` and `CheckingOutAChangedCartAsksToCheckTheCart` check the cart page's two messages after a failed checkout. `ShopVisitor` keeps the TempData cookie from the checkout and sends it with the cart page, as the JVM `ShopVisitor` keeps the session cookie. The htmx config test is removed (Oskar's decision): the JVM has none, and its browser tests check the behaviour.
- The cookie checks ignore case, because ASP.NET Core writes `max-age` and `expires` in lower case (Oskar's decision). `LoggingInTwiceUnderOneNameGivesTwoCustomers` checks the second customer's id with Ogooreck's `Location(predicate)`.
- Ogooreck goes from 1.4.0 to 1.5.0, the library and the MCP tool together, with both installed `ogooreck-tests` skill copies refreshed. 1.5.0 adds the checks these tests needed: the cookie tests use `SetsCookie("customer", ...)`, and the header test checks the customer's orders link with `HtmlContaining(_ => [...])`, whose fragments are known only after the login step.

Checks:
- `ogooreck_test_run` on `EventSourcing.NetCore.slnx`, Release, `Category!=SkipCI&FullyQualifiedName!~Marten.Integration.Tests`: passed, 1021 total, 910 passed, 111 skipped, 0 failed.
- `ogooreck_test_run` on `Marten.Integration.Tests`, Release, `Category!=SkipCI`: passed, 39 total, 35 passed, 4 skipped, 0 failed.
- `node --test .agents/hooks/*.spec.ts .opencode/plugins/*.spec.ts`: passed, 62 tests.

## Step 7

Implemented on branch `e-commerce-kafka`, stacked on step 6. Not reviewed. Not run locally: the WSL swap disk returned read errors and dockerd would not restart, so the tests ran only in the pull request's CI.

- 21.1: the root Compose Kafka and `KafkaContainerFixture` set `KAFKA_AUTO_CREATE_TOPICS_ENABLE=false`; the fixture also sets `KAFKA_GROUP_INITIAL_REBALANCE_DELAY_MS=0`, as the JVM `newKafkaContainer` does.
- 21.2: `Core.Kafka/KafkaTopics.Declare` creates topics with 3 partitions and 1 replica through the client's own connection (`DependentAdminClientBuilder`) and ignores topics that exist. `KafkaConsumer` declares its topics before it subscribes. `KafkaProducer` declares its topic before its first publish and refuses a topic it did not declare, naming it, as the JVM bus refuses an undeclared channel. The Helpdesk and Helpdesk.Wolverine producers, which are their own copies, declare their topic the same way. The client-side `AllowAutoCreateTopics = true` settings in Carts, Orders, Payments and `KafkaConsumerConfig` are removed.
- 21.3: `KafkaProducer.Publish(envelope, topic, key, ct)` sets the record key and writes the message type to the `__TypeId__` header, the JVM's header name; `KafkaConsumer` reads the type from that header. Carts' `MessageBus` routes `ShoppingCartCheckedOut` to `shopping_carts-external` keyed by the cart's routing key (`ecommerce.cart.<tail>`, the JVM `Urns.routingKeyOf`). The Carts module now references `Core.Kafka` for that, and `AddKafkaProducer` registers `KafkaProducer` as itself too. Messages published through `IEventBus` (Orders, Payments, Shipments, MeetingsManagement) have no key.
- 21.4: `TestWebApplicationFactory` takes `replacesKafka` (default true); the four `ECommerce.Tests` hosts pass `false` and get a broker from `KafkaContainerFixture("ConnectionStrings__kafka")`.
- Core.Kafka.Tests: `BrokerDoesNotCreateATopicThatAProducerSendsToWithoutDeclaringIt`, `PublishToAnUndeclaredChannelFailsAndCreatesNoTopic`, `PublishedMessageIsKeyedByTheEntityIdAndCarriesItsTypeInAHeader`.

Deviations:
- The producer declares its topic on the first publish, not when it is built: the threading analyzers (VSTHRD002, VSTHRD003) refuse a synchronous wait in the constructor and awaiting a task started there.
- The Carts checkout test does not assert the record key: Ogooreck's `Observed` and its expectations have no key or headers. The key is covered in `Core.Kafka.Tests`.
- The 21.3 test checks the type header through `TypeName()`, the helper the consumer uses, not through `ToEventEnvelope`, because `TypeProvider` only searches assemblies the entry assembly references, and under Microsoft.Testing.Platform the test project is the entry assembly.

Checks:
- `dotnet build EventSourcing.NetCore.slnx -c Release`: passed.
- `dotnet format` on the changed projects: no changes.
- Tests: not run locally (Docker down). The CI of PR #325 ran the CI-equivalent suite: the root solution passed, 1024 total, 913 passed, 111 skipped, 0 failed (`Core.Kafka.Tests` 3 of 3); `Marten.Integration.Tests` passed, 39 total, 35 passed, 4 skipped, 0 failed.

## Step 9, part 1

On branch `e-commerce-message-bus`, merged on its own before the rest of step 9. Not reviewed; the review runs when step 9 is done.

- Bus core in `Core/Messaging`, ported from the JVM: `IMessageBus`, `InMemoryMessageBus`, `MessageRouter`, `MessageRoutes`, `MessageChannel`, `MessageQueue`, `RoutingPattern`, `MessageContext`, `MessageValues`, `MessageSource`, `MessageMapping`, `MessageSerializer` and the `Messaging:Bus` setting, with the ported tests in `Core.Tests/Messaging` and `Core.Testing/Messaging/MessageBusTests`. No sample uses the bus yet.
- 29.5, first half: `MartenEventPublisher` and the KurrentDB subscription call the event handlers of a saved event directly through the static `MessageProcessor.Handle`, one span per handler, with the stream source in the metadata. `EventBusBatchHandler` is deleted; the KurrentDB subscription uses `MessageProcessorBatchHandler`.
- Marten sessions come from `MessageContextSessionFactory` (`BuildSessionsWith`), which sets the flow's correlation, causation and customer id when the session opens, as Wolverine's session factory does; ids set by hand on a session are kept.
- `KurrentDBSerializer` uses the app's mapper and writes the JVM metadata keys `$correlationId`, `$causationId`, the customer id and the trace headers. The KurrentDB samples trust their event namespaces.
- 28.2: `IAsyncCommandBus`, its Marten and KurrentDB implementations and `CommandForwarder` are deleted; HotelManagement sends through `ICommandBus`, and its saga tests use `InMemoryMessageBus`.
- 23.2: a Kafka message carries no source; the Kafka bus writes only the message in the value, and a handler gets `Unrouted`.
- Ogooreck goes from 1.5.0 to 1.6.0, the library and the MCP tool together, with both skill copies refreshed. The shop and sandbox tests send form bodies and cookies through Ogooreck, and read earlier responses in Then instead of copying them in `Action` steps.

Deviations:
- The Marten and Elasticsearch projections stay `IEventHandler`s; 29.5 makes them batch handlers. They become batch-aware in step 9's processor work (Oskar: "first get static methods and compiling code then the next, refactoring").
- The processor kind on the `eventdriven.processor.handle` metric is always "processor" until that work.

Checks:
- Through `ogooreck_test_run`: the root solution in Release with the CI filter passed, 1083 total, 972 passed, 111 skipped, 0 failed; `Marten.Integration.Tests` passed, 50 total, 46 passed, 4 skipped, 0 failed.
- `dotnet format` on the changed projects: no changes.

## Step 9, part 2: processors

- In: `IMessageProcessor` replaces `IEventBatchHandler` (29.6). The KurrentDB subscription gives each processor only the messages it handles, in a batch span named with the kind's verb, linked to each message's trace context (29.7). The `IEventHandler<T>` handlers run through `EventHandlersProcessor`, kind `processor`, one message at a time as before. The EF, Marten external and Elasticsearch projections are projections: each applied message gets a span under its own trace, linked to the batch span. `Project<TEvent, TView>` keeps its signature, so KurrentDB Carts didn't change.
- Deviations: the Marten external projection loads each view by id once per batch, not in one query, as its views carry no id the projection can query by; it saves once per batch, so a duplicate-insert warning now skips the whole batch's save instead of one event's. No subscription opens a poll span yet, so the apply spans link only to the batch span. The Elasticsearch projection still passes the envelope, not the message, to `Apply`, as it did before.
- Checks: root solution (Release, CI filter): 1086 total, 974 passed, 111 skipped, 1 failed: `LongPollingTests.AViewThatDoesNotCatchUpIsGivenUpOnAtTheDeadline`, a timing assertion that passed 20 runs out of 20 alone. Marten.Integration.Tests: 50 total, 46 passed, 4 skipped.


## Step 9, part 3: one bus for every sample

- `AddEventHandler` and `AddCommandHandler` are sugar over `Subscribe`: they subscribe the handler without a queue, which the store subscriptions and the in-memory bus with routes opted out deliver by type; Kafka and RabbitMQ deliver only to subscriptions on a queue. `AddCommandHandler` also registers `ICommandHandler<T>`, so controllers call their handlers directly. `MessageSubscription` carries the span name, so the handler spans keep their names.
- `AddCoreServices` no longer registers `EventBus`, `InMemoryCommandBus` or `ExternalCommandBus`; every app calls `AddMessageBus` after its modules. Deleted: `EventBus`, `IExternalEvent`, the external event producer and consumer, `InMemoryCommandBus` with its activity and metrics, `ExternalCommandBus`, the dummy external buses, `KafkaProducer`, `KafkaConsumer` and their configuration. `IEventBus` stays as the interface the buses implement.
- `EventTypeMapper` is `Core/Messaging/MessageTypeMapper` (Oskar: "Core/Events/EventTypeMapper.cs - this should be used and renamed to message tpe mapper").
- 29.1: Tickets, SmartHome, KurrentDB ECommerce, KurrentDB Simple ECommerce and MarketBasketAnalytics run on the in-memory bus with routes opted out. MeetingsManagement's two apps use the Kafka bus with routes; its controllers call their handlers; `MeetingsManagement` forwards its saved `MeetingCreated` to the bus.
- E-commerce: Carts routes `ShoppingCartCheckedOut` to `shopping_carts-external`. The old Orders flow runs on the bus: the saga's commands go through `orders-internal`; `RequestPayment` and `DiscardPayment` go to Payments' `payments-requests`, `SendPackage` to Shipments' `shipments-requests`, both declared by Orders as channels of another module; Payments and Shipments answer on `payments-responses` and `shipments-responses`, on which they declare Orders' queues. The HTTP handlers of the old Orders and `ExternalServicesConfig` are deleted. The Programs drop the Aspire Kafka clients and the old producer and consumer.
- Type names (Q18): a message inside one app keeps its class's full name; a message between apps has an explicit stable name with its version after a colon, such as `shopping_carts.shopping_cart_checked_out:v1`, registered by the writer and every reader.
- 33.4: `Core.Testing/Messaging/InMemoryBusPlugin` records what the app publishes and delivers a `Publish` step's message into an app queue (`PublishingTo`) or through the app's bus (`PublishingThroughTheBus`). `TestWebApplicationFactory` takes the bus name (in-memory by default); `ECommerce.Tests` passes `kafka`. Carts.Api.Tests no longer starts Kafka.

Deviations:
- `TestWebApplicationFactory` selects the bus through the process-wide `Messaging__Bus` environment variable, as it does for the other settings it sets.
- `ECommerce.Tests` starts its apps through one assembly fixture, `ECommerceApps`, which starts Postgres and Kafka, then Carts, Payments and Shipments, and Orders last: on Kafka, Orders checks at start that `payments-requests` and `shipments-requests` exist (25.4), and xUnit fixtures cannot depend on each other or choose their order.
- `InMemoryMessageBus.DeliverTo(queue, message)` is extra: the plugin needs to deliver into a queue whose channel the app does not own.
- Payments reads Orders' `RequestPayment` into its own `PaymentRequest`, without a payment id, and `HandlePaymentRequest` generates the id, as the HTTP endpoint did.
- The old Payments `PaymentFinalized.Create` and `PaymentFailed.Create` pass the payment id as the order id and back; this is not fixed here, as steps 11 and 12 replace the old flow.
- JVM drifts: explicit stable names for messages between apps (Q18); the Meetings forwarder; `DeliverTo`.

## Step 9, part 4: RabbitMQ, failures and faults

- The Aspire AppHost starts Shipments with its own database, and Orders waits for Payments and Shipments (Oskar: "why, if carts and orders, are started, shipemts should also").
- `Core.RabbitMQ` holds the RabbitMQ bus. `RabbitMQConnection` opens the bus's one connection when the bus starts. The bus opens consumers only for queues that have subscriptions. Failed messages are retried, then dead-lettered to `<queue>-dlq`; unreadable ones are dead-lettered at once. `DeadLetterCount` is shared by the Kafka and RabbitMQ buses.
- 24.6 faults, done in step 9 rather than step 11 (Oskar: "please do"): `MessageFaults` and `FaultyMessageBus` are in `Core.Testing/Messaging`, together with `MessageFaultsPlugin`, which wraps the app's bus and its subscriptions in an Ogooreck test. The ported tests are `MessageFaultsTests` (8), run in-memory, on Kafka and on RabbitMQ; `InMemoryMessageFaultsTests` (1); and `BrokerMessageFaultsTests` (2), run on Kafka and on RabbitMQ. `ECommerce.Tests` uses the Core `MessageFaults`; its own copies are deleted.
- Time: the JVM `ClockHolds` is replaced by `FakeTimeProvider`. Delays and slow handlings wait on that clock, and a test moves it on with `Advance`. The JVM `whenCaughtUp` is replaced by the plugin's catch-up, which waits for the delayed messages that were due.
- Removing the trace context: `MessageContext.WithoutTraceContext` makes the Kafka and RabbitMQ buses skip `traceparent`. On RabbitMQ, the client library writes that header itself, so the bus's connection gets `TraceContextRemoval`, a propagator that skips it. It is set per connection through `ConnectionFactory.TracingOptions`, as the JVM sets its `TraceContextRemoval` per bus.
- `MessageContext.PublishingAtBatchPosition` keeps the message ids derived from a batch when the faulty bus sends a batch's messages one by one.
- The Kafka consumer loop yields to the thread pool after each handled message, before it commits and polls again. Without that, the code that finished a handler's wait went on running the loop on its own thread and blocked in `consumer.Consume`. In the tests, that code was the fake clock's `Advance`, and the slow-handling fault tests hung when all Kafka test classes ran together. In an app, it could be a timer or a request thread.
- A Kafka consumer group keeps polling after an error: a failed read or a failed commit is logged, as Spring Kafka does (Oskar: "Do as Spring boot does."). After a failed commit, the message is read again from the last committed offset. The commit test is skipped until https://github.com/oskardudycz/Ogooreck/issues/58 is fixed.
- 23.2: `MessageSource` is gone. `MessageMetadata` has flat `StreamId`, `StreamPosition` and `LogPosition` fields, as Emmett's recorded message metadata, filled only by the Marten and KurrentDB subscriptions; a message from any bus has them empty. The `Stream()` helper, the queue, channel and unrouted sources and the append time are deleted, and projections read `Metadata.LogPosition` and `Metadata.StreamPosition` directly, as before step 9 (Oskar: "And why do we need to have source ?!", "just check emmett metadata", "Yes"). The red was a compile error, not a behavioural one.
- The Kafka "topic created after the start" test now waits for the reading app's "failed to read topic" log before it starts the app that creates the topic, so the read always fails first. Red with the read error caught by the outer handler: the consumer stopped and the log never came. The wait works around https://github.com/oskardudycz/Ogooreck/issues/59: the Kafka plugin can't finish an app's start while its consumer has no partitions (Oskar: "if you workaround Ogooreck limitation to the issue you added then you should put todo to update it after the issue is fixed", "yes"). The todo.md item removes the wait once the issue is fixed.
- `LongPolling.RetryIfNotFound` and `RetryUntil` take an optional `TimeProvider`, used for the deadline and for Polly's retry delays. `LongPollingTests.AViewThatDoesNotCatchUpIsGivenUpOnceTheDeadlinePasses` moves a `FakeTimeProvider` past a one-hour deadline instead of measuring 0.5 to 0.7 s of wall clock, which failed under the load of the full run (Oskar: "add it and fi it"). The red was a compile error, not a behavioural one.
- `HeldMessages` is deleted: the JVM uses only `theMessageIsDelayed`, once, so step 11 writes that step with `faultyBus.WhenDelayedMessages` (Oskar: "do it").
- KurrentDB Carts, Tickets and SmartHome controllers call their command handlers directly instead of sending through `ICommandBus`. The bus runs a handler in its own DI scope, so the `If-Match` version never reached the handler and the version the handler set never reached the request's ETag header. Calling the handler directly runs it in the request's scope, as `InMemoryCommandBus` did. Oskar, on the review finding: "Then it should cary it, that's imho the most assured way, check emmett command handler. In general probably sending command from controller is not that I recommend anymore", "so I'm fine with middleware being removed", "Check also solutions in event sourcing workshop exercises, that's how I'd shape it. If you're able then fix it, if not then do what's needed to keep them working and move on", "in other words, I'm fine with not fiing the whole world (samples) at once, but I wouldn't like to have tradeoff for worse scenario". Passing the versions explicitly is a follow-up in todo.md. KurrentDB Carts `ConfirmingACartWithAStaleVersion_IsRejected` guards the `If-Match` check: sent through the bus, a stale version got 200 OK instead of 412.

Deviations:
- The RabbitMQ bus was written before its tests were ported. The Kafka and RabbitMQ `SendsTraceContext` checks were also written before any broker test ran, so no separate red was seen for them. The RabbitMQ `TraceContextRemoval` had its red: the header was still on the message.
- On RabbitMQ, a test cannot observe the attempts made before a message is dead-lettered, and there is no dead-letter span.
- The JVM `decisions == 1` assertions are dropped from the failure tests.
- `BrokerMessageFaultsTests` doesn't check for a baggage header: the .NET buses send the customer id as its own header and send no `baggage` header.
- The JVM `KafkaMessageFaultsTests` and `RabbitMQMessageFaultsTests` test two consumers per queue. They are not ported: the .NET buses have no consumers-per-queue setting.
- A slow handling switched off while a handler is already held keeps that handler held until its time ends.
- A delayed send that fails makes the catch-up fail, rather than being logged.
- JVM drifts: no `baggage` header; no consumers-per-queue setting; the two points above on slow handlings and failed delayed sends.

Checks:
- Through `ogooreck_test_run`, with the Compose `ci` services up as in CI: the root solution in Release with the CI filter passed, 1226 total, 1115 passed, 111 skipped, 0 failed; `Marten.Integration.Tests` passed, 50 total, 46 passed, 4 skipped, 0 failed.
- `Core.Kafka.Tests` alone passed three runs in a row, 65 of 65, with all its test classes running together.
- After the step 9 review fixes, through `ogooreck_test_run` with the Compose `ci` services up: the root solution passed, 1230 total, 1119 passed, 111 skipped, 0 failed; `Marten.Integration.Tests` passed, 50 total, 46 passed, 4 skipped, 0 failed. Review: `reviews/20261208T160119_step9_review.md`, with three re-review findings open.
- After the flat stream fields replaced `MessageSource`, through `ogooreck_test_run` with the Compose `ci` services up: the root solution had 1231 total, 1118 passed, 112 skipped, 1 failed; `Marten.Integration.Tests` passed, 50 total, 46 passed, 4 skipped, 0 failed. The failure was `LongPollingTests.AViewThatDoesNotCatchUpIsGivenUpOnAtTheDeadline`, which waited 0.83 s against a 0.5 to 0.7 s range. It measures the wall clock and passed alone in Core.Tests, at 0.53 s, in the same session.
- After the re-review fixes (flat stream fields, the late-topic test, `LongPolling` on a `TimeProvider`), through `ogooreck_test_run` with the Compose `ci` services up: the root solution passed, 1231 total, 1119 passed, 112 skipped, 0 failed; `Marten.Integration.Tests` passed, 50 total, 46 passed, 4 skipped, 0 failed. The extra skip is the Kafka commit test waiting for Ogooreck issue 58. Review approved.
