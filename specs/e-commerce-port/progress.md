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

## Step 11, part 1: Payments

- The JVM `payments/**` is ported to `Sample/ECommerce/Payments/Payments`: `Payment`, `PaymentDecider`, `PaymentFacade` with `CreateCheckoutSession`, `IPaymentGateway`, the authorization read models and workers, `CaptureGatewayClient`, `AuthorizationGatewayClient`, `PaymentSummaries`, `PaymentExternalEventForwarder` and `Sandbox/SandboxPaymentGateway`. `Config.cs` and `PaymentsMessaging.cs` hold what `PaymentsConfig.java` holds: the channels `payments-requests`, `payments-responses` and `payments-internal`, the queues, the routes keyed by the order and the subscriptions per queue and type.
- Payments declares Orders' `orders-payments-responses` queue on `payments-responses` with `ecommerce.order.*`, the pattern Orders.Api's AsyncAPI description names. On Kafka the bus makes consumer groups only for subscribed queues, so Payments creates only its topics.
- Workers: `ScheduledPaymentTimeoutWorker` and `ScheduledAuthorizationExpiryWorker` run on a `PeriodicTimer` over the app's `TimeProvider`, every `Workers:Interval`. `Workers:Scheduled=false` turns them off, as the JVM `workers.scheduled` does; the tests turn them off and `Time.Passes` calls `HandleAll`.
- Payments.Api: `POST /payments/{paymentId}/checkout-session` takes the payment's tail, as the JVM `openCheckout` does. It is listed in the `payments` OpenAPI document, and the document is added to Scalar. `ApiExceptionHandler` copies the Carts one and adds 502 for `GatewayException`. The sandbox pages are MVC controllers with Razor copies of `sandbox/payments.html` and `sandbox/checkout.html`; `shop.css` and `checkout.css` are copied from the JVM.
- The old payments model, its controller, requests and tests, and the routes step 9 gave its events are deleted. The old stub `Payments.Messaging.SandboxPaymentGateway` stays, because the `ECommerce.Tests` purchase tests still use it; part 4 deletes it.
- Tests: `PaymentTests` (33), `PaymentContractTests` (4 theories, 26 snapshots), `SandboxPaymentGatewayTests` (8); in Payments.Api.Tests, the 20 skipped `PaymentsApiTests` un-skipped next to the one that already ran, 6 checkout-session tests, `SandboxPaymentsPageTests` (4), `PendingPaymentsTests` (4), `AuthorizedPaymentsTests` (5), `PaymentSummariesTests` (3), `PaymentExternalEventForwarderTests` (1) and `SandboxCheckoutInBrowserTests` (3), which run Chromium through Playwright 1.65.1, the JVM's version.
- Reds: the first Payments.Tests runs failed to compile, which is not a behavioural red: old code still referenced the deleted model, `SandboxPaymentGateway` had a method and a record both named `Session`, and Marten's source generator took `Payment` for an aggregate because it had an `Id` and an `Evolve`. The contract tests then failed on missing snapshots; they were read against the JVM snapshots and accepted. The first Payments.Api.Tests run failed on the test setup: one static `MartenPlugin` was shared by several apps, and the workers and the gateway were read from a host Ogooreck did not run. The next run failed only on the internal commands in `ExpectPublished`, described below. No product behaviour was red.

Deviations:
- The product code was written before most tests ran, so `PaymentTests`, `SandboxPaymentGatewayTests`, the checkout-session tests, the sandbox page tests, the read-model tests and the browser tests passed on the first run that compiled. No behavioural red was seen for them.
- `PaymentEvent` is an abstract record, as Carts' `ShoppingCartEvent`, instead of a static class, and `Payment.Id` is `Payment.PaymentId`. Both keep Marten's source generator away from `Payment`. The event names, namespaces and JSON are unchanged.
- The read models are inline Marten projections, not subscriptions, and the forwarder and the gateway clients are handlers called by the store subscription. Their tests append events to a Marten store instead of calling `handle` with stream positions. "Delivered twice" means appended twice. The JVM `canHandle` check becomes "later events leave the summary unchanged", and the summary version check is dropped: the summary has no version.
- The JVM `isAbout` filter has no Ogooreck equivalent. Five tests list the internal command (`ConfirmPaymentCapture`, `FailPaymentCapture`, `TimeOutPayment`, `ExpirePaymentAuthorization`) in `ExpectPublished` as the closest check (33.5), and `todo.md` keeps the exact check. The `TimingOut` and `ExpiringAuthorization` tests each start their own app, which gets its own database schema, so payments left by other tests do not time out in them.
- `PaymentsApi` reads the app's services through a small `AppServices` plugin in the test project, because Ogooreck runs a host derived from the factory it gets.
- `SandboxPaymentsPageTests` build the paid payment from Payments steps (`AuthorizePayment`, the checkout-session request, `ConfirmPaymentAuthorization`) instead of the cart and order requests, and `CapturePayment` replaces `sendPackage`. `SwitchingAFaultOffClearsItForThePayment` also checks the 303.
- `SandboxCheckoutInBrowserTests` drive Playwright directly against the app on Kestrel. The order awaiting payment is an `AuthorizePayment` published on the app's bus and a checkout-session request, instead of the customer's login, cart and checkout. "Nothing appended, nothing published" is checked as "the payment's stream is unchanged".
- `Microsoft.Playwright` is added to `Directory.Packages.props`.

JVM drift:
- Dates in the contract snapshots are written with `+00:00` where the JVM writes `Z`.
- The sandbox records amounts as `capture:200` where the JVM records `capture:200.0`.
- There is no `handleContinuingTrace`: the confirmations start their own handling trace.

Open questions for Oskar:
- The `payments` OpenAPI document needs a tag and a tag description. The JVM document does not exist yet, so the port uses "Payments" and "Checkout sessions at the payment provider, where the customer authorizes a payment". Which wording should it have?
- Should an Ogooreck issue be filed for leaving a module's internal commands out of `ExpectPublished`, as the JVM `isAbout` does? The `todo.md` item has no issue number yet.
- Orders still declares `orders-payments-responses` itself, with `#`. Payments now declares it with `ecommerce.order.*`. Should part 3 remove the Orders declaration?
- The checkout-session endpoint takes the payment's tail in the path, as the JVM order endpoint does. Should the JVM endpoint in step 10 take the tail too?

Checks:
- Through `ogooreck_test_run`, with the Compose `ci` services up: `Payments.Tests` passed, 67 of 67; `Payments.Api.Tests` passed, 47 of 47; `Sample/ECommerce/ECommerce.slnx` passed, 55 total, 27 passed, 28 skipped, 0 failed; `Sample/ECommerce/PracticalEventSourcing.slnx` passed, 331 total, 241 passed, 90 skipped, 0 failed. No old Orders or purchase test broke; the purchase tests that would need the old payments code are still skipped.
- `dotnet format` ran on the four Payments projects.
- Review: notRun.

## Step 11, part 2: Shipments

- The JVM `shipments/**` is ported to `Sample/ECommerce/Shipments/Shipments`: `Shipment`, `ShipmentDecider`, `ShipmentFacade`, `External/` (`ShipmentSummary`, `ShipmentSummaries`, `ShipmentSummaryProjection`, `ShipmentExternalEventForwarder`), `Fulfillment/` (`IFulfillmentService`, `FulfillmentServiceClient`) and `Sandbox/SandboxWarehouse`. `Config.cs` and `ShipmentsMessaging.cs` hold what `ShipmentsConfig.java` holds: the channels `shipments-requests`, `shipments-responses` and `shipments-internal`, their queues, Orders' `orders-shipments-responses` queue on `shipments-responses` with `ecommerce.order.*`, the routes keyed by the reference or the shipment, and the subscriptions per queue and type. Shipments keeps its events in Marten; EF Core is gone from Shipments.
- Shipments.Api: the sandbox warehouse page is an MVC controller with a Razor copy of `sandbox/warehouse.html` and the JVM `shop.css`. The app reads the `shipments` connection string, as Payments does, and the AppHost passes its database under that name.
- Deleted: `Shipments.Api/Controllers`, `Shipments/Packages`, `Products`, `Storage`, `Migrations`, the old `Shipments.Api.Tests/Packages` tests, the EF Core references and the routes step 9 gave the old `SendPackage`, `PackageWasSent` and `ProductWasOutOfStock`. The stub `Shipments.Messaging.SandboxWarehouse` stays, because the `ECommerce.Tests` purchase tests still use it; part 4 deletes it.
- Tests: `ShipmentTests` (24), `ShipmentContractTests` (4 theories, 22 snapshots) and `SandboxWarehouseTests` (9, on the in-memory bus with the module's declarations) in Shipments.Tests; in Shipments.Api.Tests, the 16 `ShipmentsApiTests` with `Skip` removed, `ShipmentSummariesTests` (4) against Marten and `SandboxWarehousePageTests` (17) through HTTP.
- Reds, written test-first: Shipments.Tests compiled against empty signatures and failed on behaviour: 9 decider tests found no events, and all 9 sandbox tests failed on their assertions. The contract tests failed on missing snapshots, which matched the JVM snapshots apart from the date format and were accepted. The first Shipments.Api.Tests run failed on setup: Marten refuses a projection with no `Create` methods. After the projection got its `Create` methods, the run failed on behaviour: nothing appended or published, no summary, and 404 for the page routes. Then the product code was written.

Deviations:
- As in part 1: the stream id is the shipment id, not `Shipment-<tail>`; `ShipmentEvent` is an abstract record; the summary is an inline Marten projection without a version, and the forwarder and the fulfillment client are handlers that the store subscription calls. `ShipmentSummariesTests` append events to Marten. The JVM `canHandle` test becomes "later events leave the summary unchanged", and the version check is dropped.
- `SandboxWarehouse` takes a `TimeProvider` for the package's request time, where the JVM calls `Instant.now()`. `IFulfillmentService.Request` returns a `Task`, as `IPaymentGateway` does.
- `DemoProducts` is copied into `Shipments/Sandbox`, with `SoldOut()`, because Shipments can't reference Carts, where the .NET copy lives.
- `ShipmentsApiTests` read the warehouse and the clock from the app (`AppServices`, `FakeTimeProvider`), as Payments does; the scenarios are unchanged.
- `SandboxWarehousePageTests` can't use the cart and order requests. A placed order is Orders' `ReserveStock`, and a paid order adds `RequestFulfillment`. The order-status checks become what Shipments tells Orders: `ShipmentFailed` (out of stock, rejected), nothing published (processing), and a `PackageWasSent` with the carrier (completed), which is checked with `Satisfying` on the When step's published messages because the tracking number is random. `ARejectedPackage_CancelsTheOrder` lists the internal `RejectFulfillment` as the closest check (33.5); the `todo.md` item from part 1 now names it too.
- `ECommerce.Tests/Settings.cs` sets `ConnectionStrings__shipments` in place of `ConnectionStrings__ShipmentsDatabase`, so its Shipments app starts.
- Cross-app type names follow Q18: `orders.reserve_stock:v1`, `orders.request_fulfillment:v1`, `orders.release_stock:v1`, `shipments.stock_reserved:v1`, `shipments.package_was_sent:v1`, `shipments.shipment_failed:v1`. The old Orders still registers `shipments.package_was_sent:v1` for its own old `PackageWasSent`; part 3 deletes that.

JVM drift:
- Dates in the contract snapshots are written with `+00:00` where the JVM writes `Z`.
- There is no `handleContinuingTrace`: the warehouse's confirmations start their own handling trace.

Open questions for Oskar:
- `DemoProducts` now has two copies, in Carts and in Shipments. Should part 3 move it into `Shop.Pages`, or somewhere both modules can reference?
- Orders still declares `orders-shipments-responses` itself. Shipments now declares it with `ecommerce.order.*`. Should part 3 remove the Orders declaration, as asked for payments?

Checks:
- Through `ogooreck_test_run`, with the Compose `ci` services up: `Shipments.Tests` passed, 55 of 55; `Shipments.Api.Tests` passed, 37 of 37; `Sample/ECommerce/PracticalEventSourcing.slnx` passed, 406 total, 332 passed, 74 skipped, 0 failed. No old Orders or purchase test broke.
- `dotnet format` ran on the four Shipments projects and `ECommerce.Tests`; `dotnet build Sample/ECommerce/ECommerce.AppHost` passed.
- Review: notRun.

## Step 11, part 3: Orders

- The JVM `orders/**` is ported to `Sample/ECommerce/Orders/Orders`: `Order`, `OrderDecider`, `OrderSaga`, `OrderMetrics`, `PaymentTerms`, `Messaging/OrderFacade`, the views `CustomerOrders/`, `OrderStatuses/`, `Pending/` and `Unpaid/` as inline Marten projections, and `UnpaidOrdersWorker` with `ScheduledUnpaidOrdersWorker`, shaped as the Payments workers. `OrdersMessaging.cs` declares `orders-internal` and the routes to `payments-requests` and `shipments-requests` (another module's channels). It no longer declares the reply queues; Payments, Shipments and Carts declare them. The saga skips a reply whose reference is not an order (`ecommerce.order.*`).
- `core/identifiers/Urns.java` is `Core/Ids/Urns.cs`; Carts' `RoutingKeyOf` uses it. `CommandHandler` in Core.Marten takes an optional `appended` callback, the JVM `CommandHandlingMetrics.appended`, which `OrderMetrics` uses. `ViewNotCaughtUpException` is in `Core/Projections`, and Orders.Api answers it with 503, `Retry-After: 1` and the reason as the detail. `InMemoryBusPlugin.PublishingTo` takes several queues.
- Orders.Api: the endpoints of step 3 now work; the checkout-session endpoint calls Payments.Api through a typed `PaymentsClient` (`Payments:BaseAddress`, which the AppHost sets) and answers 303 to the session, 404, 409 or 502. The pages are Razor views of `orders.html`, `order-placing.html` and `order-status.html`; the status page uses `Request.IsHtmx()` from the `Htmx` package. The layout, header, `shop.css` and `htmx.min.js` moved into the new `Sample/ECommerce/Shop.Pages` Razor class library, which Carts.Api and Orders.Api reference; the solutions list it.
- Deleted: the old Orders model, controllers, requests and tests, and `init-kafka` from the root `docker-compose.yml`.
- Tests: Orders.Tests 122 (`OrderTests` 67, `OrderSagaTests` 19, contracts and id serialization); `UrnsTests` 16 in Core.Tests; Orders.Api.Tests 53 (the four view test classes, the remaining `OrdersApiTests`, `AReplyForAnotherRequesterIsSkipped`, the 503 test and the two gauge tests).
- Reds: `UrnsTests`, Orders.Tests and Orders.Api.Tests all failed on behaviour first (not implemented, nothing sent, no view documents, 503 for missing status views). The contract snapshots matched the JVM ones apart from the date format and were accepted. The view classes were written before their tests ran; their first run was red because the projections were not registered yet.
- Left out of Orders.Api.Tests for `ECommerce.Tests` (part 5), because their setup needs Payments or Shipments: the seven `PayingNow` tests, `CancelOrder_Succeeds_WithAcceptedAndReleasesTheStock_ForUnpaidOrder`, `CancelOrder_Succeeds_WithAcceptedButChangesNothing_ForCompletedOrder`, `CancelOrder_Succeeds_WithAcceptedButChangesNothing_ForPaidOrderNotSentYet`, `GetCustomerOrders_Succeeds_WithTheNewestOrderFirst`, `GetOrderStatus_Succeeds_WithOutOfStockAndOnlyCancel_WhenAProductIsOutOfStock`, `GetOrderStatus_Succeeds_WithPayNowStill_AfterTheProviderFailedToOpenTheSession`, `GetOrderStatus_Succeeds_WithTheCarrierAndNoActions_ForCompletedOrder`, `TheOrderPageOfACompletedOrderStopsChecking`, `TheOrderPageOfAnOrderOutOfStockSaysSoAndOffersOnlyToCancel`, `TheOrderPageOfACompletedOrderShowsItsCarrier`, `TheOrdersPageLinksEachOrderWithItsProgress`, `TheOrdersPageNamesEachOrderByTheCustomersOrderNumber`, `TheOrderPageNamesTheOrderByTheCustomersOrderNumber`.

Deviations:
- The 503 test deletes the order's status document through the app's Marten store, instead of holding the projection with `SubscriptionFaults` (part 5).
- The gauge tests place the order (or fail its payment) in the When step and check the increase with `ExpectMetric`, because Ogooreck can't check a gauge's level (issue 51).
- `OrderSagaTests` compare the sent messages by their JSON, because records holding arrays don't compare by value.
- `Orders.Messaging.PaymentId` is internal, so `ECommerce.Tests` doesn't see two public `PaymentId` types. `PurchaseTests.OrderPlaced()` passes the typed `OrderId`.
- The order's events are stored in streams `Order-<tail>` (`StreamIdentity.AsString`). Views keep their own documents and map to the step 3 response records.
- The view tests append events to Marten; the JVM `OrderCanceled` with a null payment id uses the order's payment id, because the id is not nullable here.
- `ShopController`'s header types moved to `Shop.Pages` as `ShopHeader`, `ShopLayout` and `LoggedInCustomer` (its cookie name is `LoggedInCustomer.Cookie`).
- `DemoProducts` has a third copy, in `Orders.Api/Shop`.

JVM drift:
- Dates in the contract snapshots are written with `+00:00` where the JVM writes `Z`.
- No `handleContinuingTrace` for `CloseUnpaidOrder`.
- The checkout-session endpoint keeps the step 3 metadata (200), while it answers 303 as the JVM does.

Open questions for Oskar:
- Kafka consumer groups come from the queues an app declares. Orders no longer declares `orders-payments-responses`, `orders-shipments-responses` or `orders-shopping_carts-external`, so on Kafka the Orders app has no consumer group for them. Should part 5 let an app subscribe to a queue another module declares, or should Orders declare them again?
- `DemoProducts` now has three copies (Carts, Shipments, Orders.Api). Move one into `Shop.Pages`?

Checks:
- Through `ogooreck_test_run`, with the Compose `ci` services up: Orders.Tests 122 of 122; Orders.Api.Tests 53 of 53; Core.Tests 102 of 102; `Sample/ECommerce/PracticalEventSourcing.slnx` 533 total, 505 passed, 28 skipped (the purchase tests), 0 failed.
- `dotnet format` ran on the changed projects; `dotnet build Sample/ECommerce/ECommerce.AppHost` passed.
- Review: notRun.

## Step 11: handlers by type and reader-owned queues (spec r24)

- Parts 1 to 3 had Payments, Shipments and Carts declare Orders' reply queues, as spec r23 "Who declares what" said, so on Kafka Orders had no consumer groups. The spec misread the article, whose code says "Each module creates its own response queue" (Oskar: "queue is declaredn and bound by orders, exchange is defined by payments", "Then you wrote spec wrongly"). Spec r24: the owner declares its exchange or topic; each reader declares and binds its own queue (RabbitMQ) or consumer group with a key pattern (Kafka).
- Handlers are registered by message type with `AddEventHandler`/`AddCommandHandler` over `AddMessageHandler`, replacing `Subscribe<,>(queue)` (Q15); what an app listens to is declared per broker; the in-memory bus has no queues (Oskar: "Dude, no queues, but we could have channels, or need to have a way to explicitly tell what we're subscribing to, right? That's also why I said Subscribe is wrong term, as subscription is not per event or command but topic/exchange/event store", "the other option is to register message handlers in DI as AddCommand/EvenHandler which is syntactic sugar on top of AddMessageHandler And keep the specific for queues setup as a separate specific for messaging system", "Makes sense to me").
- A message reaching an app through two listeners runs its handlers twice; handlers must be idempotent for now, the alternatives are in `to-discuss.md` 21 (Oskar: "Let's go with 3 for now, but note down to discuss that.. Still it may be fine to also add 1 as an option, right?"). The JVM changes are in spec "JVM changes" and todo step 10 (Oskar: "note down also further changes to JVM").

## Step 11, part 3b: handlers by type

- Handlers are registered by message type for the whole app: `AddMessageHandler<TMessage, THandler>()` and `AddMessageHandler<TMessage>(delegate)` in `Core/Messaging/Config.cs`, with `AddEventHandler` and `AddCommandHandler` calling them. `MessageSubscription` is now `MessageHandler` (no queue); `Subscribe<...>` and `MessageQueue` are deleted. The buses, `MessageProcessor` (Marten and KurrentDB subscriptions) and the faults plugin call the handlers of the message's exact type; a type with none is skipped.
- Listening is declared per broker by the app: `AddKafkaMessageBus(configuration, kafka => kafka.ConsumerGroup(name, topic, keys = "#"))` (`KafkaConsumerGroups`/`KafkaConsumerGroup`) and `AddRabbitMQMessageBus(configuration, rabbit => rabbit.Queue(name, boundTo, pattern = "#"))` (`RabbitMQQueues`/`RabbitMQQueue`). Kafka makes a consumer and a `<group>-dlt` per group and skips a record whose key does not match `keys`. RabbitMQ declares and consumes every declared queue, also one with no handler yet (its messages are acknowledged and skipped); it still declares the exchange a queue binds to, so a reader can start before the owner.
- In-memory bus: no queues. Publish checks the route (unless `Messaging:InMemory:Routes=none`, now `InMemoryMessageBusOptions.ChecksRoutes`) and delivers to every handler of the type. `InMemoryBusPlugin.PublishingTo(queues)` is replaced by `ReceivingFromOtherModules()`, whose Publish step hands the message to the handlers of its type through `InMemoryMessageBus.Receive`, without routing.
- E-commerce: Payments, Shipments and Carts no longer declare Orders' queues; no module declares queues. Orders.Api declares `orders-payments-responses`, `orders-shipments-responses` (key/pattern `ecommerce.order.*`), `orders-shopping_carts-external` (`#`) and `orders-internal`; Payments.Api and Shipments.Api their `*-requests` and `*-internal`; Carts.Api reads nothing from the bus. All four apps register Kafka and RabbitMQ. `OrderSaga` no longer checks that a reply is for an order.
- MeetingsSearch.Api declares the `meetings_search-meetings-external` consumer group on `meetings-external`. HotelManagement and the other single-process samples needed no change beyond the tests.

Deviations:
- `KafkaConsumerGroups` is kept as the name of the Kafka declaration builder instead of being deleted.
- MeetingsManagement now publishes its own `Meetings.Messaging.MeetingCreated` (same stable name `meetings.meeting_created:v1`), mapped from the stored event. With one handler registry, the in-memory bus handed the forwarded stored event back to its forwarder, which recursed until a stack overflow.
- `AReplyForAnotherRequesterIsSkipped` is removed from Orders.Api.Tests: the in-memory bus has no key filter and the saga check is gone, so `new OrderId(invoice urn)` now throws. The key filter is proven by `ARecordWhoseKeyDoesNotMatchTheConsumerGroupsKeysReachesNoHandler` (Kafka) and `ResponseReachesOnlyTheQueueWhosePatternMatches` (both brokers); the Orders scenario is left for part 5's broker tests.
- `RabbitMQMessageBusRestartTests.WaitingMessagesAreHandledAfterARestart`: the reader declares its queue and stops, a publisher app without a queue publishes, the reader restarts and handles them (a declared queue is now always consumed).

JVM drift:
- `EveryQueueBoundToTheChannelGetsTheMessage`, `ResponseReachesOnlyTheQueueWhosePatternMatches`, `AStarMatchesOneWordAndAHashMatchesAnyNumberOfWords` and `AQueueBoundToAnotherChannelGetsNothing` moved from `MessageBusTests` to `BrokerMessageBusTests` and are two reader apps, each with its own handlers and queue or consumer group; they no longer run in memory.
- The dead-letter tests `AlwaysFailingHandlerSendsTheMessageTo...AfterTheLastRetry` (Kafka and RabbitMQ) use two apps, billing and shipping, instead of two queues in one app.
- New .NET test with no JVM counterpart: `ARecordWhoseKeyDoesNotMatchTheConsumerGroupsKeysReachesNoHandler`.

Open questions for Oskar:
- An app whose event store handler forwards a stored event to the bus as the same type now gets it back in memory (MeetingsManagement did). Is a separate outgoing message type the rule, or should event store handlers and bus handlers be registered apart?
- On Kafka and RabbitMQ, an app that listens to a channel carrying a type that also comes from its event store runs the same handlers for both. No sample does this now; should the start fail when a listened type is also a stored event type?

## Step 11, part 4: gateway and browser tests

- `Sample/ECommerce/ECommerce.Gateway` is a YARP project (`Yarp.ReverseProxy` 2.3.0 in `Directory.Packages.props`). Its routes come from `appsettings.json`: `/shop/customers/{customerId}/orders/**` and `/customers/{customerId}/orders/**` (the Pay now form posts there) to Orders.Api; the other `/shop/**` paths and `/_content/**` (the `Shop.Pages` assets) to Carts.Api; `/sandbox/payments/**`, `/sandbox/checkout/**` and `/css/**` to Payments.Api; `/sandbox/warehouse/**` to Shipments.Api. Every route keeps the original `Host`, so Orders.Api builds the checkout's way back on the gateway's origin. The destinations are in configuration (ports 5500 to 5503); the gateway listens on 5504. The AppHost adds it as `gateway` with references to the four apps and passes each destination as `ReverseProxy__Clusters__<app>__Destinations__<app>__Address`. It is in `EventSourcing.NetCore.slnx`, `ECommerce.slnx` and `PracticalEventSourcing.slnx`.
- `ECommerce.Tests`: each app specification has an `AppServices` plugin that hands out its test server's handler. `GatewayApi` runs the gateway in process and replaces `IForwarderHttpClientFactory` with `TestServersForwarderHttpClientFactory`, which picks the handler of Carts, Orders, Payments or Shipments by cluster id. Orders' `PaymentsClient` sends to the Payments test server's handler.
- Tests: `GatewayTests` (`AShopperLoggedInOnTheCartPagesSeesTheirOrdersThroughTheGateway`, and `TheGatewaySendsOrderPagesToOrdersAndCartPagesToCarts` with six pages); `ShopInBrowserTests` (2) drive Chromium through Playwright directly, against the gateway on Kestrel (`ShopInBrowser`, `Customer`, `WarehouseKeeper`, `Chromium`); `ShopTelemetryInBrowserTests` (7) are ported and skipped with `Grafana not set up yet`.
- Product fix: the shop layout's `htmx-config` meta rendered `System.String[]` instead of the `morphIgnore` list, so each refresh of the order page closed the open ids. It now has the JVM's `content`.
- Reds: `GatewayTests` failed with 404 for every page and for the login before the routes existed. `ACustomerOpensTheIdsOfTheirOrderAndCopiesTheOrderId` failed because the copy button was hidden after the refresh (the layout fix above). `ACustomerLogsInBuysTwoProductsAndPaysOnTheSandboxPage` still fails, see the open question.

Deviations:
- The gateway also routes the sandbox pages, the Orders API path of the Pay now form and the static files, because the browser tour pays on the sandbox page and sends the package on the warehouse page on one origin.
- `TheGatewaySendsOrderPagesToOrdersAndCartPagesToCarts` is a theory over six pages and tells the apps apart by each page's heading or title.
- The browser tests take no screenshots, and their browser steps do not take part in a test trace. `APurchaseReachesGrafanaAsOneTraceAsMetricsAndAsLogs` has only its browser part; its Grafana checks come with the Grafana setup. `TheWarehouseSendingThePackageCompletesTheOrderOnTheCustomersPageInPlace` marks the page before the When step, where the JVM marks it after each browser step.
- `swaggerUiShowsTheWebApiOfEachModule` and `springwolfUiShowsTheChannelsAndCanPublish` are not ported: each .NET app serves its own Scalar page, so no single gateway path shows them. The gateway's developer-tool links belong to the Aspire discussion.

JVM drift:
- The JVM runs `ShopInBrowserTests` on the in-memory bus; .NET runs them on Kafka, as `ECommerce.Tests` uses real messaging.
- The JVM has no gateway yet (JVM issue 97).

Open question for Oskar:
- On Kafka the order page shows Pay now as soon as Orders places the order, before Payments has handled `AuthorizePayment`. A shopper who presses Pay now at once gets 404 from Payments.Api's checkout-session endpoint (seen in the spans: the request came about 60 ms before `handle AuthorizePayment`). With a two-second wait before Pay now, the whole tour passes. The JVM has the same gap on Kafka, but its views catch up later, so its tests do not hit it. Options: the Payments.Api endpoint long-polls until the payment exists, as Orders.Api does for its views; Orders.Api retries a 404 from Payments until its long-polling deadline; or the order offers Pay now only after Payments tells Orders the payment is pending, which needs a new message in both platforms. `ACustomerLogsInBuysTwoProductsAndPaysOnTheSandboxPage` stays red until this is decided.

Checks:
- Through `ogooreck_test_run`, with the Compose `ci` services up: `ECommerce.Tests` 71 total, 35 passed, 35 skipped, 1 failed (`ACustomerLogsInBuysTwoProductsAndPaysOnTheSandboxPage`); `Sample/ECommerce/PracticalEventSourcing.slnx` 548 total, 512 passed, 35 skipped, the same 1 failed.
- `dotnet format` ran on `ECommerce.Gateway`, `ECommerce.Tests` and `ECommerce.AppHost`; `dotnet build Sample/ECommerce/ECommerce.AppHost` passed.
- Review: notRun.

## Step 11: decisions after parts 3b and 4

- MeetingsManagement keeps the outgoing `Meetings.Messaging.MeetingCreated` from part 3b. The cause was not the forwarder recursing on its own: its handler, registered by type, published the type it handles, and the in-memory bus calls every handler of a published type. Oskar: "same story as for our internal => external in e-commerce". To-discuss 24.
- Pay now before Payments has the payment: Payments' checkout-session endpoint long-polls until the payment exists. Oskar: "Ok, go for now, and try to complete this step till the end noting down decisions for me later to discuss if you can sanely workaround them and review those decisions later". To-discuss 22.
- Channel provisioning stays as it is; to-discuss 23. Carts' hand-written subscription; to-discuss 25. Swagger UI and Springwolf tour tests; to-discuss 26.

## Step 11, part 5: purchase and the rest

What was done:
- Payments.Api `POST /payments/{paymentId}/checkout-session` long-polls until the payment exists, so Pay now pressed right after the order was placed no longer gets 404. `ACustomerLogsInBuysTwoProductsAndPaysOnTheSandboxPage` passes.
- MeetingsManagement: a test checks that `MeetingCreated` is published on the in-memory bus; the handler takes a `TimeProvider`.
- Customer id of the request (spec 23.4), as the JVM's `CustomerOfTheRequest`: `UseCustomerOfTheRequest` in `ECommerce.ServiceDefaults` sets the customer from `/customers/{id}` and `/shop/customers/{id}`; `MessageContextSessionFactory` stores it as a Marten header; `MartenEventPublisher` and the Carts external subscription carry it on; `CommandHandler.HandleForTheCustomerOfTheStream` takes the customer over from the stream for the commands the JVM handles with `handleContinuingTrace` (payment confirmation, package sent, fulfillment rejected, delivery, closing unpaid orders).
- `PurchaseTests` are abstract under `DurablePurchaseTests`, with `PurchaseOnKafkaTests` and `PurchaseOnRabbitMQTests` (30 tests each, none skipped). `DurablePurchaseTests` adds `ASubscriptionFailingOnceAfterTheCaptureStillCountsTheRevenueOnce` and `ThereIsNoOrderMetricsSubscription`.
- `ECommerceMessagingTests` (12) are ported.
- `OrdersAcrossAppsTests` (21): the Orders PayNow, CancelOrder, GetCustomerOrders, GetOrderStatus and page tests, against the four apps on Kafka, and `AReplyForAnotherRequesterNeverReachesOrders`, which replaces `AReplyForAnotherRequesterIsSkipped`: a `PaymentAuthorized` for an invoice URN, published by Payments, never reaches Orders' handlers, because the Orders consumer group reads only `ecommerce.order.*` keys.
- `SubscriptionFaults` in `Core.Testing/Subscriptions`: `FailOnceAfterHandling`, `FailEveryWrite` and `SlowWrite`, matched by subscription, event type and customer, with `SubscriptionsHandling` and `DeliveriesOf`. `FaultyMartenEventPublisher` overrides the publisher's per-event `Handle` (now `protected virtual`) and keeps the `MartenEventPublisher` subscription name, so checkpoints keep their names. `AddSubscriptionFaults` and `SubscriptionFaultsPlugin` register it. `SubscriptionFaultsTests` (4) are in `Marten.Integration.Tests`. `Core.Testing` now references `Core.Marten`.
- The stubs `Payments/Payments/Messaging/SandboxPaymentGateway.cs` and `Shipments/Shipments/Messaging/SandboxWarehouse.cs` are deleted. The old topic settings were already gone from the appsettings; the commented-out `kafka_topics` lines (Carts, Payments, Shipments) are removed from the AppHost.
- Orders.Api: the `PaymentsClient` has no standard resilience handler (`RemoveAllResilienceHandlers`, `EXTEXP0001` suppressed in `Orders.Api.csproj`). With the fake clock its retry of a 502 waited forever, and a deliberate 502 from the provider must not be retried.

Reds seen:
- The long-polling test returned 404 before the endpoint waited; the MeetingCreated test failed before the publish.
- The four customer-id tests failed because no message carried the customer id.
- Kafka: the stock reservation was not held by the delay fault (no customer id on `StockReserved`), and checkout lost correlation and causation before the Carts forwarder ran inside `MessageContext.Handle`.
- RabbitMQ: `ExpectNothingAppended` saw expiries of other tests.
- Two PayNow tests hung on the 502 retry.
- `AReplyForAnotherRequesterNeverReachesOrders` failed with the key filter removed from the Orders consumer group.
- `SubscriptionFaultsTests`: all four failed on behaviour with faults that did nothing. Then two more reds: the faults were not hit while the subscription took the subclass name, and a test helper used synchronous Marten LINQ.
- `ACustomerWhoNeverPaysLeavesTheOrderUnpaidWithTheStockStillHeld` failed in the full run, on `ExpectCorrelatedTrace`: the timeout worker also timed out payments that other tests had left open (four `handle TimeOutPayment` spans with different correlations in one trace).
- Passed at once: the 12 messaging tests (after fixing a comparison), 17 of the 21 Orders tests, and both `DurablePurchaseTests`. `ASubscriptionFailingOnceAfterTheCaptureStillCountsTheRevenueOnce` failed with the faults plugin removed from the shop.

Deviations:
- 32.8: the Orders.Api 503 test still deletes the status document. The Orders projections are inline, so no subscription holds them and `SubscriptionFaults` with `NotWaitingFor` cannot hold the status view.
- `ThereIsNoOrderMetricsSubscription` reads the gauges with a `MeterListener` and checks that some reading is positive (closest check, Ogooreck issue 51). Each Orders app registers its own gauges on the shared meter, so the test cannot tell the readings of its shop apart.
- `ASubscriptionFailingOnceAfterTheCaptureStillCountsTheRevenueOnce` checks the appended `OrderPaymentCaptured` through the customers' recorder (closest check for `expectAppended`, Ogooreck issue 53).
- `SubscriptionFaultsTests`: the handler counts deliveries and marks the counter as handled; there is no projection to roll back, because a .NET handler commits its own session. The fourth test adds a second Marten subscription named `OtherEventPublisher`.

Decisions to review:
- `PurchaseTests` and `OrdersAcrossAppsTests` move the shared fake clock 30 days on when each test ends, so payments, authorizations and unpaid orders left open by one test do not time out inside the next test's trace. The product is unchanged; the cause is the clock and workers that the tests of a shop share.
- `SubscriptionFaults.SubscriptionsHandling` lists the subscriptions that were delivered an event of the type, because a `MartenEventPublisher` takes every event.
- `SlowWrite` holds until the fault's clock passes the set time or the fault is switched off, checking every 10 ms.
- The customer is taken over from the latest event that has one, as the checkout session is opened over HTTP without a customer.
- `HandleForTheCustomerOfTheStream` instead of the JVM's `handleContinuingTrace`: only the customer is taken over, not the trace, as continuing the trace moved the messages out of the When step's trace.
- The recording filter `RecordOnlyMessagesAbout` per shop and one xUnit collection per Kafka shop, so the tests of a shop do not run in parallel.
- `RemoveAllResilienceHandlers` on the Payments client.
- `RecordCheckoutSession` is left out of the published messages list, as .NET does not publish it; "covers every command type" became "covers every received message type".
- The test-side handler that records the payment replies Orders reads is moved before the saga's handlers.
- The ETag of the first checkout is 1, where the JVM uses 0, and prices are fixed.

JVM drifts:
- Unported JVM telemetry: `command.handle` spans, `eventdriven.*` metrics, `expectAppended` by metric and the causation checks that rely on them.
- Traces use the .NET span names and have no continuing trace.
- The JVM also has `PurchaseInMemoryTests`; .NET has no in-memory purchase run (33.1).

Checks (through `ogooreck_test_run`, with the Compose `ci` services up, one at a time):
- `ECommerce.Tests`: 136 total, 129 passed, 7 skipped (`ShopTelemetryInBrowserTests`, `Grafana not set up yet`), 0 failed. One earlier MCP run also reported every test a second time as failed with no message after all had passed (exit code 2); plain `dotnet test` and the next MCP run passed.
- `Sample/ECommerce/PracticalEventSourcing.slnx`: 614 total, 607 passed, 7 skipped, 0 failed.
- `Sample/MeetingsManagement/MeetingsManagement.slnx`: 6 passed.
- `Core.Tests`: 98 passed.
- `Marten.Integration.Tests` without `Category=SkipCI`: 54 total, 50 passed, 4 skipped (existing `Skip` attributes), 0 failed.
- `dotnet build EventSourcing.NetCore.slnx`: 0 errors, 1 warning (CS0162 in an MSBuild temp file of Orders.Api).
- `dotnet format` ran on Core.Marten, Core.Testing, Marten.Integration.Tests, `PracticalEventSourcing.slnx` and `MeetingsManagement.slnx`.
- Review: notRun.

## Step 11: review fixes

What changed (review `reviews/20261209T073451_step11_review.md`):
- Step-1, Standards-1: CI installs Chromium with its system packages after the Release build (`pwsh Sample/ECommerce/ECommerce.Tests/bin/Release/net10.0/playwright.ps1 install --with-deps chromium`), as the JVM CI installs the Chromium packages with `playwrightInstallDeps`; .NET also downloads the browser. `Payments.Api.Tests` uses the same Playwright version, so one install serves both. `Sample/ECommerce/README.md` says how to install it locally.
- Step-2: `OrdersAcrossAppsTests` checks the PayNow Conflict, BadGateway and both NotFound answers with `ExpectError` again, and `APaymentCanceledAfterTheOrderWasCanceledIsNotLeftToExpire` has `ExpectNothingAppended()` again. All pass with no product change: the 30-day clock move between tests (part 5) already keeps other tests' expiries out.
- Step-3: `CartPaymentAndShipmentCommandsRecordNoOrderMetrics` checks the whole published checkout reaction and the handling spans (`handle AuthorizePayment`, `handle ReserveStock`) next to the two metrics. A `todo.md` follow-up keeps the `eventdriven.command.handle` check (33.5).
- Step-4, Standards-2: `init-kafka` and its old topics are gone from `Sample/ECommerce/docker/docker-compose.yml`.
- Step-5: `ScheduledWorkersTests` (Payments.Api.Tests) and `ScheduledUnpaidOrdersWorkerTests` (Orders.Api.Tests) start an app with `Workers:Scheduled` on and its own fake clock, advance the clock and read the outcome with `Eventually`: the payment is expired at the sandbox provider; the order whose payment failed is canceled. `Workers:Interval` is bound to `WorkersOptions` (replacing `WorkersInterval`) and validated on start while the workers are scheduled, so zero or a negative interval stops the start with an `OptionsValidationException` that names `Workers:Interval` (theory with `00:00:00` and `-00:01:00` in both apps).
- Step-6: Orders.Api's `PaymentsClient` turns any other failing Payments answer and an unreadable checkout session into `GatewayException`, so the client gets 502 through `ApiExceptionHandler`. `OrdersApiTests.PayingNow` covers a 400, a 503 and an unreadable session from a stand-in Payments (`PaymentsAnswers`, the Payments client's primary handler in Orders.Api.Tests).
- Step-7: `CommandHandler` uses one Marten session to read and write in every path. `HandleForTheCustomerOfTheStream` reads the stream with the write session, then sets the stream's customer header on that session before appending (Marten applies session headers at `SaveChangesAsync`). New test: `EventsOfACommandForTheCustomerOfTheStreamCarryTheCustomerOfItsEarlierEvents`.
- Step-8: Payments.Api and Shipments.Api map `/health` (`MapDefaultEndpoints`, Development only) with a `started` check (`AppStartedHealthCheck` in ECommerce.ServiceDefaults), healthy once `ApplicationStarted` has fired, which is after every hosted service, including the Kafka or RabbitMQ bus that creates its channels, has started. The AppHost adds `WithHttpHealthCheck("/health")` to both, so the existing `WaitFor` of Orders.Api and the gateway waits for that. `HealthTests` in both test projects.
- Standards-3: README.md and Sample/README.md link `Sample/ECommerce/Orders/Orders/OrderSaga.cs` and say every service keeps its events in Marten (no ECommerce module uses EF Core now). Sample/ECommerce/README.md lists the gateway among what the AppHost starts.
- Standards-4: `OrderMetrics` creates its instruments on a meter from the host's `IMeterFactory`. `ThereIsNoOrderMetricsSubscription` reads only the gauges of its own Orders app's meter and checks that its single reading is positive.
- Standards-5: the EF Core references are removed from `Payments.Api.csproj`; `Directory.Packages.props` keeps them, as other samples use them.

Decisions to review:
- Step-8 is on hold (Oskar is choosing between auto-provisioning and up-front creation of channels, and the health endpoints may be renamed). The changes listed above were made before the hold and are left in place; the review keeps Step-8 open. The start-time check of another module's channel (spec 25.4) is unchanged.
- Step-6: Payments answers other than 404, 409 and 502, and an unreadable session, are reported as 502 Bad Gateway, the upstream failing. The tests use a stand-in for Payments.Api's answers, because the real Payments.Api never gives a 400, a 503 or an unreadable body to this request.
- Step-8: "started" means the host's `ApplicationStarted`, not a flag on the bus. It needs no Core change and covers every transport.
- Step-7: the customer is also kept in the message context (`MessageContext.ForCustomer`) while appending, as before, next to the session header.
- Standards-4: the gauges still block on the async Marten count. Keeping counts in the app would need loading them from the database at start and keeping them right across instances; that is not a small change.
- Step-5: the scheduled-worker tests use `Eventually` on a read (sandbox payments page, order status), because the workers run outside any test step's trace, so `ExpectPublished` can't see their messages. Only the payment timeout worker of Payments has such a test; the authorization expiry worker shares its loop.
- Step-3: the test repeats the published reaction and trace of `CheckingOutTheCartPlacesTheOrderHoldsTheStockAndWaitsForTheCustomerToPay` as its closest check.

Reds seen:
- `PayingNow` (3): 500 instead of 502 for each Payments answer.
- `StartingWithScheduledWorkersAndNoPositiveInterval_FailsNamingTheSetting` (Payments, 2): the app started. The Orders copy was written after the shared change and passed at once.
- `ThereIsNoOrderMetricsSubscription` (Kafka and RabbitMQ): no gauges on the Orders app's own meter.
- `EventsOfACommandForTheCustomerOfTheStreamCarryTheCustomerOfItsEarlierEvents`: no customer header with one session before the header was set.
- Payments `HealthTests`: 404. The Shipments copy was not run red first.
- The first Orders scheduled-worker test expected `ClosedUnpaid`; the order ended `Canceled`, which is right for an order that was never confirmed. The test was wrong and now expects `Canceled`.
- Passed at once: the restored Step-2 checks, the Step-3 checks, both scheduled-worker tests (the workers already worked).
- One MCP run of the Step-2 tests listed the six passed tests a second time as failed with no message (exit code 2), as in part 5; plain `dotnet test` passed 6 of 6, and every later MCP run passed.

Checks (through `ogooreck_test_run`, Compose `ci` services up, one at a time):
- `Orders.Api.Tests` 58 of 58; `Payments.Api.Tests` 52 of 52; `Shipments.Api.Tests` 38 of 38; `ECommerce.Tests` 136 total, 129 passed, 7 skipped (`ShopTelemetryInBrowserTests`, Grafana not set up yet).
- `Sample/ECommerce/PracticalEventSourcing.slnx` 625 total, 618 passed, 7 skipped, 0 failed.
- `Core.Tests` 98 of 98.
- `Marten.Integration.Tests` without `Category=SkipCI`: 55 total, 51 passed, 4 skipped (existing `Skip` attributes).
- `dotnet format` on Core.Marten, Marten.Integration.Tests and `PracticalEventSourcing.slnx`: no changes. `dotnet build` of the AppHost passed; the AppHost was not run.

## Step 11: channel owners, health endpoints and the 503

Oskar, on a missing topic at start: "we should either do it upfront or autoprovision when we see the resource". On auto-provisioning by a publisher: "not acceptable, are you mad? It should wait for payments to set it up. or it should be some dedicated \"provisiioner\", modules should only provision their own stuff. Isn't that best practice? Each module should be idempendent." On the endpoints: "is /alive a naming convention in aspire and kubernetes? Folllow best pracitces here." On which apps get health checks in the AppHost: "only those that they need to create their stuff, so those that depends, do also research how other is doing it". On the 503 test: "then drop this test". On the stand-in Payments: never mock.

What changed:
- RabbitMQ: a reader no longer declares the owner's exchange it binds to. At start the bus checks that every exchange of another module it publishes to or binds a queue to exists, before it creates anything, and fails the start naming the missing one; it never creates it (spec 25.4). New test `AListenerOnAnotherModulesChannelThatDoesNotExistFailsTheStartNamingIt` in `Core.RabbitMQ.Tests`; red first with the old bus, which started and created the exchange.
- Kafka: unchanged. A consumer group on another module's topic waits until the owner creates it, as `AConsumerGroupReadsItsTopicOnceAnotherModuleCreatesItAfterTheStart` (step 9) guards. A start check for it was tried and reverted because that test failed.
- Health endpoints follow the ASP.NET Core docs' Kubernetes names: `/healthz/ready` runs every check, `/healthz/live` only the `live` ones. `AddDefaultHealthChecks` adds the `started` check (`AppStartedHealthCheck`) for every app; Payments.Api and Shipments.Api call it next to their Marten daemon check; Carts.Api and Orders.Api map the endpoints too. `HealthTests` in the four API test projects check both endpoints; all eight were red with 404 first.
- AppHost: Carts, Payments and Shipments have `WithHttpHealthCheck("/healthz/ready")`; Orders waits for all three, since it publishes to or reads their channels. Other apps wait only for their database and Kafka, as eShop's AppHost does.
- 503: the order-status path that answered 503 when the view had not caught up, `ViewNotCaughtUpException`, `OrderFacade.IsPlaced` and the test `AnOrderWhoseStatusViewHasNotCaughtUpAnswersServiceUnavailable` are removed (spec 32.8 dropped). The OpenAPI document keeps the 503 with `Retry-After` of spec 14.7.
- The stand-in Payments (`PaymentsAnswers`) and its three `PayingNow` tests are removed.

Decisions to review:
- The documented 503 stays because spec 14.7 and its test, matching the JVM document, are agreed; Orders.Api can no longer answer it.
- `PaymentsClient` still maps other Payments answers and an unreadable session to 502; no test covers those paths now.
- Outside the AppHost, the start order is the deployer's job until a dedicated provisioner exists (to-discuss 23).

## Step 11: apps take requests while the broker is down

Oskar, on the AppHost waiting for Payments' bus: "are you joking?! WHY?! NOT ACCEPTABLE, and it contradicts what you wrote earlier and I wrote. We should allow taking requests if broker is down." On the start tests: "Should I build point 1 as described, including changing those three start tests? - yes".

What changed, replacing the start checks of the section above:
- The Kafka and RabbitMQ buses no longer hold the app's start. `StartAsync` returns at once; a background task creates the app's own channels, retrying every `Messaging:Retry:InitialInterval` until the broker answers, then starts the consumers. A publish waits for that within the publish timeout, then fails with a `TimeoutException` naming the channel. `WaitUntilStarted` lets the bus tests wait for it.
- Another module's channel is never checked at start. Publishing to one that does not exist fails naming it, and the subscription or handler that sent it retries. A RabbitMQ queue bound to another module's exchange is declared, bound and read once the owner creates the exchange; nothing is created for it before. Publishes to `-requests` and `-internal` channels stay mandatory, so a message with no bound queue fails instead of being dropped.
- Tests: `AnotherModulesChannelThatDoesNotExistFailsTheStartNamingIt` (RabbitMQ and Kafka) became `PublishToAnotherModulesChannelThatDoesNotExistFailsNamingItAndDoesNotCreateIt`; `AListenerOnAnotherModulesChannelThatDoesNotExistFailsTheStartNamingIt` became `AQueueOnAnotherModulesChannelGetsItsMessagesOnceTheOwnerCreatesTheChannel`; new `AnAppWhoseBrokerIsDownStartsAndItsPublishFailsWithinThePublishTimeout` for both brokers. All were red first.
- AppHost: no app waits for another app; each waits only for its database and Kafka. The gateway no longer waits for the four apps.
- Spec 25.2, 25.4 and "Declaring at start" (Q2) are changed to match; the JVM still declares in the `KafkaMessageBus` constructor (JVM drift).
- Kafka: the bus resolves its consumers from DI in `StartAsync` and creates its topics and starts consuming in the background. Resolving them on the background task crashed the test process (exit code 139): Ogooreck's first catch-up asked Kafka about the consumer groups while the consumers were being created (https://github.com/oskardudycz/Ogooreck/issues/60). Topic creation has a request timeout equal to the publish timeout and is awaited fully, so stopping never leaves it running against a disposed producer.

## Step 11: KurrentDB Carts tests stuck on a shared checkpoint

The full CI run failed in the KurrentDB sample's `Carts.Api.Tests`: every read-model test got 404. All test hosts shared the subscription checkpoint `DDDKurrentDB`, kept in KurrentDB, while each host's read models start empty in its own schema. An interrupted run stopped between projecting a cart's `ProductAdded` and its `ProductRemoved`; every later host resumed at that `ProductRemoved`, did not have the cart and threw, so the subscription retried that batch forever. CI starts with an empty KurrentDB, so it does not hit this.

Oskar: "can we pass filter to subscription and allow to have stream names with prefix then subscribing to all with filter in tests?", "(similar in Marten if possible)", and on how to pass the prefix: "maybe we could register it in DI?".

- `KurrentDBStreams(Prefix)` is registered in DI, empty by default. `KurrentDBRepository` and the KurrentDB Carts `GetCartAtVersion` build stream ids through it. A subscription with a prefix subscribes to `$all` filtered by that stream prefix and keeps its checkpoint under the prefixed subscription id.
- KurrentDB Carts' test host registers a per-run prefix. Marten needs nothing: each test host's `SchemaName` already holds its own events and checkpoints.
- Tests: `ASubscriptionWithAStreamPrefixGetsOnlyTheEventsOfStreamsWithThatPrefix` and `ASubscriptionWithAStreamPrefixKeepsItsCheckpointUnderItsOwnId`, both red first.
- Open: `ShoppingCartDetails` throws on an event for a cart it never saw; not changed. The workshop test `RemovesExistingProductItemFromShoppingCart` (07-BusinessLogic.Slimmed, Mixed) fails when its random quantity is 1, because `RemoveProduct` applies the event and the test applies it again; not changed.

## Step 11: dates in UTC with Z, and the orders document's 503 and 303

Oskar: "Dates in the contract snapshots are written +00:00 instead of Z. - fix that", on the documented 503: "Delete it if it doesn't apply", on the checkout-session metadata saying 200 while the endpoint answers 303: "fix it".

- Messages and the e-commerce HTTP responses write every `DateTimeOffset` in UTC with `Z`, as the JVM does (`UtcInstantJsonConverter` in `MessageSerializer.JsonOptions` and in the e-commerce HTTP JSON options); a date with another offset is read as the same instant. The OpenAPI documents keep `string`/`date-time` for those fields. The 65 contract snapshots of Orders, Payments and Shipments now use `Z`.
- The orders document no longer lists 503 on order status (spec 14.7 changed), and `CreateCheckoutSession` documents 303 instead of 200. `JvmDocumentsComparisonTests` compares the orders document with the JVM copy with these two differences applied. The JVM document also says 200 for the checkout session while the JVM answers 303; that is a JVM fix for step 10.
- Tests: `MessageSerializerTests.AnInstantIsWrittenInUtcWithZ` and `GetOrderStatus_Succeeds_WithThePlacingTimeInUtcWithZ`, both red first; `OrdersOpenApiDocumentMatchesTheJvmDocument` red first on the 503.
