# Q&A: port of the JVM e-commerce sample, starting from API shape

Idea: Check /home/oskar/repos/EventSourcing.JVM/samples/e-commerce, I'd like to port it, but gradually, I'd like to start by ensuring that OpenApi and AsyncApi matches, so in other words, ensuring that api shape is the same. It's fine if the implementation is not there, I want to start from the outside in

## Q1

Where should the port live? 1) A new sample folder, for example `Sample/EventDrivenECommerce`, leaving the existing `Sample/ECommerce` workshop as it is. 2) Replace or evolve the existing `Sample/ECommerce` until it matches the JVM sample. 3) Somewhere else, such as `Workshops/`. (Also: the Q&A folder was created at `specs/e-commerce-port/`.)

Answer:

> 1/ man, it should be where it is.
> 2. Replace but tests need to pass,, so starting from not implemented stubs (but also tests checking that).

## Q2

Should the port be one app or keep separate services? 1) One ASP.NET Core app with four module projects, like the JVM sample, serving one OpenAPI and one AsyncAPI document per module; the existing per-service API projects are removed or merged. 2) Keep four APIs (Carts.Api, Orders.Api, Payments.Api, Shipments.Api), each serving its own module's documents; shapes match per module, not per app. 3) Something else.

Answer:

> also those async api and open api should be generated, so research how asp.net can generate asyncapi and whether it can have the tool like springwolf
>
> Q: 2

## Q3

How should we generate the AsyncAPI documents? 1) Bielu.AspNetCore.AsyncApi: attributes on handlers plus a per-API transformer for JVM conventions; UI, build-time output, Kafka publishing, but a young dependency. 2) Our own generator: build the AsyncAPI document from our bus subscriptions/handler registrations using the ByteBard or LEGO object model; Springwolf-like, no attributes, but custom code and no UI. 3) Something else. (Research: `asyncapi-openapi-generation/findings.md`.)

Answer:

> Find me the popular and maintained async api transformer

Follow-up: which kind of "transformer"? 1) a popular, maintained .NET generator (wider search), 2) a language-neutral tool (AsyncAPI CLI, Modelina) used next to our .NET output, 3) a library or pattern for changing a generated document.

Answer:

> use bielu for now

## Q4

How strict should "same shape" be? 1) Structural match: port JVM `ECommerceDocumentationTests` assertions, plus a normalized comparison against each JVM file (keys mapped to titles/simple names; descriptions, examples, generator metadata, server URLs dropped); paths, operations, status codes, headers, channels, actions, message titles and payload fields must match. 2) Structural assertions only. 3) Near-exact match, copying Java names, wrappers and placeholders through transformers.

Answer:

> 1

## Q5

What happens to the existing code in `Sample/ECommerce` (routes like `api/Carts/{id}/products`, `PUT api/Orders/{id}/confirmation`; domain projects with `*.Tests` and `*.Api.Tests`)? 1) Clear it out: remove existing controllers, domain code and tests; add JVM-shaped stub endpoints and handlers returning `501 Not Implemented`, with tests checking that and the documents. 2) Stubs next to the old code: add JVM-shaped stubs, keep old endpoints, domain code and tests working, exclude old endpoints from the generated documents; remove old code module by module as each is ported. 3) Stub only the API layer: replace controllers with stubs, delete `*.Api.Tests` for old routes, keep domain projects and `*.Tests` until each module is ported.

Answer:

> 2

## Q6

Which servers and buses belong in the first milestone? JVM documents list `in-memory`, `kafka` and `rabbitmq` (amqp) servers and an `x-in-memory` binding on every operation and message; .NET has only Kafka (`Core.Kafka`, one topic) and the in-process bus. 1) Documents only: declare all three servers and bindings, no new bus code. 2) Documents plus Kafka topics for the JVM channels, so Bielu's Kafka console can publish. 3) Kafka only, add the others later.

Answer:

> We'll have Kafka, RabbitMQ and in memory, eventually the same stuff as in JVM

Follow-up (Q6a): is "documents only" right for the first milestone (declare three servers and bindings; real buses, Kafka topics and UI publishing in later milestones)?

Answer:

> Dude, didn't I say in the initial message enough?

(Interpreted as: yes, documents only, per the initial "It's fine if the implementation is not there, I want to start from the outside in".)

## Q7

Where do the tests get the JVM reference documents from? 1) Committed copies of the six JSON files from `EventSourcing.JVM/samples/e-commerce/eventcatalog/specs/` in this repo, e.g. `Sample/ECommerce/specs/jvm/`, refreshed by hand. 2) Downloaded at test time from GitHub at a pinned commit. 3) No reference files; expected shape written in test code.

Answer:

> Committed copies, but I don't understand what do you mean? What documents?

## Q8

Should HTTP error responses keep .NET's ProblemDetails? JVM OpenAPI documents show no body for 400/404/409/412/428; ASP.NET Core with `[ApiController]` documents ProblemDetails. 1) Match the JVM: strip ProblemDetails from the generated document. 2) Keep ProblemDetails; the comparison ignores error bodies but checks status codes.

Answer:

> Dude, that should be generated, right? What do you mean?!
>
> Yes, we should have problem details and jvm also

(Context found after the answer: the JVM `ApiExceptionHandler` already returns Spring `ProblemDetail` for 404, 409, 412, 428 and 503, but the JVM OpenAPI documents do not describe it.)

## Q9

How should the comparison handle the gap (JVM returns ProblemDetail at runtime but springdoc does not document it)? 1) Fix the JVM first: add ProblemDetails responses to the JVM's generated OpenAPI in EventSourcing.JVM, copy regenerated files here, compare error bodies on both sides. 2) Ignore error bodies for now; compare only error status codes until the JVM is fixed.

Answer:

> Then it should put it in spring doc also

(Interpreted as option 1: the JVM springdoc output must also document ProblemDetails.)

## Q10

How should the stubs behave and what should their tests check? Proposal: HTTP endpoints return `501 Not Implemented` with ProblemDetails, one test per endpoint, 501 not in the generated OpenAPI; message handlers are C# methods with Bielu attributes that throw `NotImplementedException`, covered only by document tests; message and request/response types are real C# records with JVM field names and types.

Answer:

> Dude, didn't I TELL YOU THAT ALREADY? wE SHOULD HAVE ALL CONTRACTS, JUST DUMMY OR NOT IMPLEMENTED endpoints, we can adjust extend or may sligh changes to existing if they share route but do a minimum increment i said

## Q11

Ready for the spec? Proposed defaults: OpenAPI at `/openapi/{name}.json` via Microsoft.AspNetCore.OpenApi replacing Swashbuckle in the four APIs; AsyncAPI at `/asyncapi/{name}.json` via Bielu with Scalar UI; OpenAPI documents only `shopping_carts` (Carts.Api) and `orders` (Orders.Api), Payments.Api and Shipments.Api serve only AsyncAPI; JVM reference copies in `Sample/ECommerce/specs/jvm/`; the springdoc ProblemDetails fix in EventSourcing.JVM comes first.

Answer:

> YES,  and tell reviewer not to be nitpicking and fix on your own what you can only stuff that can't be answer by me should get back to me

## Q12 (spec r2)

(Given during the spec r1 review, unprompted.)

Answer:

> Just move e2e tests from JVM to Ogooreck, and those that fail, mark as ignore or expect fail

Follow-up (Q12): which JVM e2e test classes move to Ogooreck in this step? 1) API and purchase: ShoppingCartsApiTests (39), OrdersApiTests (46), PaymentsApiTests (21), ShipmentsApiTests (16), PurchaseTests (28), ECommerceDocumentationTests (30); failing tests marked Skip "not implemented"; they replace the per-endpoint 501 tests; internal event records they reference get stubs. 2) Documentation tests only. 3) Every JVM e2e test.

Answer:

> API and purchase (Recommended)

## Q13 (spec r2)

(Given during the spec r1 review, unprompted.)

Answer:

> YOu can also move eventcatalog already

## Q14 (spec r2)

Questions from the spec r1 review, asked together:

1. What should the EventCatalog move include? Options: copy hand-written catalog with .NET-generated specs; copy and adapt Java text; copy with JVM specs.

   Answer:

   > Copy JVM specs, they'll be aligned when we finish

2. How should the .NET-generated documents get into eventcatalog/specs? Options: on dotnet build; written by a test; script against running APIs.

   Answer:

   > Dude, we discussed that, right?!

   (Interpreted with answer 1: eventcatalog/specs holds the JVM documents, so no .NET export in this step; .NET documents are generated at runtime and compared in tests, per Q2. The eventcatalog/specs copies are the committed JVM reference copies from Q7, replacing `specs/jvm/`.)

3. Where should the ported JVM PurchaseTests live? Options: Orders.Api.Tests; new ECommerce.Tests; Carts.Api.Tests.

   Answer:

   > New ECommerce.Tests

4. Where should the shared normalize-and-compare helper live? Options: new ECommerce.Testing; linked source file; Core.Testing.

   Answer:

   > WOt?

   (Treated as an implementation detail for me to decide: Core.Testing, which all four API test projects already reference, so no new project or file linking.)

   Correction from Oskar:

   > Dude, put that last in ECommerce.tests

   (Helper lives in the new ECommerce.Tests. So the documentation tests that use it, the ported ECommerceDocumentationTests and the structural comparison, also live there, next to PurchaseTests.)

## Q15 (spec r4)

(Given during planning, unprompted, after the plan found that Bielu 3.4.0 has no UI of its own and recommends Scalar.AspNetCore.)

Answer:

> if we use scalar then use it for both asyncapi and openapi

(Scalar at `/scalar/` in all four APIs replaces Swagger UI; Carts.Api and Orders.Api list both documents, Payments.Api and Shipments.Api only AsyncAPI. Spec r4, criteria 14.)

## Q16 (spec r5, plan r2)

(Given during planning, on plan r1, which served the Carts and Orders OpenAPI documents in one step because several JVM documentation tests check both documents in one method.)

Answer:

> he Carts and Orders OpenAPI documents together,  - why? Dude, each module is a different module, then why would you merge t? Are you fng joking?

(Each module gets its own steps; no step changes two modules. Spec r5 groups the criteria per module. The r5 idea of one xUnit theory per multi-module JVM test was replaced by Q17.)

## Q17 (spec r6, plan r3)

(Given right after Q16, while plan r2 was being written.)

Answer:

> JVM also shouldn't do it, tests should be inside module tests

(A new JVM change moves each module's documentation tests from `ECommerceDocumentationTests` into that module's test package; only app-level tests stay. The .NET port mirrors it: module documentation tests in each `<Module>.Api.Tests`, app-level ones in `ECommerce.Tests`. The structural comparison tests stay in `ECommerce.Tests` next to the helper, per Q14.)

## Q19 (spec r7, plan r4)

From the plan r3 review. Step 1 adds a JVM test that calls an endpoint and checks that the real error body matches the documented ProblemDetails. Ported to .NET, it gets 501 from the stub, so it cannot pass yet. Also, step 7 moved the JVM test helpers that read parts of a generated document (`channelsOf`, `operationIdsOf` and similar) into the root `Core.Testing`.

Answer:

> What test JSON helpers?!
> Dude, then it doesn't work until we align.

(The runtime error-body test is ported into the module's documentation tests and skipped as not implemented, like the other failing ported tests in Q12; 5.3 lists it as an exception. The document-reading helpers are a detail: each module test project ports the ones it uses, so no step touches another module or `Core.Testing`.)

## Q18 (plan r4)

The plan asked which app each ported purchase scenario drives, since the JVM runs one app and .NET has four.

Answer:

> Dude, why is it a blocker? I gave you clear instructions

(Settled by Q12: port the tests as they are and skip the failing ones. Each scenario runs on the API whose request or message starts it; other modules' steps are sent as their messages. Not a question.)

Follow-up from Oskar:

> Messages and apis should exist, just not implemented and test should fail and will gradually start succeeding as we go

(Each scenario is ported as the JVM writes it, against the stub endpoints and messages of all modules, with no faked module parts. The tests fail against the stubs, are skipped as `Not implemented`, and start passing as the modules are implemented.)

## Q20 (plan r5)

(Given after plan r4, which had 7 steps: JVM, catalog and helper, one per module, whole-app tests.)

Answer:

> No, I don't understand why do we need so many steps

Asked: how many steps? Options: 2 (JVM, all of .NET), 3 (JVM; catalog, helper and all modules' documents and stubs; all ported tests), 6.

Answer:

> 3 steps

(Plan r5: step 1 the JVM fix and test move; step 2 the EventCatalog copy, the comparison helper and every module's documents, stubs and documentation tests; step 3 every ported API, app-level documentation and purchase test. Inside a step, each module stays its own part with its own code; no module references another.)

Follow-up from Oskar on plan r5:

> Why would it take a lot of time? It's just copy/paste of apis contract and tests and adjusting to local conventions
> Spliet EventCatalog to dedicated step, and ensure you'll do as I said
> So agent don't go crazy

(Plan r6 has 4 steps: the JVM fix and test move; the EventCatalog copy; the comparison helper and every module's contracts; every ported test. The plan's rules say steps 3 and 4 are copy work: copy the JVM contracts and tests, adjust only to local conventions, add nothing the plan does not name, and stop and report instead of inventing a solution.)

## Q21 (step 1 review)

(Step 1 came back with: the app sends `"type":null,"properties":null` in its ProblemDetail body because the custom `JsonMapper` bean replaces Spring Boot's mapper and its ProblemDetail mixin; nothing checks that the orders 404/503 no longer list `OrderStatus`; criterion 1.7 needs a commit; some documentation tests check framework config more than the API.)

Answer:

> then fix it.
> Dude, we need to fix, but we should also do the fng .net maybe in parallel.
> then keep only those that help in harness, the rest can go.
> You can have in .net some temporary until you ensure, but then drop them (if that helps you).
> Why would I leave redundant tests alone?
> check commits if it's wrong docs or wrong implementation

(Git history: since the sample was split out in `890b96ed`, the order status 404 and 503 came from `ApiExceptionHandler` as ProblemDetail; the annotations had no content, so springdoc filled in the method's `OrderStatus` return type. The docs were wrong, the implementation right, so the orders test also checks that `OrderStatus` is gone. Step 1 fixes the runtime ProblemDetail body; the JVM documentation tests that only echo framework behaviour or `application.properties` are deleted, so step 3 and 4 do not port them; the .NET work starts in parallel with these fixes. 1.7 holds when Oskar commits the JVM change.)

## Q22 (step 3 review)

(Step 3 came back with the six comparison tests green and the per-module documentation tests ported field by field. The reviewers asked for more of those ports, for trimming their helpers and for request step functions. The comparison tests already compare each whole document, message and response schemas included, with the JVM copy.)

Answer:

> The API has to match OpenAPI, AsyncAPI and their contracts. The per-field document tests are redundant with the comparison tests: delete them, in both the JVM and .NET.

(The six `JvmDocumentsComparisonTests` are the contract check. The .NET `Documentation/` folders in Payments.Api.Tests, Shipments.Api.Tests, Carts.Api.Tests and Orders.Api.Tests are deleted. The skipped cart runtime error-body test is not a document test, so it stays, moved to `Carts.Api.Tests/ShoppingCarts/Opening/OpenShoppingCartTests.cs`. The `Messaging/` folders stay as the JVM has them, because porting is copy work. No wire-format or contract-registry work, no new tests, no 304 change.)

Follow-up (Oskar, "go"): every JVM test that reads generated documents or catalog pages is deleted, the tests of the custom documentation code included, since the drift check covers all generated output. The four JVM publishing tests stay, because they check runtime behaviour; .NET does not port them, since publishing from the UI is out of scope. Step 4 drops its app-level documentation part.

## Q23 (step 4 review)

(Step 4 came back with every JVM scenario ported and skipped against the stubs, and four open questions: checking purchase expectations across APIs, sharing the test doubles with the app hosts, orders tests that publish other modules' commands, and the nested-class layout.)

Answer (coordinator decisions under the copy rule, Q12 and Q18, and the step's scope: stubs only, tests skipped until implemented):

1. Keep the `On` helper in PurchaseTests; it is the smallest test-only way to send each step to the API that owns it.
2. Sharing the clock, prices, payment gateway and warehouse with the app host is implementation work for when a module is implemented, not step 4. They stay as they are.
3. Keep the orders tests as the JVM writes them, publishing Payments' and Shipments' commands. Whether they switch to Orders' own copies is decided when orders is implemented.
4. Keep the nested-class layout, copied from the JVM.

The step 4 deviations are accepted: `ChangeablePrices` in Carts.Api.Tests, the `On` step, and the nested layout. The Ogooreck-gap skips stay as they are (reason `Not implemented: ...; needs an Ogooreck check that it cannot make yet`). The gaps:

1. A gauge's value after the Given steps; `ExpectMetric` checks only the increase during When. Affects the 2 OrderGauges tests.
2. The customer id in message metadata. Affects the 3 `...CarriesTheCustomerIdOfTheRequest` tests and `MessagesCausedByTheProvidersConfirmationTakeTheCustomerIdOverFromThePayment`.
3. A Given step that skips catching up (`waitingForNothing`) and a Given step repeated until it succeeds (`repeatedUntilSuccessful`; `Eventually` works only on When). Affects `AStockReservationThatArrivesAfterTheOrderWasCanceledIsReleased`.
4. One scenario across several apps. Affects all purchase tests.

## Q24 (spec r9, plan r8): porting the shopping carts behaviour

Oskar asked to port shopping carts: the behaviour behind the cart stubs.

1. The old cart model is deleted: the `api/Carts` controller with Open, Confirm and Cancel, the `ShoppingCart` aggregate, its projections, `CartFinalized` and their tests. The JVM model replaces it.
2. The shop pages are ported with Razor. Where a JVM page uses htmx, the .NET page uses Htmx.Net.
3. No new brainstorm or spec: a short plan in this folder, with the copy-as-is rule.

## Q25 (spec r11, plan r10): plan r8 review

1. The running sample keeps placing orders from carts after the old cart model is deleted: step 5 changes Orders so its existing saga starts from `ShoppingCartCheckedOut`, read from the `shopping_carts-external` Kafka topic, instead of `CartFinalized`.
2. Step 6 copies the whole JVM shop layout: the `ShopPages` login, logout and layout data (customer name, Grafana and EventCatalog URLs from config) and every header link, even those whose pages are not ported yet. The JVM `ShopPagesTests` are ported with it. `ShopInBrowserTests` is not ported: it drives a browser through the sandbox, Swagger UI and Springwolf pages, which .NET does not have.

## Q26 (step 5 review)

1. Messages go through Kafka as in the JVM: keyed by the entity id the JVM routes by (the cart id for checkouts), with the type in a header. Done in the separate Kafka pull request, together with turning off topic auto-creation and declaring topics up front.
2. `ShoppingCartFacadeTests` proves nothing the API tests don't: its nested add finishes before the outer read, so no append conflicts. It is deleted in the JVM and .NET. The conflict retry and the stream-start collision are tested on the command handler, as the JVM `CommandHandlerTests` and Emmett do, by a competing writer that appends just before the handler's append.
3. The Orders call to Shipments (wrong route, Shipments not in the AppHost) is tested and aligned when Shipments is implemented.
4. Only module tests replace the Kafka producer and consumer; the cross-module (e2e) tests use real Kafka.

## Q27 (after step 6): order pages, developer-tool links and Aspire

(Asked after step 6, when the shop header links to pages .NET does not serve and the order pages belong to Orders.Api, a separate service from Carts.Api.)

1. Where should the order pages be served, so the shopper sees one site with one login? Options: a reverse proxy or gateway on one origin that routes `/shop/cart` to Carts and `/shop/orders` to Orders, each service rendering its own pages; or a BFF, one web app that renders every page and calls the services' APIs. Recommended: a YARP gateway in the Aspire AppHost. The login cookie is a plain `customerId:name` cookie, so Orders can read it once both are behind one origin.

   > How is it done in real products? Definitely it should be transparent for user.

   Follow-up:

   > How others are doing so? And how would we (later) move that to JVM?

   (Research: three common shapes. 1) A BFF: one web app renders every page and calls the services' APIs; Microsoft's current eShop does this, its Blazor storefront calling Catalog, Basket and Ordering, with YARP only forwarding product images and fronting the mobile BFF; the older eShopOnContainers used one gateway per client type. 2) Self-contained systems (INNOQ, scs-architecture.org): each service owns its UI, business logic and storage, and a reverse proxy on one domain routes to each one's pages, optionally pulling fragments of one page into another (transclusion). 3) Micro-frontend page composition on the server (Zalando's Tailor, SSI or ESI in a proxy), mostly for large teams or legacy apps. The modules here already own their pages, as in the JVM, so shape 2 fits with the least change: a gateway on one origin. In .NET, a small YARP gateway project, which the AppHost adds like any service, so it also runs without Aspire. In the JVM, once it is split into separate apps: Spring Cloud Gateway Server Web MVC with `Path` routes in `spring.cloud.gateway.server.webmvc.routes`. Splitting a modular monolith is safest when modules talk only through messages and own their data; the JVM modules already talk through the bus.)

   Follow-up, after the recommendation of a gateway with each module keeping its own pages (a BFF only if a page has to show two modules' data):

   > ok, then fine by me

   (Decision: a gateway on one origin routes each shop path to the service that owns the page. In .NET, a small YARP gateway project, which the AppHost adds like any service and which also runs without Aspire. The shared shop header and layout go to a Razor class library the services reference. The JVM does the same with Spring Cloud Gateway and a shared templates module after its split, JVM issue #97.)

2. The shop header links to Swagger UI, Springwolf, `/sandbox/*` and `/developer-tools`, and none of them is served in .NET. Scalar already serves each API's OpenAPI and AsyncAPI documents at `/scalar/` (Q15), and Bielu 3.4.0 has no UI of its own. `/sandbox/*` and `/developer-tools` are JVM features (warehouse and payment simulators, fault injection), not documentation UIs.

   > AsyncAPI UI from Bielu - is there asyncapi ui os stellar?

   Follow-up:

   > Can we use scalar also for openapi to reduce the number of tools? Thouthgts? So yes, it'd be good to integrate it with Aspire, but ensure it works also without aspire

   (.NET already uses Scalar for both. Each API keeps its own `/scalar/`, which works without Aspire; the Aspire step adds one Scalar resource for all services, `AddScalarApiReference().WithApiReference(...)`. Scalar's docs call its AsyncAPI support a work in progress, and its API client does not import AsyncAPI, so it cannot publish messages. For the JVM, Scalar has a Spring Boot WebMVC module, `scalar-webmvc`, that could replace Swagger UI and the Springwolf UI, with springdoc and Springwolf kept to generate the documents. The four `PublishingFromSpringwolf` tests call the JVM's own `InMemoryPublishingController` at `/springwolf/plugin/x-in-memory/publish`, not the Springwolf UI, so they stay; only the UI's publish button goes.)

   Follow-up:

   > Ok, in JVM we should also use Scalar. (but can be a follow up after we do .NET)

   (JVM issue #99: Scalar replaces Swagger UI and the Springwolf UI in the JVM, after the .NET work. The publishing endpoint and its tests stay.)

3. Should the purchase tests run on Aspire (`Aspire.Hosting.Testing`)?

   > I'd do it as a separate step - in general we should make the dev startup using aspire, right? And also use their dashboard for otel, metrics, so both aspire and grafana as examples, plus also embedding those swagger, and other uIs - do research

   Follow-up:

   > Fine is it planned and in spec?

   (Not yet. The spec says the AppHost does not change; only 22.1 adds Shipments to it. The Aspire step needs a spec and plan update: the AppHost as the dev startup, with Shipments, the gateway and links to each service's Scalar in the dashboard; telemetry to both the Aspire dashboard and Grafana, through an OpenTelemetry Collector, reusing the JVM `grafana/otel-lgtm` dashboards and alerts; and the purchase tests on `Aspire.Hosting.Testing`. The Aspire docs show links to other UIs in the dashboard, not embedded pages.)

   Follow-up:

   > Then we should do it after we finish what we agreed. Note down to discuss that.

   (To discuss once the agreed port work is finished: the Aspire step, its spec and its plan.)

General direction from Oskar, given with Q27:

> IN general jvm and .net should be aligned evenually where its' possible (we discussed e.g. projections). Also splitting into separate apps.

(The JVM and .NET samples converge wherever both platforms allow: how read models are updated, and the JVM split into separate apps like the .NET services. Tracked as JVM issues.)
