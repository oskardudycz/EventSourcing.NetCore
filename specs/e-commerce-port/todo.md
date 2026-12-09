# Todo: E-commerce port, step 1: the same API contracts as the JVM sample

Plan: `plan.md`. Spec: `spec.md`.

## Steps

- [x] 1. Document ProblemDetails on the JVM error responses and move the JVM documentation tests into the module tests (1.1-1.7, 2.1-2.4)
- [x] 2. Copy the JVM EventCatalog into the .NET sample (3.1-3.3)
- [x] 3. Copy each module's JVM contracts: OpenAPI and AsyncAPI documents with stub endpoints and handlers (6.1-6.2, 7.1-7.16, 9.1-9.14, 11.1-11.16, 12.1-12.12, 14.1-14.14, 15.1-15.13, 4.1, 5.3)
- [x] 4. Copy the JVM API and purchase tests (8.1, 10.1, 13.1, 16.1, 18.1, 4.1, 5.1-5.3; app-level documentation part dropped by Q22)
- [x] 5. Port the shopping cart behaviour behind the cart API (19.1-19.7)
- [x] 6. Port the shop pages (20.1-20.3)
- [x] 7. Set Kafka up as in the JVM (21.1-21.4)

## Messaging milestone (spec r16, groups 23 to 33)

- [ ] 8. Rename the envelope to the JVM names (23.1, 23.5): in progress on branch `e-commerce-message-envelope`, in its own pull request; not finished or built yet.
- [x] 9. One bus with three transports for every sample, store subscriptions calling handlers directly, the route opt-out for single-process samples, and the async command bus deleted (23.2, 23.3, groups 24 to 26, 27.1, 27.2, group 28, group 29, 33.4)
- [x] 11. Port the payments, shipments and orders modules with the sandbox pages, the gateway and the browser tests, and run the purchase across the four apps on Kafka and RabbitMQ (groups 30 to 32, 22.1, 23.4, 25.5, 25.9, 27.3, 33.1-33.3, 33.5-33.7)
- [ ] 10. JVM: the checkout-session endpoint `POST /payments/{paymentId}/checkout-session` in a `payments` OpenAPI document, Kafka without queue topics or routing consumers (25.2, 25.9), another module's channel declared for publishing, checked at start and never created (25.4), modules that stand on their own (own message copies, routes and type names; reply queues declared by the owning modules), sandbox tests on `InMemoryMessageBus`, the order tests that need payments or shipments moved out of `OrdersApiTests` (30.3), `MessageSource` replaced by flat stream id, stream position and log position fields filled only for events read from the event store (23.2) and event store subscriptions in batches, traced as 29.7 says: a batch span linked to the messages, each projection apply in its own span under the message's trace, linked to the batch span and the poll (29.5, 29.6, 29.7), and messages between apps written under explicit stable names with a version after a colon, such as `shopping_carts.shopping_cart_checked_out:v1` (26.4, Q18), handlers registered by message type instead of `subscribe(queue, type, handler)`, what an app listens to declared per broker (a RabbitMQ queue with its binding, a Kafka consumer group on a topic with a key pattern, no queues in memory), and `OrdersConfig` keeping its own reply queues (25.1, 27.1, spec r24 "Who declares what") (spec "JVM changes"); in the JVM repo, Oskar names the branch; runs last, after step 11 and the alignment in `plan.md` "Not planned yet" (Aspire, Grafana, the dockerisation, the workshop); blocks no .NET step. The split into four apps is JVM issue 102.

32.9 was met by step 5. 33.6 is ported in step 11 and stays skipped until Grafana is set up (`plan.md`, "Not planned yet").

- [ ] Step 11 follow-up: `CartPaymentAndShipmentCommandsRecordNoOrderMetrics` checks `ExpectMetric("eventdriven.command.handle", ...)` for `CheckOutShoppingCart`, `AuthorizePayment` and `ReserveStock`, as the JVM test does (33.5), once .NET records the `eventdriven.command.handle` metric; until then it checks the published messages and the handling spans as the closest check.
- [ ] Step 11 follow-up: the KurrentDB subscription to `$all` retries a failing batch forever, so one event that always fails stops every later event. It gets a retry policy and dead letters in the same way as the Marten subscription (`MartenEventPublisherTests`: an event that keeps failing is dead-lettered after the third attempt and the next event is handled). Oskar: "note down in the follow up to have the retry policy for that and dead letter in a similar way as marten does."

## After the Ogooreck issues are fixed

- [ ] Versions passed explicitly, as Emmett's command handler and the `IntroductionToEventSourcing` optimistic concurrency solutions do: the endpoint reads `If-Match`, passes the expected version to the handler, gets the next version back and sets the `ETag`. Then `OptimisticConcurrencyMiddleware`, the scoped `IExpectedResourceVersionProvider` and `INextResourceVersionProvider` and the Marten and KurrentDB ETag repository decorators are deleted. Apps: Tickets, SmartHome, KurrentDB Carts, MeetingsManagement, KurrentDB Simple and the e-commerce apps (step 11 rewrites them). Sample by sample is fine; no app may lose its version check on the way.
- [ ] https://github.com/oskardudycz/Ogooreck/issues/58: `KafkaMessageBusTests.AConsumerGroupGoesOnReadingAfterItFailsToCommit` is skipped until the Kafka plugin counts a consumer that rejoined its group as its own.
- [ ] https://github.com/oskardudycz/Ogooreck/issues/59: once the Kafka plugin can start an app whose consumer waits for a topic that does not exist yet, `KafkaMessageBusTests.AConsumerGroupReadsItsTopicOnceAnotherModuleCreatesItAfterTheStart` awaits the reading app's start instead of waiting for its "failed to read topic" log, and its `TopicReadFailures` logger goes.
- [ ] https://github.com/oskardudycz/Ogooreck/issues/51: `APlacedOrderCountsAsInProgress` and `AnOrderWithAFailedPaymentCountsAsAwaitingPayment` check the gauge's value after Given, instead of the increase during When; `ThereIsNoOrderMetricsSubscription` checks that the gauges are positive, instead of their increase.
- [ ] https://github.com/oskardudycz/Ogooreck/issues/52: `AStockReservationThatArrivesAfterTheOrderWasCanceledIsReleased` uses a Given step that doesn't wait for catching up and one repeated until it succeeds, instead of the closest check it uses until then.
- [ ] https://github.com/oskardudycz/Ogooreck/issues/53: the four customer-id purchase tests check the customer id in the published messages' metadata directly, and the shopping cart checkout test checks that the record is keyed by the cart.
- [ ] https://github.com/oskardudycz/Ogooreck/issues/49: `ShopInBrowserTests`, `SandboxCheckoutInBrowserTests` and `ShopTelemetryInBrowserTests` use Ogooreck's Playwright plugin instead of driving Playwright directly.
- [ ] No Ogooreck issue filed yet: once Ogooreck can leave a module's internal commands out of `ExpectPublished`, as the JVM `isAbout` filter does, `CapturePayment_AsksTheProviderAndTellsTheRequesterOnlyOnceTheProviderConfirmed`, `CapturePayment_FailsThePayment_WhenTheProviderRefusesTheCapture`, `APaymentTheCustomerNeverPaysTimesOutAndFails_OnceItsValidityPasses`, `APaymentTimesOut_EvenWhenTheProviderRefusesToExpireTheCheckoutSession` and `AHoldThatIsNeverCapturedExpiresAndFailsThePayment_OnceItsDeadlinePasses` expect only the payments response, without the `ConfirmPaymentCapture`, `FailPaymentCapture`, `TimeOutPayment` or `ExpirePaymentAuthorization` command they list until then; the Shipments `SandboxWarehousePageTests.ARejectedPackage_CancelsTheOrder` expects only the `ShipmentFailed`, without the `RejectFulfillment` it lists until then.

## After step 10

- [ ] Copy the JVM `openapi-payments.json` into `eventcatalog/specs` and add `PaymentsOpenApiMatchesTheJvmDocument` in `ECommerce.Tests/Documents`, as the other comparison tests (30.3).
