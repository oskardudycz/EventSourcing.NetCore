# Open decisions: Q&A

Decisions left open while porting the Java e-commerce sample, gone through one at a time. Source: `specs/e-commerce-port/to-discuss.md`.

## Q1 (spec r12). How many topics should one app's Kafka producer handle?

In the Java sample, each app has one message bus that declares every topic it writes to at startup, maps each message type to a topic, and refuses messages for undeclared topics. In .NET, `KafkaProducer` is built around one topic from configuration, which led to a topic parameter accepted only when it equals the configured one, a "not declared" error, and the topic named in both configuration and shopping carts code. Options: one topic per producer (publish takes only the message and key; the check and its ported test go away), or several topics per producer as in Java (declared at startup, topic chosen per message, others refused). Recommended: one topic per producer.

**Answer:** We should follow JVM here, KafkaProducer is like KafkaTemplate in Spring.

## Q2 (spec r12). Where should declaring topics and routing messages live?

Spring's `KafkaTemplate` sends any message to any topic and does not declare topics or route. In the Java sample, a shared `KafkaMessageBus` used by every app does that: each app registers routes (message type to topic and key), the bus declares the topics at startup and refuses unrouted messages. Options: a shared Kafka message bus in `Core.Kafka` as in Java, with the shopping carts `MessageBus` becoming route registrations; or each app keeps its own small bus class calling `KafkaProducer`, with declaration done per app. Recommended: shared bus in `Core.Kafka`.

**Answer:** We may need to adjust it if needed

Dude, I didn't say to rename it, right? Or did I? I said about role

Clarification: `KafkaProducer` keeps its name; it takes the role `KafkaTemplate` has in Spring (sends to the topic and key it is given). The open part is the layer above it, which knows the routes, declares topics at startup and refuses unrouted messages: a shared bus in `Core.Kafka` (each app only registers routes), or each app's own bus class (each app holds its routes and declares its topics).

**Oskar:** what do you mean by shared bus? that all modules use it?

Clarification: shared code, not a shared instance. One bus class in `Core.Kafka`; each app runs its own copy with only its own routes and topics. The apps stay separate processes. The alternative is each app writing its own bus class, as the shopping carts `MessageBus` does now. (The claim that the Java bus class lives in shared core code and each module's configuration registers its routes is from memory and not yet checked.)

**Oskar:** Dude, you're not using /brainstorm skill, don't you?

**Oskar:** Why do you need to do research?

**Oskar:** it's whatever the Java sample does.  - are you joking? Where did I said that. I don't want Java copy, but migration following idiomatic way. STOP BS ME AND SWINGING LIKE PENDULUM. We're discussing, and use tf brainstorm skill as asked

## Q3 (spec r12). How should the topic and key reach `KafkaProducer` in .NET?

Today modules publish through `IEventBus`; `EventBusDecoratorWithExternalProducer` forwards events marked `IExternalEvent` to `IExternalEventProducer`, which sends them all to one configured topic with no key. The shopping carts app bypasses this with its own `MessageBus` calling `KafkaProducer` with a topic and key. Options: extend the existing path (each module registers topic and key per external event once, the decorator passes them to the producer), or keep a bus class per module that calls `KafkaProducer`. Recommended: extend the existing path.

**Answer:** And how jvm does it?

Clarification (from the Java code): core has one `MessageBus` interface with in-memory, Kafka and RabbitMQ implementations; configuration picks one and the app has one bus. Each module provides `MessageRoutes` (message type to channel and key), `MessageChannel` and `MessageQueue` beans; Spring passes them all to the bus when it is created. The Kafka bus declares every channel and queue (plus dead-letter topics) in its constructor, sends through `KafkaTemplate`, and refuses a message routed to an undeclared channel. Publishers such as the shopping carts forwarder only call `messageBus.publish(...)`.

**Oskar:** Man, how did you make those notes and questions if you clearly don't know what you're doing asking for everuthing?!

Can we do it accordingly in .NET? I don't care about existing code, I want to port the solution, not monkey patch current way. As said,  I want to port it in the .NET idiomatic way. but port

## Q4 (spec r12). How much of the Java messaging core should the port cover now?

Asked before the analysis: publishing, consuming, versioning, fault injection, three transports; recommended Kafka publishing and consuming first.

**Answer:** Dude, then stop bs me and analyse first those notes in the spirit I wrote you, do proper work and check JVm samples and .NET code on what has to be done. Dude, seriously, wtf

Analysis written to `messaging-port/findings.md`.

## Q5 (spec r12). Where should the ported messaging core live?

Java keeps it inside the e-commerce sample; this repo keeps shared infrastructure in root `Core.*` projects, and `Core.Kafka` and `IEventBus` are used by other samples. Options: root `Core` area next to the existing pieces, other samples untouched; or inside the e-commerce sample. Recommended: root `Core` area.

**Answer:** I think that it'd be good if we move also the message bus and align other examples, we have alsready stuff like eventtypemapper etc. We can reuse it, right?

Clarification on reuse: `EventTypeMapper` fits (full name by default, custom names, name to type) but is one static instance per process (four apps in one test process would overwrite each other's names), resolves any type in any loaded assembly (Java only trusted packages), and has no old names with transformers. `EventEnvelope`/`EventMetadata` lack correlation, causation and customer ids and the source. `Core.OpenTelemetry`, the Polly retry policy, `KafkaProducer` and `IEventHandler<T>` fit their Java counterparts. `IEventBus` is used in 15 sample files and in `Core`, `Core.Kafka`, `Core.Marten`, `Core.Scheduling`, `Core.Testing`.

## Q6 (spec r12). What should the ported bus replace in Core?

Java has one bus for commands and events, in process and between apps. .NET has `IEventBus` (events in process), `ICommandBus` (commands in process) and `IExternalEventProducer` with `KafkaConsumer` (events between apps). Options: the ported bus replaces all three, or only the external path.

**Answer:** We should do a messagebus that has two interfaces IEventBus and ICommandBus and also align the naming event envelop and message envelop as we hav etc. thoughts? Check how much different they are?

Comparison written to `messaging-port/findings.md` (section "Java bus and envelope against .NET").

## Q7 (spec r12). When a command goes through the bus over Kafka, what should the caller of `ICommandBus.Send` get?

Options: Java's meaning (`Send` returns once the command is on its channel; the handler runs later; controllers needing the result call the module directly), or today's meaning kept (`Send` always in process; commands to other modules go another way, such as `IAsyncCommandBus.Schedule`).

**Answer:** Ok, could you start with just renames and sending PR?

Java's meaning

**Oskar:** I mean, what are your thoughts on migrating them?

**Oskar:** I askedon your thoughts. And you give me nothing besides vague bs

**Oskar:** Dude, I'm not asking about the size of change

Clarification: samples outside ECommerce (MeetingsManagement, Tickets, SmartHome, KurrentDB ECommerce) call `ICommandBus.Send` only from controllers and return 201/200 after it, relying on the handler having run. With Java's meaning over an asynchronous transport, that response could come before a failure. Suggested: endpoints call handlers directly; the bus carries later or cross-module work.

**Oskar:** Also what is kafka branch goal? It looks strawman change than thr real one to me. also what do you mean by "What breaks isn't the runtime, it's the HTTP contract. Every Send call outside ECommerce sits in a controller:" ????

Clarification: the Kafka branch copies Java's visible Kafka results onto the old one-topic producer without porting the bus; real parts are the broker without auto-create, the topic-creation helper, and `ECommerce.Tests` on real Kafka. Suggested carrying those into the bus port and closing that PR.

**Oskar:** Dude, we can have in memory bus that does similar to what it does now, and kafka message bus or not?

**Oskar:** Dude, you're making things up, don't you?

Checked in the Java code: `OrderSaga.onOrderPlaced` publishes `AuthorizePayment`; controllers use facades, none uses the bus. Found: `OrdersController` calls `PaymentFacade`.

**Oskar:** The detail I hadn't mentioned. OrdersController calls PaymentFacade directly. - that shouldn't happen

Checked: one endpoint, `POST /orders/{orderId}/payments/{paymentId}/checkout-session` in `OrdersController`, calls `PaymentFacade.createCheckoutSession` (payment id, order id, return pages) and answers 303 to the gateway's session URL.

**Oskar:** In our case it should be a sync call through http

Checked: Java's payments module has no HTTP controllers besides the sandbox pages; `createCheckoutSession` exists only as a facade method. So the call needs a Payments.Api endpoint that Java does not have. Asked whether that endpoint should appear in Payments' OpenAPI or stay internal.

**Oskar:** Add also issue or not to jvm to distribute this and note it down.

A documented endpoint. - why are you using this bs "document" teminology

Decided: Orders.Api calls Payments.Api synchronously over HTTP to open a checkout session, and the Orders endpoint redirects to the session URL. Filed in the Java repo as https://github.com/oskardudycz/EventSourcing.JVM/issues/101, linked to the split into apps (#97).

**Oskar:** Dude, so going back to my question about message bus migration/alignment what are your thoughts?!

**Oskar:** Dude, I don't ask you to decide for me but your thoughts vs merge or add core project in ecommerce e.g. or some align some not.

Thoughts given: root Core with every sample moved to the in-memory form and only cross-process apps using routes and Kafka (one bus in the repo, simple samples unchanged); against a core project inside ECommerce (two buses, envelopes and mappers side by side) and against moving every sample onto the full Java machinery.

**Oskar:** ok, so what do you recommend?

IEventBus and ICommandBus can be explicitly implemented in Inmemorybus, right? And we may have IMessagBus similar to java, or not?

**Oskar:** wouldn't that be a good middleground?

Recommended: `IMessageBus` as the transport contract (publish a list, wait for catch-up), implemented by the in-memory and Kafka buses, which also implement `IEventBus` and `ICommandBus` explicitly; one instance registered under all three; handlers stay in DI. `ICommandBus.TrySend` means "a handler was found" in memory but can only mean "a route exists" on Kafka.

**Oskar:** Moving them would hand them concepts they never use and change what they teach, without making them better at it. - those are good things to have, doesn't it?

**Oskar:** wouldn't that be a good middleground? (on ids, retries, dead letters and type names in every sample; routes and queues only across processes)

**Oskar:** ok, so what do we have left from original spec or plan besides that?

**Oskar:** Ok, so could you extend spec with /specification based on what we discussed? (also asked what survives from the Kafka pull request, what the later-milestone list means, and what "seven of them also wait for an Ogooreck check" means; then continue the discussion on the remaining open notes)

Clarifications: the Kafka pull request mixes workarounds on the old producer (replaced by the bus port) with what the port needs anyway (broker without auto-create in Compose and tests, the topic-creation helper, `ECommerce.Tests` on real Kafka); recommended closing it and carrying the second part into the bus work. The later-milestone list is the current spec's Out of Scope, which the extension brings in. The seven tests also need Ogooreck checks it lacked at step 4: a gauge's value after Given (two Orders tests), the customer id in message metadata (four purchase tests), a Given step without catch-up or retried until success (one purchase test); not yet checked against Ogooreck 1.5.0. The customer id belongs in the message metadata.

## Q8 (spec r12). Spec extension: what is tested, and through which entry points

Proposed: the ported API tests of each app, sending messages through the app's bus with Ogooreck; the bus contract in Core with Java's bus tests ported; the other samples' existing tests unchanged.

**Answer:** I already merged it. (the Kafka pull request)

dude, this is what I want to expand spec, right? (the four later-milestone items)

Why Ogooreck is blocking it? Can't we test them with what ogooreck gives and then add those cases in parallel?

Note down in agents.md and in memory to never use "seam" world to me

then we should add tests for our implementations if we don't have them based on java (on the bus contract tests)

yes we should turn them one by one, also we agreed that kafka tests etc for external are not tested inside modules but ecommerce.tests which are e2e, didn't we? (same for Java)

3. fine

DUDE< SAME TRANSPORTS AS JVM

which one?! (the two pieces of the Kafka pull request that the bus port replaces)

A

**Oskar:** yes, didn't I tell that? (A: the checkout-session endpoint is listed in Payments' OpenAPI)

**Oskar:** I don't understand, you said it replaces JVM stuff. I don't care what you added around Kafka in last PR, but the desired outcome. Ogooreck gaps: file an issue and put todo with fixes that should come after fixing those issues

Filed Ogooreck issues 51 (gauge value), 52 (Given without catch-up, Eventually in Given), 53 (key, headers and metadata of published messages); `todo.md` lists the test fixes that follow them. Until then the tests use the closest check Ogooreck has.

**Oskar:** They can wait until the queues have caught up. - what tf you mean? I told you no "tests for later" only disabled if tthe code doesn't work and gradually enabled, right?!

Clarification: "wait until caught up" means a test waits for consumers to process published messages before checking. Rule confirmed: a ported test is disabled only while its code does not work and is turned on as soon as it works; tests with an Ogooreck gap are turned on with the closest check available.

**Oskar:** (on not losing a command) dude, are you nuts, we have marten here, right? (on catch-up waiting) I don't understand that's why we have ogooreck for right?

Settled: messages that follow saved events are published from Marten subscriptions, which resume from their checkpoint after a crash, as the shopping carts forwarder already does and as Java publishes from event store subscriptions; no separate outbox is needed for that. Waiting for consumers in tests is Ogooreck's job through its plugins (Marten, Kafka, RabbitMQ); `IMessageBus` gets no catch-up method.

**Oskar:** in memory can be only enabled internally and for tests, right?

Clarification: in .NET the in-memory bus carries messages only inside one app: apps whose messages never leave the process, and module tests. Java's in-memory purchase test has no .NET counterpart unless all four hosts share one in-memory bus; proposed as a recorded difference (purchase tests on Kafka and RabbitMQ only).

## Q9 (spec r12). Do samples whose messages never leave the process declare channels, queues and routes on the in-memory bus?

**Answer:** Dude, just migrate them so they don't work and cut bs

Recorded as: the other samples move to the bus the same way as e-commerce, with their declarations, and keep working.

## Q10 (spec r12). Do `MessageEnvelope.Data` and `MessageMetadata.EventId` become `Message` and `MessageId`, as in Java?

**Answer:** Yes

## Q11 (spec r12). Type header name: `__TypeId__` (Spring Kafka's JSON type mapper name, used by the Java bus) or `message-type` (Wolverine)?

**Oskar:** is __TypeId__ our thing or Spring ?

Spring's: the Java bus uses `DefaultJacksonJavaTypeMapper.DEFAULT_CLASSID_FIELD_NAME`.

**Answer:** ok, let's use __TypeId__ for now

## Q12 (spec r12). What happens to `IAsyncCommandBus`?

**Oskar:** Who uses IAsyncCommandBus now? Can we drop it?

Checked: no app registers it (`AddMartenAsyncCommandBus` only runs with `useExternalBus: true`, which no caller passes; `AddKurrentDBAsyncCommandBus` is called only in its tests). HotelManagement's `GroupCheckoutSaga` and choreography `GuestStayDomainService` take it as a constructor parameter; only `GroupCheckoutSagaTests` uses it, through a hand-written stub.

**Answer:** Then we can drop it, right?

Decided: drop `IAsyncCommandBus`, its Marten and KurrentDB implementations and their tests, `CommandForwarder`, the `useExternalBus` flag and `ICommandBus.TrySend`. HotelManagement's saga and domain service take `ICommandBus`; their test checks sent commands through the in-memory bus.

## Q13 (spec r13). Which other JVM tests are ported?

Read: `ShopTelemetryInBrowserTests` (Chromium shops on Kafka, KurrentDB and PostgreSQL; pages show no error while views catch up; the order page updates in place; the purchase reaches Grafana as a trace, metrics and logs), `ApiExceptionHandlerTests` (a view not caught up answers 503 with `Retry-After: 1` and the detail), `SubscriptionCheckpointsTests` (the JVM PostgreSQL event store's checkpoint comparison), `StuckSubscriptionTests` (a stuck subscription fires the Grafana "views falling behind" alert naming it), `MessageProcessorTests` (one span per processor, none for an unhandled message, error on failure), `RetryBackOffTests` (the JVM back-off delays).

**Answer:** I mean if they'reuseful yes. (then) and wtf you plan to migrate them? At this point after doing shipments steps should we have them? In general we should test our infrastructure, and code that's used and have e2e tests. Not tests for the sake of tests. And WTF not in this milestone? WHERE WHERE WOULD IT BE THE RIGHT MILESTONE?!

Rule recorded: port tests of our infrastructure, of code that is used, and the end-to-end tests; not tests for their own sake. Ported: `MessageProcessorTests` (bus spans per handler), the `ApiExceptionHandlerTests` scenario through the Orders API, `ShopTelemetryInBrowserTests` with the order pages. Not ported: `SubscriptionCheckpointsTests` (Marten's job), `RetryBackOffTests` (Polly's delays; the failure tests cover the behaviour). The order pages, served through the YARP gateway decided in Q27, belong to the orders group.

## Q14 (spec r13). Does the Aspire step (AppHost as the way to start the sample, the gateway in it, Grafana with the JVM dashboards and alerts) go into this spec, so both Grafana tests are ported here?

**Oskar:** The .NET sample has no Grafana. - why, then ok, after we settle that let's discuss aspire, grafana and the rest to extend the spec

**Answer:** yes, all will be ported, including dockerisation, workshop etc. eventually

## Q15 (spec r14 review). How is a handler tied to a queue?

The JVM ties each handler to one queue and message type: `subscribe(queue, type, handler)` (`OrdersConfig.java:218-223`); a message whose type has no subscription on its queue is skipped (`MessageBusTests.messageWithNoSubscriberInTheQueueIsSkippedAndTheNextOneIsHandled`). r14 instead listed message types on the queue declaration and called every DI handler of the type. Discussed: a per-type registration naming the queue, the r14 type list, and dropping the queue from the registration with one queue per channel per app.

**Oskar:** And seriously this is an accessible way and that's how we do it in JVM?

**Oskar:** Is there a better way for both?

**Oskar:** I mean on the registration?

**Answer:** I mean, then just do like in Java with also returning IServiceCollection.

Decided: a handler is registered per queue and message type as in the JVM `subscribe(queue, type, handler)`, as an `IServiceCollection` extension that returns the collection for chaining, for example `services.Subscribe<PaymentAuthorized, OrderSaga>("orders-payments-responses")`. Queue declarations list no types. A message whose type has no subscription on its queue is skipped.

## Q16 (spec r14 review). What does the Payments.Api endpoint that opens a checkout session look like?

In the JVM, `OrdersController.openCheckout` calls `PaymentFacade.createCheckoutSession(CreateCheckoutSession(paymentId, referenceId, successUrl, cancelUrl))` in process, gets `CheckoutSession(url, expiresAt)` and answers 303 to its URL. Q7 decided Orders.Api calls Payments.Api over HTTP, and that the endpoint is listed in Payments' OpenAPI; its route, request and answer were not decided. Proposed: `POST /payments/{paymentId}/checkout-session` with `{ referenceId, successUrl, cancelUrl }`, answering 200 with `{ url, expiresAt }`; an open session is returned again; 404 when the payment does not exist or has another reference, 409 when it is not pending, 502 when the gateway call fails, as the JVM `ApiExceptionHandler` maps the facade's exceptions. Orders.Api keeps the 303 to the session URL.

**Answer:** ok, add this endpoint also to jvm, evne if nothing uses it for now.

Decided: as proposed. The JVM gets the same endpoint in its payments module, even though nothing calls it yet.

## Q17 (step 9). What does a Marten store subscription do with an event whose handler keeps failing?

Marten does not retry a failing subscription handler; it only skips the event as a dead letter or pauses the subscription. The JVM `SubscriptionProgress.failed` tries 3 times, then dead-letters an event that fails for good (`NonTransientDataAccessException`, `UnreadableMessageException`) and keeps retrying on any other error. Proposed: retry 3 times with Polly, as the JVM does, then either (a) pause the subscription through Marten's `ReportCriticalFailureAsync` or (b) keep retrying forever, as the JVM does.

**Oskar:** I'd retry 3 times with Polly, as the JVM does. - yes

**Oskar:** This matches the JVM, but we'd write the retry loop ourselves, because Marten has no such mode. - is it hard?

**Answer:** Then do it

Decided: (b). Polly retries with `MaxRetryAttempts = int.MaxValue`, exponential back-off and a capped delay; after the 3rd attempt an event that fails for good goes to Marten's dead letters, any other error keeps being retried until the handler succeeds or the app stops.

## Q18 (step 9). Which type names do messages between apps carry?

26.4 had each reading app register the full name the writing app writes for its own copy. Discussed: a naming convention without namespaces, reader-only registration of the writer's full name, and an explicit stable name registered on both sides.

**Oskar:** Why do we need explicit mapping for all the contracts?

**Oskar:** i think that in general we should have convention and register manually if that changed, the rest we should just use convention based registration, thoughts?

**Oskar:** I mean, the general rule is that we try to share the full name, so it works out of the box, but in some case we can show the explicit mapping or true that for external we can have explicit mapping for now

**Oskar:** maybe it'd be worth to have already explicit stable, thoughts? Maybe it should also include the version name as suffix?

**Answer:** the suffix can't be _ it should be more like : or something so it's parse'able

Besides it makes sense for internal to start with class name, for outside explicit. We should also align that eventuall in Jvm, please note it down and continue finishining finally step 9

Decided: a message inside one app keeps its class's full name. A message between apps has an explicit stable name with its version after a colon, `<writing module>.<message in snake case>:v<version>`, for example `meetings.meeting_created:v1` and `shopping_carts.shopping_cart_checked_out:v1`, registered by the writing app and by every reading app. A breaking change gets the next version; readers keep the old name as an old name with a transformer. The JVM is aligned later.
