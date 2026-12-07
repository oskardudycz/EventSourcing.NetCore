# Decisions to discuss

Decisions made while Oskar was away, and questions left open. Each says what was done or what is waiting, and the alternative.

## Step 7: Kafka as in the JVM

1. **Type header name.** The type travels in `__TypeId__`, the header the JVM bus writes (Spring's default). The alternative is a .NET name such as `message-type`; nothing reads the header across the two stacks.
2. **When the producer declares its topic.** `KafkaProducer` declares its topic before its first publish. Declaring when it is built needs a synchronous wait, which the threading analyzers refuse. The alternative is a hosted service that declares the producer's topic at startup, which needs a way to reach the producer's topic behind `IExternalEventProducer`.
3. **The Carts module references Core.Kafka.** Carts' `MessageBus` sets the topic and key, so it depends on `KafkaProducer`, not on `IExternalEventProducer`. The alternative is a topic and key on `IExternalEventProducer` in Core, which changes every implementation (`KafkaProducer`, the Nullo and test producers) and `EventBusDecoratorWithExternalProducer`.
4. **Unkeyed messages from the other modules.** Orders, Payments, Shipments and MeetingsManagement publish through `IEventBus`, so their records have no key. The JVM keys them by order or payment id. This comes with porting those modules.
5. **The Aspire AppHost still auto-creates topics.** It sets `KAFKA_AUTO_CREATE_TOPICS_ENABLE=true`, and its Kafka health check produces with `AllowAutoCreateTopics`. Left for the Aspire discussion.
6. **`init-kafka` in the root Compose file.** It still creates the old `Carts`, `Orders`, `Payments` and `Shipments` topics with 1 partition. It is not in the `ci` profile. Orders still consumes the old `Carts` topic, which nothing has published to since step 5. Remove both?
7. **Ogooreck gap: record key and headers.** No Ogooreck expectation can check a published Kafka record's key or headers, so the Carts checkout test does not assert the cart key (21.3 asks for it). Filed: https://github.com/oskardudycz/Ogooreck/issues/53.
8. **Two `ShoppingCartCheckedOut` types share a name.** `KafkaConsumer` finds the type by its short name in the assemblies the entry assembly references. Carts and Orders each have a `ShoppingCartCheckedOut`. In `ECommerce.Tests` all apps run in one process, so the Orders consumer may pick the wrong type or none. It matters once the purchase tests run.
9. **Helpdesk samples changed.** Helpdesk and Helpdesk.Wolverine have their own copies of a Kafka producer. Both now declare their topic, because the test broker no longer creates it.

## Open from steps 5 and 6

10. `plan.md` says ported tests keep the JVM method names in PascalCase; the shop tests now follow the Ogooreck `Scenario_Outcome` rule. Update the plan?
11. Rename the remaining tests that do not follow `Scenario_Outcome`: Orders pages, `PurchaseTests`, Payments, `JvmDocumentsComparisonTests` and the step 4 and 5 API tests?
12. File a JVM issue for cookie support in `ApiE2ESpecification`, like Ogooreck #50?
13. File an issue: `DockerCompose.PortAsync` in `Core.Testing` throws a `NullReferenceException` when Docker is down, instead of saying so.
14. Close JVM #5 (long polling with `If-None-Match`)? PR #94 seems to have done it.
15. **Flaky JVM tests.** On 2026-12-06 the JVM CI failed on tests unrelated to the change being tested. On PR #96 the failures were `KurrentDBEventStoreTests.concurrentAppendsWithTheSameVersionLetExactlyOneWin` (Java 22), `KurrentDBEventStoreMetadataTests.aSubscriptionThatRecoversRecordsALowLagForNewEvents` and `KafkaMessageBusTests.waitingForCatchUpFailsNamingTheGroupWhenAHandlerDoesNotFinish` ("Invalid timeout (-48ms)", Java 27). On the dependabot PR the failure was `KurrentDBEventStoreTests.aSubscriptionHandlesAnEventStoredUnderAnOldName`. The failed jobs on #96 were re-run. File a JVM issue?

## Next

16. Payments, Orders and Shipments behaviour is not planned yet (the plan's "Not planned yet" has only 22.1). Porting them needs a spec and plan update first, as steps 5 and 6 had.
17. The Aspire discussion.
18. **Opening a payment checkout session crosses apps.** In Java, the orders endpoint that opens a checkout session calls the payments module in process. Decided: Orders.Api calls Payments.Api synchronously over HTTP, then redirects the shopper. Filed in the Java repo: https://github.com/oskardudycz/EventSourcing.JVM/issues/101. Decided: that Payments.Api endpoint is listed in Payments' OpenAPI, as a difference from the JVM.

19. **Registering a projection or saga as a whole.** Handlers are subscribed per message type (`Subscribe<PaymentAuthorized, OrderSaga>(queue)`, `Project<ShoppingCartOpened, ShoppingCartDetails>(...)`), so a forgotten type goes unnoticed. Oskar: "I could be fine for now, but we still need to make it more accessible later, as it's super easy to forget to register some handler". The JVM subscribes a whole processor that says which types it handles (`MessageProcessor.canHandle`); a .NET equivalent would register a class once and read its types from the `IEventHandler<T>` interfaces it implements, as Marten registers a projection.

20. **Orders reads every reply on Kafka.** Kafka has no queues, so Orders' consumer group reads all of `payments-responses` and `shipments-responses` and skips replies whose URN is not an order's (spec 25.2, 25.9). Oskar: "ok, let's start with first, we'll need to also adjust JVM, but also think how to make it better, as I think that orders should see all responses from all modules". Oskar, on what he meant: "I mean that more than one module may be sending requests, not only orders, so I don't think that single response topic is always correct, and we'll need to eventually have more responses topics even for governance and security". Open: how the response topics are split and named, and who creates them.
