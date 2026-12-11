---
name: ogooreck-tests
description: "Write, change and review Ogooreck tests in .NET: Given/When/Then tests of business logic (deciders, handlers, aggregates) and of an ASP.NET Core app's API, published messages, appended events, causation, traces and metrics. Use before adding or editing any test that uses Ogooreck, including renames and scripted bulk edits, before changing app behaviour those tests cover, and when such a test fails, hangs, is slow or is flaky."
---

# Ogooreck tests

Ogooreck tests an app as a black box. Given steps are what the outside world did before, one When step is the action under test, and Then expectations check what the app did in response. After each step, Ogooreck waits until the app's consumers and projections have processed what the step caused, then runs the next step.

## Packages

- `Ogooreck`: `ApiSpecification`, steps, response expectations, traces and metrics.
- `Ogooreck.Wolverine`, `Ogooreck.Marten`, `Ogooreck.Kafka`, `Ogooreck.RabbitMQ`: one plugin per tool, added with `Use(plugin)`. Add only the plugins for the tools the app uses.
- `Ogooreck.Mcp`: a dotnet tool, the MCP server that runs tests and explains failures with spans.

Usings:

```cs
using Ogooreck.API;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
```

## How to write a test

Ogooreck follows Behaviour-Driven Design (BDD): a test describes one behaviour of the system, in the words of the business, and checks it. Its name is a sentence about that behaviour, so a failing test says which behaviour broke. There's no DSL: steps and expectations are plain C# and F# that keep their HTTP and messaging terms.

Each behaviour has one shape: Given what already happened, When one action, Then what that action caused. Decide what goes where before you write code:

| Test | Given | When | Then |
|---|---|---|---|
| Business logic (`DeciderSpecification`, `HandlerSpecification`) | events recorded for the entity, or its state | a command | new events or state, or the exception |
| API (`ApiSpecification`) | requests clients sent, events in streams, messages from other systems | one request, message or action | response, messages the app published, events it appended, causation, traces, metrics |

Business rules and their edge cases belong in business logic tests: they're fast and need no app. API tests check what those can't: request mapping and validation, middleware such as authorization, the HTTP contract (status, headers, problem details), and the wiring to the event store and the bus. Write API tests for the important scenarios of each endpoint and each message flow, not for every rule again. Test outside-in, at the connection points where production behaviour shows: the API, the messages and the events. Replace only what you don't own, such as a third-party service.

### Behaviour-driven practices

From Dan North's Introducing BDD and What's in a Story?:

- Start from the next most important behaviour the system doesn't have, write it as a sentence, then the test, then the code.
- Name tests in business words; group one activity's scenarios in one class, and let the names say what differs between them. Over five or six scenarios: split along business lines.
- Givens: all of the context the behaviour needs, and no more. An extra Given distracts; a missing one is a hidden assumption.
- When: the feature itself, usually one request, message or action. Scenarios of a feature share it and differ in Givens and Thens.
- Then: every outcome that matters, the negative ones too (nothing shipped, nothing charged).
- Reuse steps and scenario arrays named in business terms.
- A name that won't fit one sentence means the behaviour belongs elsewhere.
- A failing test means a bug (fix the code), a moved behaviour (move the test), or an unwanted behaviour (delete the test).

### Choosing the Given

Set up the state the way it comes about in production:

- Requests, when clients create the state through the API. The setup runs the same validation and handlers as production and survives storage changes, but costs a full flow and reaches only states the API allows. An app out of process is set up with requests only.
- `AppendToStream(...)`, when the app is event-sourced: its history is its state. Short and exact, and it reaches states the API no longer creates, but the test then depends on the event schema, so append only events the app really writes.
- `Publish(...)`, when the state comes from another module or system the app listens to.
- `Action(...)`, for what's outside the app, such as advancing a fake clock.
- `Attempt(...)`, for a Given request that may fail.
- `WithoutCatchUp(step)`, to run a step without waiting for the app's catch-ups afterwards.
- `On(otherApp, step)`, for a step on another app of the same test, such as the app that sends the message the tested app handles. The run waits until no app records anything new, and counts the messages, traces and metrics of every app.

Never write into the app's storage or call its services from a test: production can't reach that state, and it skips the code under test.

Use an empty `Given()` only for the initial state: the first request on nothing, such as adding the first product to a new cart or reading a cart that doesn't exist. Most behaviour happens in a state, so most tests start with Given steps that build it. An empty Given in a test of a rule about an existing state means the state is built in When, or the rule isn't tested.

### Deterministic test data

Structure the code first: resolve the time, ids and values from other systems at the edge (endpoint or command handler) and pass them into the command, or into the decider as a dependency such as `now`. The business logic then decides only from the command and the state, so its tests expect exact events, for example `ProductAdded(cartId, "socks", 7.5m, now)`. Let clients send the id of what they create where the API allows it. Register the clock and clients of other systems in DI, so the test host can swap them.

Then control every input that can change between runs, so Then can state exact values:

- Ids: new per test, kept in the test's fields; read server-generated ids with `ctx.CreatedId()`.
- Time: the app reads an injected `TimeProvider`; the test registers a `FakeTimeProvider` (a plugin, as `FakeClockPlugin`) and moves it with `Action(...)`. Check exact timestamps, never "now" with a tolerance.
- Services you don't own (prices, rates): a fixed answer in the test host via `WithWebHostBuilder(...)`.
- Random values: generated in the test, or left out of the checks.

### Checking the Then

Then lists the expectations of the When step, run in order; the first that fails fails the test. Pick each by the outcome the behaviour promises:

| Outcome | Expectation |
|---|---|
| Status and body | `ExpectResponse(OK, Body(new { ... }))`: `Body` matches the given fields, allows others; array order and length matter |
| Body with server-generated ids or values captured in Given or When | `Body(ctx => new { ... })`, or a typed record: `Body(ctx => new Cart(ctx.CreatedId(), [], CartStatus.Open, 0))` |
| Custom assertions on a JSON body | `Body<T>(body => ...)` inside `ExpectResponse` |
| Headers | `Location(...)`, `ETag(WeakETag(n))`, `Headers(...)` inside `ExpectResponse` |
| Cookies | `SetsCookie(name, parts...)` inside `ExpectResponse`: the last `Set-Cookie` of that name contains every part, ignoring case |
| Redirect or HTML page | `RedirectsTo(...)`, `HtmlContaining(...)` inside `ExpectResponse`; `HtmlContaining(ctx => [...])` for server-generated ids or values captured in Given or When; redirects aren't followed |
| Anything else about the response | `Satisfying(response => ...)` inside `ExpectResponse` |
| Any response check with server-generated ids or earlier responses | `ExpectResponse(status, ctx => [...])`, for example `ExpectResponse(Found, ctx => [RedirectsTo($"/carts/{ctx.CreatedId()}")])`; it builds the checks once the status matches |
| Rejected request | `ExpectError(status, problemDetails)` |
| Messages the app published | `ExpectPublished(...)`, exact and in order; `ExpectNothingPublished()` |
| Events the app appended | `ExpectAppended(...)`; `ExpectNothingAppended()` |
| Which caused which | `ExpectCausation(Published(message, Sent(command)))`, nodes `Published`, `Sent`, `Appended` |
| A message a consumer failed on | The plugin's check, listed in [A message a consumer failed on](#a-message-a-consumer-failed-on) |
| Spans, metrics | `ExpectTrace(...)`, `ExpectCorrelatedTrace()`, `ExpectMetric(name, tags, increase)`, `ExpectGauge(name, tags, value)` |
| Business logic result | `Then(events...)`, `Then(state)`, `Then(assertions...)`, `ThenThrows<TException>(...)` |

Telemetry is an output too: when alerts, dashboards or an investigation need a span or an attribute, check it with `ExpectTrace`, so a change that drops it fails a test. For an app in process, `ExpectTrace`, `ExpectCorrelatedTrace`, `ExpectMetric` and `ExpectGauge` wait until no span of the test's steps is open, then check once; a background worker that records a metric outside a request needs its own catch-up. With several recorders, name one with `ExpectPublishedIn(...)` or `ExpectAppendedIn(...)`. For a read model with no idle signal, wrap the request in `Eventually(...)` (in When to repeat until the response checks pass, or in Given to repeat until it succeeds).

- Check only what the When step caused. Ogooreck leaves Given messages and events out of `ExpectPublished` and `ExpectAppended` on purpose, so don't look for Given's messages in Then, or check that they're absent. If the reaction to a message is the behaviour, publish it in When.
- Check the app's reaction, not your input. After `When(Publish(new OrderPlaced(id)))`, check the `ShipOrder` the app sent, or `ExpectCausation(Published(new OrderPlaced(id), Sent(new ShipOrder(id))))`, never that `OrderPlaced` was published.
- One When per test. A second action belongs in Given.
- Check through the doors a client uses: the response, the messages and events that leave the app, a read through the API. Never the app's tables or services.
- `ExpectPublished` and `ExpectAppended` are exact: list the whole reaction, so a new message the app starts sending fails the test and gets a decision.
- Check errors as the client gets them, with `ExpectError` and the problem details.
- Check what the behaviour promises, and only that: extra checks of unrelated headers or fields break on unrelated changes.

### Rules

1. Name the test `Scenario_Outcome`, in the words of its reader, so the scenario and the outcome stand apart. The scenario is the action, and the state it starts from when that matters: `CheckingOutACheckedOutCart`, or `AddingTheFirstProduct` for the initial state. The outcome is what the reader can observe, stated as a fact in the present tense: `IsAConflict`, `PlacesTheOrder`. Start with the action or the subject itself, without an article: `ConsumerFailure_FailsTheStep`, not `AConsumerFailure_FailsTheStep`. Leave out the method or API under test, test data such as product names or prices, and filler words such as "Should", "Test" and "When". For example: `CheckingOutACheckedOutCart_IsAConflict`, `CheckingOutWithAnOutdatedVersion_IsRejected`.
2. Write each request once, as a step function in one class per module, and reuse it in Given and When.
3. Give each test new ids (`Guid.NewGuid()`), so tests share one app and one database and run in parallel. Never rely on another test's data.
4. Pass `TestContext.Current.CancellationToken` (xUnit v3) to `Then`, and to each request you write with `Request(...)`. `Get`, `Post` and the other request steps use the token given to `Then`.
5. Never add `Task.Delay`, polling or retries. If the next step doesn't see a result, the app's consumer isn't caught up: add the plugin, or a catch-up of your own. Use `Eventually` only for an app with no idle signal.

### Requests as steps

Send plain requests with `Get(path)`, `Head(path)`, `Delete(path)`, and `Post(path, body)`, `Put(path, body)`, `Patch(path, body)` or `Query(path, body)` (the HTTP QUERY method). The path is a string, or `ctx => ...` for an id from an earlier step: `Get(ctx => $"/carts/{ctx.CreatedId()}")`. The body is optional; Ogooreck sends it as JSON serialized with the app's JSON settings, or as it is when it's an `HttpContent`, such as `FormUrlEncodedContent` for a form or `MultipartFormDataContent` for a file upload. The body can be `ctx => ...` too, built when the request is sent, for a command that carries an id from an earlier step: `Post(ctx => $"/incidents/{ctx.CreatedId()}/resolve", ctx => new ResolveIncident(ctx.CreatedId<Guid>()))`. Each helper also takes an optional `RequestOptions` last, with nullable `Query`, `Headers` and `Configure`, as Playwright's API requests do: `Get("/products", new() { Query = new { filter = "socks", page = 2 } })`, `Put(path, body, new() { Headers = [("If-Match", etag)] })`, or `Post(path, new() { Headers = ... })` for a request without a body. `Query` takes an object's properties or a dictionary's entries, escapes them, repeats a list and leaves out nulls. A body header such as `Content-Type` replaces the JSON body's one. `Configure = (request, ctx) => ...` changes the request before it's sent, for example a header built from an earlier response. When the app keeps state in a cookie, pass `SendCookies = true` to the step that should send it: after `Post("/carts")` sets the guest's `cart` cookie, `Get("/cart", new RequestOptions { SendCookies = true })` sends it back, and a step without it sends no cookies. Ogooreck picks the cookies as a browser does, by domain, path and expiry on the specification's clock, and a later `Set-Cookie` replaces an earlier one; `ctx.Cookies` lists them. To use an earlier response, find it by its request: `Get(ctx => ctx.ResponsesOf(HttpMethod.Post, $"/carts/{cartId}/checkout").Single().Headers.Location!.OriginalString)` opens the order that the checkout created. `First()`, `Last()` and an index pick other responses, in the order they arrived, and a request no step sent fails the step with the list of requests sent. `ctx.LastResponse` is the latest response of any request, and `ctx.Steps` lists each earlier step's requests and responses, including each attempt of `Eventually`, and the messages it published and the events it appended. Use `Request(client => ...)` only when the step also has to read the response, such as capturing a created id.

```cs
public static TestStep CreateCart() =>
    Post("/carts");

public static TestStep AddProduct(Guid cartId, string product) =>
    Post($"/carts/{cartId}/products", new { product });

public static TestStep AddProductWithTheCartPageForm(Guid cartId,
    string product) =>
    Post($"/carts/{cartId}/products/form",
        new FormUrlEncodedContent([new("product", product)]));

public static TestStep GetCart(Guid cartId) =>
    Get($"/carts/{cartId}");

public static TestStep CheckOut(Guid cartId) =>
    Post($"/carts/{cartId}/checkout");

public static TestStep CheckOut(Guid cartId, long version) =>
    Request(client =>
    {
        var request = new HttpRequestMessage(HttpMethod.Post,
            $"/carts/{cartId}/checkout");
        request.Headers.IfMatch.Add(
            EntityTagHeaderValue.Parse(WeakETag(version)));
        return client.SendAsync(request,
            TestContext.Current.CancellationToken);
    });

public static TestStep RemoveProduct(Guid cartId, string product,
    long version) =>
    Request(client =>
    {
        var request = new HttpRequestMessage(HttpMethod.Delete,
            $"/carts/{cartId}/products/{product}");
        request.Headers.IfMatch.Add(
            EntityTagHeaderValue.Parse(WeakETag(version)));
        return client.SendAsync(request,
            TestContext.Current.CancellationToken);
    });
```

### A shared app

A test class takes the specification as a class fixture, and each test uses new ids:

```cs
public class CartsApiTests(ShopApi api): IClassFixture<ShopApi>
{
    private readonly Guid cartId = Guid.NewGuid();
    private readonly CancellationToken ct =
        TestContext.Current.CancellationToken;

    [Fact]
    public Task ViewingACart_ShowsItsProducts() =>
        api.Given(AddProduct(cartId, "socks"), AddProduct(cartId, "shoes"))
            .When(GetCart(cartId))
            .Then([
                ExpectResponse(OK,
                    Body(new { products = new[] { "socks", "shoes" } }))
            ], ct);
}
```

### Responses

```cs
[Fact]
public Task AddingAProduct_ShowsItInTheCart() =>
    api.Given(AddProduct(cartId, "socks"))
        .When(GetCart(cartId))
        .Then([
            ExpectResponse(OK,
                Body(new { products = new[] { "socks" } }),
                ETag(WeakETag(1)))
        ], ct);
```

```cs
[Fact]
public Task CheckingOut_RespondsWithTheOrderAndItsLocation() =>
    api.Given(AddProduct(cartId, "socks"))
        .When(CheckOut(cartId))
        .Then([
            ExpectResponse(Created,
                Location($"/orders/{cartId}"),
                Body(new { status = "Placed" }))
        ], ct);
```

```cs
[Fact]
public Task CheckingOutWithTheCartsVersion_PlacesTheOrder() =>
    api.Given(AddProduct(cartId, "socks"))
        .When(CheckOut(cartId, version: 1))
        .Then([ExpectResponse(Created)], ct);

[Fact]
public Task CheckingOutWithAnOutdatedVersion_IsRejected() =>
    api.Given(AddProduct(cartId, "socks"), AddProduct(cartId, "shoes"))
        .When(CheckOut(cartId, version: 1))
        .Then([ExpectError(PreconditionFailed)], ct);
```

```cs
[Fact]
public Task RemovingOneOfTwoProducts_TakesItOutOfTheCart() =>
    api.Given(
            AddProduct(cartId, "socks"),
            AddProduct(cartId, "shoes"),
            RemoveProduct(cartId, "socks", version: 2))
        .When(GetCart(cartId))
        .Then([ExpectResponse(OK, Body(new { products = new[] { "shoes" } }))],
            ct);
```

The table in [Checking the Then](#checking-the-then) lists the checks these samples use.

`Body(expected)` uses the app's response JSON settings, including string enums, naming policies and custom converters. Field names are compared using the inherited `PropertyNameCaseInsensitive` setting, including inside nested objects and arrays. Prefer it for comparisons of known fields. Use `Body<T>(body => ...)` for checks that need a typed value; it deserializes with the same settings. `api.With(spec => spec.Json(options))` overrides those settings for that specification.

`Body(new { ... })` builds its object when the test defines Then, before Given and When run. For values known only after them, use `Body(ctx => ...)`: it builds the expected body when Then checks the response, with the same matching as `Body(new { ... })`. It sees ids the server generated, through `ctx.CreatedId()` or `ctx.CreatedId<T>()`, and values the test captured in fields while Given and When ran. To check a server-generated id and null or optional fields, return the app's typed record, for example `Body(ctx => new IncidentDetails(ctx.CreatedId<Guid>(), customerId, IncidentStatus.Pending, [], null, null, null, 1))`. A record states every field, so each null field must be null in the response, and no cast such as `(IncidentStatus?)null` is needed.

Keep `Satisfying` for checks on the raw HTTP response that `Body`, `Headers`, `Location` and the other expectations can't make. `Satisfying` must not parse the body JSON, and must not check again fields that `Body` can check. Calling `response.GetResultFromJson<T>()` or `ReadFromJsonAsync<T>()` there also uses web defaults, not the app's settings. Do not copy the app's JSON configuration into a test to work around that.

When Ogooreck can't express a check you need, stop and report it as a gap in Ogooreck: name the check and the test that needs it. Don't write a workaround, such as parsing JSON in `Satisfying`, comparing with the last segment of the request URI, or copying the app's JSON settings.

```cs
[Fact]
public async Task CheckingATypedBody_UsesTheAppsStringEnums()
{
    var cartId = Guid.NewGuid();

    await api.Given(AddProduct(cartId, "socks"), CheckOut(cartId))
        .When(Get($"/orders/{cartId}"))
        .Then([
            ExpectResponse(OK, Body<Order>(order =>
            {
                Assert.Equal(cartId.ToString(), order.Id);
                Assert.Equal(OrderStatus.Placed, order.Status);
            }))
        ], TestContext.Current.CancellationToken);
}
```

### Ids the server generated

```cs
[Fact]
public Task ReadingACreatedCartByItsId_ShowsItOpen() =>
    api.Given(CreateCart())
        .When(Get(ctx => $"/carts/{ctx.CreatedId()}"))
        .Then([
            ExpectResponse(OK, Body(ctx =>
                new Cart(ctx.CreatedId(), [], CartStatus.Open, 0)))
        ], ct);
```

### Errors and scenarios

```cs
[Fact]
public Task ViewingACartThatDoesNotExist_IsNotFound() =>
    api.Given()
        .When(GetCart(cartId))
        .Then([ExpectError(NotFound, new { title = "Cart not found" })], ct);
```

```cs
public class CartScenarioTests: IClassFixture<ApiSpecification<Program>>
{
    private readonly ApiSpecification<Program> api;
    private readonly Guid cartId = Guid.NewGuid();
    private readonly TestStep[] cartWithTwoProducts;
    private readonly TestStep[] checkedOutCart;
    private readonly CancellationToken ct =
        TestContext.Current.CancellationToken;

    public CartScenarioTests(ApiSpecification<Program> api)
    {
        this.api = api;
        cartWithTwoProducts =
        [
            AddProduct(cartId, "socks"),
            AddProduct(cartId, "shoes")
        ];
        checkedOutCart = Scenario(cartWithTwoProducts,
            CheckOut(cartId, version: 2));
    }

    [Fact]
    public Task CheckingOutACartWithProducts_PlacesTheOrder() =>
        api.Given(cartWithTwoProducts)
            .When(CheckOut(cartId, version: 2))
            .Then([ExpectResponse(Created)], ct);

    [Fact]
    public Task RemovingOneOfTwoProducts_LeavesTheOther() =>
        api.Given(cartWithTwoProducts,
                RemoveProduct(cartId, "socks", version: 2))
            .When(GetCart(cartId))
            .Then([ExpectResponse(OK,
                Body(new { products = new[] { "shoes" } }))], ct);

    [Fact]
    public Task CheckingOutACheckedOutCart_IsAConflict() =>
        api.Given(checkedOutCart)
            .When(CheckOut(cartId))
            .Then([ExpectError(Conflict,
                new { title = "Cart already closed" })], ct);
}
```

## Messages, events and catching up

Keep each plugin in one place, and write one specification class that points the app at the test's broker or database, with its own topic, consumer group, queue or schema, and passes the plugin to `Use(...)`:

```cs
public static class Messaging
{
    public static readonly KafkaPlugin<string, string> Kafka =
        KafkaPlugin.Decorating().MessageTypes(typeof(OrderPlaced),
            typeof(CartConfirmed), typeof(ShipOrder), typeof(OrderPaid),
            typeof(StockChecked));
}
```

```cs
public class ShopApi(KafkaBroker broker): ApiSpecification<Program>(
    factory => factory.WithWebHostBuilder(builder => builder
        .UseSetting("Kafka:BootstrapServers", broker.BootstrapServers)
        .UseSetting("Kafka:Topic", Topic)
        .UseSetting("Kafka:ShippingGroupId", "shop-shipping")
        .UseSetting("Kafka:Consumer:fetch.wait.max.ms", "10")),
    spec => spec.Use(Messaging.Kafka.PublishingTo(Topic)))
{
    public const string Topic = "shop";
}
```

```cs
public class ShopApi(PostgresDatabase database): ApiSpecification<Program>(
    factory => factory.WithWebHostBuilder(builder => builder
        .UseSetting("ConnectionStrings:Marten", database.ConnectionString)
        .UseSetting("Marten:Schema", $"shop_{Guid.NewGuid():N}")),
    spec => spec.Use(EventStore.Marten));
```

`ExpectPublished` checks exactly the messages the When step published, in order; `ExpectNothingPublished` checks that it published none. `ExpectAppended` and `ExpectNothingAppended` do the same for events. `ExpectCausation(Published(message, Sent(caused)))` checks which message caused which.

Catch-up waits for the app's consumers after each step, so the When step's messages are all there, and the next step sees what the consumer did:

```cs
[Fact]
public Task CheckingOut_ShipsTheOrder() =>
    shop.Given()
        .When(CheckOut(cartId))
        .Then([
            ExpectPublished(new CartConfirmed(cartId), new OrderPlaced(cartId),
                new ShipOrder(cartId)),
            ExpectCausation(Published(new OrderPlaced(cartId),
                Sent(new ShipOrder(cartId))))
        ], ct);

[Fact]
public Task ViewingACheckedOutCart_ShowsItShipped() =>
    shop.Given(CheckOut(cartId))
        .When(GetCart(cartId))
        .Then([ExpectResponse(OK, Body(new { cartId, shipped = true }))], ct);
```

```cs
[Fact]
public Task AddingAProduct_ShowsItInTheCartProjection() =>
    shop.Given(AddProduct(cartId, "socks"))
        .When(GetCart(cartId))
        .Then([ExpectResponse(OK, Body(new { products = new[] { "socks" } }))],
            ct);
```

Messages from other systems, and time:

Wolverine configures `Publish(...)` automatically. Kafka and RabbitMQ configure it with `PublishingTo(...)`, using the app's producer or connection and the plugin's header names and JSON options. Marten configures `AppendToStream(streamId, events...)` automatically. Use these steps in Given to establish state, or in When to test their effects. Given messages and events don't count in the When expectations.

```cs
[Fact]
public Task ConfirmingThePaymentOfAnOrder_MarksItPaid() =>
    api.Given(AddProduct(cartId, "socks"), CheckOut(cartId))
        .When(Publish(new PaymentConfirmed(cartId)))
        .Then([ExpectPublished(new OrderPaid(cartId))], ct);
```

```cs
[Fact]
public async Task LeavingACartForADay_ExpiresIt()
{
    await using var shop = new ShopApi();

    await shop.Given(AddProduct(cartId, "socks"))
        .When(Action(_ =>
        {
            shop.AppClock.Advance(TimeSpan.FromDays(1));
            return Task.CompletedTask;
        }))
        .Then([ExpectPublished(new CartExpired(cartId))], ct);
}
```

To use an app service without writing another plugin, configure `api.With(spec => spec.PublishingWith<TPublisher>(...))` or `AppendingToStreamWith<TAppender>(...)`. The callback gets the service, the whole publish or append request with its trace context, and the cancellation token. Each step owns an async DI scope. The existing plugins still record and catch up; the callback owns native routing, batching and transactions. To publish the app's way in every test and keep the plugin, register the app's `IMessagePublisher` adapter in its services: the plugins use it for `Publish(...)` steps.

Only for an app with no idle signal:

```cs
[Fact]
public Task ReadingACheckedOutOrder_EventuallyShowsItPlaced() =>
    api.Given(AddProduct(cartId, "socks"), CheckOut(cartId))
        .When(Eventually(GetOrder(cartId)))
        .Then([ExpectResponse(OK, Body(new { status = "Placed" }))], ct);
```

### What the plugins need from you

- Kafka: set a low `fetch.wait.max.ms` on the app's consumers in the test app. Otherwise each step waits that long for the consumers' next poll. If a consumer subscribes to a topic that doesn't exist at startup, pass `NotWaitingAtStartFor(topics...)` on the Kafka plugin so startup doesn't wait for it before the test creates the topic.
- Kafka with `Consuming(...)`, for an app in another process: Ogooreck can't know when the app is done, so `ExpectNothingPublished` always fails.
- Wolverine: run the tests that expect failed or dead-lettered messages one at a time.
- To wait for only some consumers, use `WaitingOnlyFor(...)` on the plugin, for example `EventStore.Marten.WaitingOnlyFor<CartView>()`, or `WaitingOnlyFor("KafkaProducer")` for a Marten subscription. To skip some, such as a subscription that forwards events to a broker the tests don't read, use `EventStore.Marten.NotWaitingFor("KafkaProducer")`. The choice holds for every test of the specification; for one test class of a shared app, pass it to `api.With(spec => spec.Use(EventStore.Marten.NotWaitingFor("KafkaProducer")))`, and the other tests still wait for all of them.
- For a consumer that no plugin knows, add `CatchUp(ct => ...)`, or `api.With(spec => spec.CatchUp(...))` for one test.

### A message a consumer failed on

When a consumer fails on a message, the tool either tries it again or moves past it. A retried message fails the step after `ConsumerFailsAfter(attempts)` tries, 3 by default. A skipped one lets the step go on. When that failure is the behaviour you test, check it with the plugin, which names the consumer:

- Wolverine: `Messaging.Wolverine.ExpectDeadLettered(message)` when Wolverine moved the message to its dead letter queue, `Messaging.Wolverine.ExpectHandlerFailure(message)` when its error policy keeps retrying it.
- Marten: `EventStore.Marten.ExpectProjectionSkipped<TView>(event)` when Marten skipped the event, as it does by default, `EventStore.Marten.ExpectProjectionFailure<TView>(event)` when skipping is turned off and the projection stopped.
- Kafka: `Messaging.Kafka.ExpectConsumerGroupFailure(group, message)`.
- RabbitMQ: `Messaging.RabbitMQ.ExpectQueueConsumerRejected(queue, message)` when the consumer rejected the message without requeue, `Messaging.RabbitMQ.ExpectQueueConsumerFailure(queue, message)` when RabbitMQ kept redelivering it.
- A catch-up of your own: `ExpectConsumerFailure(message)` and `ExpectConsumerSkip(message)`, which pass whichever consumer failed on the message.
- A failure that names no message, such as a Marten subscription that can't reach its broker: `ExpectConsumerFailure()`, which passes for any consumer failure.

## Trace context

Each step sends a new `traceparent`. The app must carry it into every message and event it writes, as a `traceparent` header, usually from `Activity.Current.Id`. Ogooreck counts the messages and events that carry the When step's trace id, which keeps parallel tests on a shared broker apart. When `ExpectPublished` finds nothing although the app published, check that the message carries `traceparent`. Work without a request, such as a timeout handler that continues the trace of the stream's last event, counts for the step that triggered it when the handler's span links to the current activity: `StartActivity(name, ActivityKind.Internal, lastEventContext, links: [new ActivityLink(Activity.Current!.Context)])`.

## Traces and metrics

```cs
[Fact]
public Task CheckingOut_PublishesAndHandlesOrderPlaced() =>
    api.Given(AddProduct(cartId, "socks"))
        .When(CheckOut(cartId))
        .Then([
            ExpectTrace(Span("POST /carts/{id}/checkout",
                Span("publish OrderPlaced",
                    Span("handle OrderPlaced"))))
        ], ct);
```

```cs
[Fact]
public Task CheckingOut_CountsAWebOrder() =>
    api.Given(AddProduct(cartId, "socks"))
        .When(CheckOut(cartId))
        .Then([
            ExpectMetric("orders.placed",
                new Dictionary<string, string>
                {
                    ["channel"] = "web",
                    ["cart.id"] = cartId.ToString()
                },
                increase: 1)
        ], ct);
```

Measurements without a trace id (observable instruments, counters outside a request, anything over OTLP) can't be tied to a test: filter by a tag unique to the test, such as `cart.id`, or run those tests serially.

## Troubleshooting

Start from the failure message and the spans, not from the code. If the MCP server is configured, run the tests through `ogooreck_test_run`, on a project with a filter or on a whole solution in one call; it sets `OTEL_EXPORTER_OTLP_ENDPOINT`, so Ogooreck exports the spans with no telemetry code in the tests (`OGOORECK_OTLP_EXPORT=false` turns it off). Every Ogooreck span names its test in `test.case.name`.

The MCP server reads TRX results for runner outcomes, skipped tests, timings and cleanup errors; spans explain the work inside the tests. The test projects need no extra package for it: VSTest has a TRX logger, and on Microsoft.Testing.Platform the server passes `--report-trx` when the projects use `Microsoft.Testing.Extensions.TrxReport`, or xUnit v3's own `--report-xunit-trx`. Without a TRX option shared by all projects of the run, the result has `ResultsFrom` set to `dotnet test output`, and `LostDetails` says what is missing. See the [migration guide](https://github.com/oskardudycz/Ogooreck/blob/main/docs/migration.md) when upgrading from 0.x.

### A failing test

1. Read the message. It names the step (`When request POST /carts/{id}/checkout`), what was expected, what was found, and the response body or the numbered list of messages.
2. `ogooreck_test_spans` shows the test's span tree: Before, Given, When and Then, the catch-ups and expectations, and the app's spans under each request. `ogooreck_scenario_diagram` draws the steps and the messages they caused. `ogooreck_find_spans` searches by name, error or attribute.
3. A message the app published that `ExpectPublished` doesn't see usually lacks the `traceparent` header.

### A slow test or run

Ask which test takes longest, whether it always does, what makes it long, and whether the tests ran in parallel:

- `slowestTests` in the run result, with `SpanSeconds`: how much of each test its spans cover. The rest is time no span explains.
- `ogooreck_critical_path`, without a pattern for the whole run or with a test's name: the chain of spans that set the time, and Self segments for time no span covers, such as a build, an app start or a wait for a lock. Shortening a span off the path doesn't help.
- `ogooreck_slowest_steps`: the slowest steps, catch-ups, app starts and expectations, with what each waited on.
- `repeat` with a filter shows whether the time is stable, and flags `DurationOutliers` when an attempt is over 10x slower than the median.
- Usual causes: an app started per test class (share it through a fixture), a catch-up waiting for a consumer's poll (a low `fetch.wait.max.ms` for Kafka), and work without spans. Add a span for unexplained time before guessing.

### A flaky test

- Pass `repeat`, or `repeatFor` in seconds, so the tests run until the first failure, and `repeatUntil` with a regular expression to stop only at the failure you're after.
- `ogooreck_concurrent_spans` with the span id of the failed run lists what ran beside it, also in other tests.
- Usual causes: data shared between tests (give each test new ids), time read from the real clock (use a `FakeTimeProvider`), two copies of the app on one consumer group or queue (give each copy its own), a message without `traceparent`, and a sleep instead of a catch-up.

### A hanging test

- Pass `hangTimeout`, for example 0.5: the run stops once the tests send no span for that many seconds after their first Ogooreck span, on VSTest and Microsoft.Testing.Platform alike. `RunningWhenAborted` names the hung test and `NeverEnded` lists the spans whose parent never ended. A test without any Ogooreck span hung before its first step; use the runner's own hang dump for it.

### Passes here, fails elsewhere

- The MCP server's export makes Ogooreck listen to every `ActivitySource`, which can hide a bug in code that behaves differently with a listener. Run the test with plain `dotnet test` too.
- For a CI run, download the spans file the run saved, or its Collector's file, and read it with `ogooreck_import_spans`. Every `ogooreck_test_run` saves its own spans in `SpansFile`, so you can return to an earlier local run the same way.
- To find code no test reaches, pass `coverage` with the library name, and narrow it with `coverageFiles`, `coverageTop` and `coverageSort`.
