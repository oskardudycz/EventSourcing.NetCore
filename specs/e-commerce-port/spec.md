# E-commerce port, step 1: the same API contracts as the JVM sample

Revision: 21

## Problem Statement

Oskar wants to port the JVM e-commerce sample (`EventSourcing.JVM/samples/e-commerce`) to .NET gradually, from the outside in. The first increment is the API shape: the .NET sample must expose the same HTTP endpoints and the same message channels as the JVM sample, described by generated OpenAPI and AsyncAPI documents, before any behaviour is ported.

The port replaces the existing `Sample/ECommerce` workshop step by step. Today that sample has four separate APIs (Carts.Api, Orders.Api, Payments.Api, Shipments.Api) with different routes (`api/Carts/...`, `api/Orders/...`), Swashbuckle-generated OpenAPI, no AsyncAPI, no EventCatalog, and only Kafka as a broker. Its existing behaviour and tests must keep working while the new contracts arrive.

When this step is done:

- each .NET API serves generated documents with the same endpoints, channels, operations and messages as the JVM documents, and a test proves it;
- the JVM end-to-end tests exist in .NET as Ogooreck tests, skipped where the behaviour is not implemented yet, so later steps turn them on one by one;
- the JVM EventCatalog lives in the .NET sample.

The messaging milestone (groups 23 to 33, open-decisions Q1 to Q16) follows. Today the .NET sample cannot run the JVM flow: Orders, Payments and Shipments still have the old .NET domain, the apps exchange messages through one-topic Kafka producers with no routes, and the purchase tests are skipped. The milestone ports the JVM messaging: one bus with in-memory, Kafka and RabbitMQ transports, and modules that declare their channels, queues, routes and type names. With it come the payments, shipments and orders modules and the purchase across the four apps. Every sample that uses Core's buses moves to the same bus. When it is done, the ported module, bus and purchase tests run and pass, and no old Orders, Payments or Shipments code is left.

## Solution

Each of the four existing APIs gets the JVM contracts of its module, as stubs, next to the code it already has.

- **HTTP contracts.** Carts.Api gets the four JVM shopping-cart endpoints under `/customers/{customerId}/shopping-carts/current`, and Orders.Api gets the five JVM order endpoints under `/customers/{customerId}/orders`. Each endpoint accepts the JVM request shape and answers `501 Not Implemented` with a ProblemDetails body. The existing `api/...` endpoints stay as they are; none of them shares a route with the JVM endpoints.
- **Message contracts.** Each module gets C# records for the commands and events of its JVM document, and a stub handler per JVM operation. A stub handler carries the AsyncAPI attributes for its channel and operation and throws `NotImplementedException`. Nothing calls it yet: no bus is wired to the new channels in this step.
- **Generated documents.**
  - OpenAPI comes from `Microsoft.AspNetCore.OpenApi`, which replaces Swashbuckle in the four APIs. Carts.Api serves the `shopping_carts` document and Orders.Api serves the `orders` document, both at `/openapi/{name}.json`. The documents contain only the new contracts, not the old `api/...` endpoints. Payments.Api and Shipments.Api serve no OpenAPI document, as in the JVM sample, until 30.3 gives Payments.Api one.
  - AsyncAPI comes from `Bielu.AspNetCore.AsyncApi`. Each API serves its module's document at `/asyncapi/{name}.json`: `shopping_carts`, `orders`, `payments` and `shipments`. Each document declares the three JVM servers (`in-memory`, `kafka`, `rabbitmq`) even though only the documents exist for now.
  - Small document transformers bring the generated output to the JVM conventions where the libraries differ (operation ids, bindings, channel descriptions, response headers, EventCatalog markers).
  - The documents are generated at runtime and checked by tests. They are not exported to files in this step.
- **EventCatalog.** The JVM `eventcatalog` folder is copied into `Sample/ECommerce/eventcatalog`, with the JVM documents in its `specs/` folder. Those copies are also the reference for the structural comparison. They will be aligned with the .NET documents when the port is finished.
- **Tests.**
  - The JVM end-to-end test classes are ported to Ogooreck: the module API tests and each module's documentation tests into that module's `*.Api.Tests`, and the purchase tests and the app-level documentation tests into a new `ECommerce.Tests` project. Tests that fail because the behaviour is not implemented are skipped with a reason.
  - `ECommerce.Tests` also holds the structural comparison of each generated document with its JVM copy.
- **JVM changes first.** The JVM app already returns Spring `ProblemDetail` for its errors, but springdoc does not document it. A separate change in EventSourcing.JVM documents ProblemDetails on the error responses. The regenerated JVM documents are then copied into the .NET EventCatalog. A second JVM change moves each module's documentation tests from `ECommerceDocumentationTests` into that module's test package (Q17), so the .NET port can mirror module tests with module tests.

```text
EventSourcing.JVM                        EventSourcing.NetCore
eventcatalog/  --copy (tracked files)--> Sample/ECommerce/eventcatalog/
  specs/*.json                              specs/*.json  (JVM documents)
                                                  |
                                                  v  structural comparison (ECommerce.Tests)
                                         GET /openapi/{name}.json   (Carts.Api, Orders.Api)
                                         GET /asyncapi/{name}.json  (all four APIs)
```

## Acceptance criteria

Groups 4 and 5 apply to every step: each step keeps them for the projects and tests it changes. Every other group belongs to one module, or to no module (groups 1, 2, 3, 6, 17 and 18), and follows the order of delivery.

### JVM fix

1. A developer of the JVM sample reads the generated OpenAPI documents, so that the documented error responses match what the app returns.
   1.1. GIVEN the JVM `shopping_carts` OpenAPI document WHEN a developer reads `DELETE /customers/{customerId}/shopping-carts/current/product-items` THEN responses 400, 404, 409, 412 and 428 each have content of media type `application/problem+json` with a schema that has the properties `type`, `title`, `status`, `detail` and `instance`.
   1.2. GIVEN the JVM `shopping_carts` OpenAPI document WHEN a developer reads `POST /customers/{customerId}/shopping-carts/current/checkout` THEN responses 400, 404, 409, 412 and 428 each have that ProblemDetails content, AND the 409 response still has the `ETag` header.
   1.3. GIVEN the JVM `shopping_carts` OpenAPI document WHEN a developer reads `POST /customers/{customerId}/shopping-carts/current/product-items` THEN response 400 has that ProblemDetails content.
   1.4. GIVEN the JVM `shopping_carts` OpenAPI document WHEN a developer reads `GET /customers/{customerId}/shopping-carts/current` THEN response 404 has that ProblemDetails content and not the `Cart` schema.
   1.5. GIVEN the JVM `orders` OpenAPI document WHEN a developer reads `GET /customers/{customerId}/orders/{orderId}` THEN responses 404 and 503 have that ProblemDetails content, AND the 503 response still has the `Retry-After` header.
   1.6. GIVEN the JVM sample's existing tests WHEN they run after the fix THEN they all pass.
   1.7. GIVEN the regenerated JVM documents WHEN a developer runs `./gradlew eventCatalogGenerate` THEN `eventcatalog/specs` and `eventcatalog/domains` are committed as generated, AND the JVM CI check that compares them with freshly generated output passes.

### JVM documentation tests per module

2. A developer of a JVM module finds its documentation tests next to its other tests, so that each module's tests are inside that module's tests (Q17).
   2.1. GIVEN the JVM `ECommerceDocumentationTests` WHEN its tests are moved THEN each module's test package has a documentation test class with the tests about that module's documents: `shoppingcarts/ShoppingCartsDocumentationTests`, `orders/OrdersDocumentationTests`, `payments/PaymentsDocumentationTests` and `shipments/ShipmentsDocumentationTests`.
   2.2. GIVEN a JVM documentation test that checks several modules (for example by looping over all groups, or by asserting on two modules' documents) WHEN it is moved THEN it becomes one test per module, in each module's class, asserting only that module's part, AND no assertion is lost.
   2.3. GIVEN the JVM documentation tests about the whole app WHEN the move is done THEN only they stay in `ECommerceDocumentationTests`: the AsyncAPI UI and Swagger UI, publishing from the UI, the combined `/v3/api-docs` document, the docs-only answers that read several modules' catalog pages, and the check that the four module descriptions are different.
   2.4. GIVEN the JVM sample's tests WHEN they run after the move THEN they all pass, AND the number of assertions is unchanged.

### EventCatalog

3. A reader opens the EventCatalog in the .NET sample, so that the domains, services, messages and teams are documented next to the code.
   3.1. GIVEN the JVM fix is merged WHEN a developer copies the files that Git tracks under the JVM `samples/e-commerce/eventcatalog` folder THEN every file Git tracks under the JVM `eventcatalog` after the fix exists unchanged under `Sample/ECommerce/eventcatalog` (147 files before the fix; the fix may add generated pages), AND no `dist`, `node_modules`, `.astro` or `test-results` folder is committed.
   3.2. GIVEN the copied catalog WHEN a reader lists `Sample/ECommerce/eventcatalog/specs` THEN it holds the six regenerated JVM documents: `openapi-shopping_carts.json`, `openapi-orders.json`, `asyncapi-shopping_carts.json`, `asyncapi-orders.json`, `asyncapi-payments.json` and `asyncapi-shipments.json`.
   3.3. GIVEN the copied catalog WHEN a developer runs `npm ci` and `npm run build` in `Sample/ECommerce/eventcatalog` THEN the build succeeds.

### Rules for every step

4. Existing clients keep using the old endpoints, so that the workshop keeps working during the port.
   4.1. GIVEN the existing tests in `Carts.Api.Tests`, `Carts.Tests`, `Orders.Api.Tests`, `Orders.Tests`, `Payments.Api.Tests`, `Payments.Tests`, `Shipments.Api.Tests` and `Shipments.Tests` WHEN they run after this change THEN they all pass without changes to their scenarios. (Protects existing behaviour.)
5. CI runs the ported tests, so that nothing red blocks the build while behaviour is missing.
   5.1. GIVEN all ported tests WHEN the CI-equivalent run executes them THEN none fails, AND every ported test that would fail against the stubs is skipped with a reason that starts with `Not implemented`.
   5.2. GIVEN a ported test that passes against the stubs WHEN the CI-equivalent run executes it THEN it runs and is not skipped.
   5.3. GIVEN the ported documentation tests that check the generated documents (groups 7, 9, 11, 12, 14, 15 and 17) WHEN they run THEN they run and pass, not skipped, except the ones criterion 17.5 and 17.6 name, and the port of the JVM test that checks the real error body of a cart endpoint (it calls a stub endpoint, so it is skipped as `Not implemented` until the endpoint is implemented, Q19).

### Comparison helper

6. A developer compares a generated document with its JVM copy, so that any shape drift fails a test.
   6.1. GIVEN the JVM `openapi-orders.json` AND a copy of it with the `trackingNumber` property removed from the `OrderStatus` response WHEN the comparison helper compares them THEN it fails and names the path `/customers/{customerId}/orders/{orderId}`, the operation and the field `trackingNumber`.
   6.2. GIVEN the JVM `asyncapi-payments.json` AND a copy of it without the `TimeOutPayment` message on `payments-internal` WHEN the comparison helper compares them THEN it fails and names the channel `payments-internal` and the message `TimeOutPayment`.

### Payments

7. A reader opens the payments module's documents, so that they see its channels and messages as in the JVM sample.
   7.1. GIVEN Payments.Api is running WHEN a reader requests `GET /asyncapi/payments.json` THEN `asyncapi` is `3.1.0`, AND the channels map to message titles as: `payments-requests` → AuthorizePayment, CapturePayment, CancelPayment; `payments-responses` → PaymentAuthorized, PaymentCaptured, PaymentFailed; `payments-internal` → ConfirmPaymentAuthorization, ConfirmPaymentCapture, FailPaymentCapture, TimeOutPayment, ExpirePaymentAuthorization.
   7.2. GIVEN the `payments` document WHEN a reader groups operations by channel and action THEN `payments-requests` is receive, `payments-responses` send and `payments-internal` receive, and no other channel has an operation.
   7.3. GIVEN the `payments` document WHEN a reader reads the `payments-requests` description THEN it is empty or missing.
   7.4. GIVEN the `payments` document WHEN a reader reads `x-eventcatalog-message-type` on messages THEN AuthorizePayment and ConfirmPaymentAuthorization are `command` and PaymentAuthorized is `event`.
   7.5. GIVEN the `payments` document WHEN a reader reads the server protocols THEN they are exactly `in-memory`, `kafka` and `amqp`.
   7.6. GIVEN the `payments` document WHEN a reader reads the binding names of every operation and every message THEN each is exactly `x-in-memory`.
   7.7. GIVEN the `payments` document WHEN a reader counts messages per operation THEN every operation has exactly one message.
   7.8. GIVEN the `payments` document WHEN a reader reads operation and message descriptions THEN no operation description is blank or `Auto-generated description`, AND no message description is blank.
   7.9. GIVEN the `payments` document WHEN a reader reads `info.description` THEN it is non-blank.
   7.10. GIVEN Payments.Api is running WHEN a reader requests `GET /openapi/payments.json` THEN the response is 404.
   7.11. GIVEN Payments.Api is running WHEN a reader requests `GET /swagger/v1/swagger.json` THEN the response is 404.
   7.12. GIVEN Payments.Api is running WHEN a person opens `/scalar/` THEN Scalar is served with status 200, AND the page lists `/asyncapi/payments.json` and no `/openapi/` document.
   7.13. GIVEN Payments.Api is running WHEN a person opens `/` THEN the response is 404: Swagger UI is no longer served.
   7.14. GIVEN `eventcatalog/specs/asyncapi-payments.json` AND Payments.Api's `/asyncapi/payments.json` WHEN both are normalized by the rules in Implementation Decisions THEN they are equal.
   7.15. GIVEN the JVM `payments/PaymentsDocumentationTests` from criterion 2.1 WHEN its tests are ported THEN `Payments.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass.
   7.16. Criteria 7.10, 7.11 and 7.13, and the document list in 7.12, have no JVM counterpart. They are extra tests in `Payments.Api.Tests`. Criterion 7.14 is a test in `ECommerce.Tests`, next to the comparison helper.
8. A developer of a later step finds the JVM payments scenarios in .NET, so that implementing payments means turning them on.
   8.1. GIVEN the JVM `PaymentsApiTests` (21 tests) WHEN they are ported THEN `Payments.Api.Tests` has 21 Ogooreck tests with the same scenarios.

### Shipments

9. A reader opens the shipments module's documents, so that they see its channels and messages as in the JVM sample.
   9.1. GIVEN Shipments.Api is running WHEN a reader requests `GET /asyncapi/shipments.json` THEN the channels map as: `shipments-requests` → ReserveStock, RequestFulfillment, ReleaseStock; `shipments-responses` → StockReserved, PackageWasSent, ShipmentFailed; `shipments-internal` → ConfirmPackageSent, RejectFulfillment, DeliverPackage.
   9.2. GIVEN the `shipments` document WHEN a reader groups operations by channel and action THEN `shipments-requests` is receive, `shipments-responses` send and `shipments-internal` receive, and no other channel has an operation.
   9.3. GIVEN the `shipments` document WHEN a reader reads the server protocols THEN they are exactly `in-memory`, `kafka` and `amqp`.
   9.4. GIVEN the `shipments` document WHEN a reader reads the binding names of every operation and every message THEN each is exactly `x-in-memory`.
   9.5. GIVEN the `shipments` document WHEN a reader counts messages per operation THEN every operation has exactly one message.
   9.6. GIVEN the `shipments` document WHEN a reader reads operation and message descriptions THEN no operation description is blank or `Auto-generated description`, AND no message description is blank.
   9.7. GIVEN the `shipments` document WHEN a reader reads `info.description` THEN it is non-blank.
   9.8. GIVEN Shipments.Api is running WHEN a reader requests `GET /openapi/shipments.json` THEN the response is 404.
   9.9. GIVEN Shipments.Api is running WHEN a reader requests `GET /swagger/v1/swagger.json` THEN the response is 404.
   9.10. GIVEN Shipments.Api is running WHEN a person opens `/scalar/` THEN Scalar is served with status 200, AND the page lists `/asyncapi/shipments.json` and no `/openapi/` document.
   9.11. GIVEN Shipments.Api is running WHEN a person opens `/` THEN the response is 404: Swagger UI is no longer served.
   9.12. GIVEN `eventcatalog/specs/asyncapi-shipments.json` AND Shipments.Api's `/asyncapi/shipments.json` WHEN both are normalized by the rules in Implementation Decisions THEN they are equal.
   9.13. GIVEN the JVM `shipments/ShipmentsDocumentationTests` from criterion 2.1 WHEN its tests are ported THEN `Shipments.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass.
   9.14. Criteria 9.8, 9.9 and 9.11, and the document list in 9.10, have no JVM counterpart. They are extra tests in `Shipments.Api.Tests`. Criterion 9.12 is a test in `ECommerce.Tests`.
10. A developer of a later step finds the JVM shipments scenarios in .NET, so that implementing shipments means turning them on.
    10.1. GIVEN the JVM `ShipmentsApiTests` (16 tests) WHEN they are ported THEN `Shipments.Api.Tests` has 16 Ogooreck tests with the same scenarios.

### Shopping carts

11. A reader opens the shopping-cart OpenAPI document, so that they see the cart endpoints as in the fixed JVM document.
    11.1. GIVEN Carts.Api is running WHEN a reader requests `GET /openapi/shopping_carts.json` THEN the response is 200, AND its `openapi` starts with `3.1`, AND it has exactly the paths `/customers/{customerId}/shopping-carts/current`, `/customers/{customerId}/shopping-carts/current/product-items` and `/customers/{customerId}/shopping-carts/current/checkout`.
    11.2. GIVEN Carts.Api is running WHEN a reader requests `GET /swagger/v1/swagger.json` THEN the response is 404.
    11.3. GIVEN the `shopping_carts` document WHEN a reader reads its info and operation ids THEN `info.title` is `E-Commerce`, `info.version` is `1.0.0`, AND the operation ids are `Cart` (GET current), `AddProductItemToShoppingCart` (POST product-items), `RemoveProductItemFromShoppingCart` (DELETE product-items) and `CheckOutShoppingCart` (POST checkout).
    11.4. GIVEN the `shopping_carts` document WHEN a reader reads `POST .../checkout` THEN it has response 202 and no response 200.
    11.5. GIVEN the `shopping_carts` document WHEN a reader reads `x-eventcatalog-message-type` THEN it is `query` on GET current and `command` on POST product-items, DELETE product-items and POST checkout.
    11.6. GIVEN the `shopping_carts` document WHEN a reader reads its tags THEN the first tag is `Shopping carts` with description `The customer's current shopping cart and its checkout`, AND every operation has the tag `Shopping carts`.
    11.7. GIVEN the `shopping_carts` document WHEN a reader reads GET current THEN response 200 has header `ETag` and content, AND response 304 exists.
    11.8. GIVEN the `shopping_carts` document WHEN a reader reads POST and DELETE product-items THEN each response 200 has header `ETag`, AND DELETE has responses 412 and 428.
    11.9. GIVEN the `shopping_carts` document WHEN a reader reads POST checkout THEN response 202 has header `Location`, response 409 has header `ETag`, AND responses 412 and 428 exist.
    11.10. GIVEN the `shopping_carts` document WHEN a reader reads every parameter named `If-Match` THEN each is `required: true`.
    11.11. GIVEN the `shopping_carts` document WHEN a reader reads every 4xx and 5xx response that the JVM reference document lists THEN it has content of media type `application/problem+json` with a schema that has the properties `type`, `title`, `status`, `detail` and `instance`.
    11.12. GIVEN Carts.Api is running WHEN a person opens `/scalar/` THEN Scalar is served with status 200, AND the page lists `/openapi/shopping_carts.json`.
    11.13. GIVEN Carts.Api is running WHEN a person opens `/` THEN the response is 404: Swagger UI is no longer served.
    11.14. GIVEN `eventcatalog/specs/openapi-shopping_carts.json` AND Carts.Api's `/openapi/shopping_carts.json` WHEN both are normalized by the rules in Implementation Decisions THEN they are equal.
    11.15. GIVEN the JVM `shoppingcarts/ShoppingCartsDocumentationTests` from criterion 2.1 WHEN its tests that read the OpenAPI document are ported THEN `Carts.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass.
    11.16. Criteria 11.2 and 11.13, and the document list in 11.12, have no JVM counterpart. They are extra tests in `Carts.Api.Tests`. Criterion 11.14 is a test in `ECommerce.Tests`.
12. A reader opens the shopping-cart AsyncAPI document, so that they see its external events as in the JVM sample.
    12.1. GIVEN Carts.Api is running WHEN a reader requests `GET /asyncapi/shopping_carts.json` THEN the only channel is `shopping_carts-external` → ShoppingCartCheckedOut.
    12.2. GIVEN the `shopping_carts` document WHEN a reader groups operations by channel and action THEN `shopping_carts-external` is send, and no other channel has an operation.
    12.3. GIVEN the `shopping_carts` document WHEN a reader reads ShoppingCartCheckedOut THEN its `x-eventcatalog-message-type` is `event`.
    12.4. GIVEN the `shopping_carts` document WHEN a reader reads the server protocols THEN they are exactly `in-memory`, `kafka` and `amqp`.
    12.5. GIVEN the `shopping_carts` document WHEN a reader reads the binding names of every operation and every message THEN each is exactly `x-in-memory`.
    12.6. GIVEN the `shopping_carts` document WHEN a reader counts messages per operation THEN every operation has exactly one message.
    12.7. GIVEN the `shopping_carts` document WHEN a reader reads operation and message descriptions THEN no operation description is blank or `Auto-generated description`, AND no message description is blank.
    12.8. GIVEN the `shopping_carts` document WHEN a reader reads `info.description` THEN it is non-blank.
    12.9. GIVEN Carts.Api is running WHEN a person opens `/scalar/` THEN the page lists both `/openapi/shopping_carts.json` and `/asyncapi/shopping_carts.json`.
    12.10. GIVEN `eventcatalog/specs/asyncapi-shopping_carts.json` AND Carts.Api's `/asyncapi/shopping_carts.json` WHEN both are normalized by the rules in Implementation Decisions THEN they are equal.
    12.11. GIVEN the JVM `shoppingcarts/ShoppingCartsDocumentationTests` from criterion 2.1 WHEN its tests that read the AsyncAPI document are ported THEN `Carts.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass.
    12.12. The document list in 12.9 has no JVM counterpart. It is an extra test in `Carts.Api.Tests`. Criterion 12.10 is a test in `ECommerce.Tests`.
13. A developer of a later step finds the JVM shopping-cart scenarios in .NET, so that implementing shopping carts means turning them on.
    13.1. GIVEN the JVM `ShoppingCartsApiTests` (39 tests) WHEN they are ported THEN `Carts.Api.Tests` has 39 Ogooreck tests with the same scenarios.

### Orders

14. A reader opens the orders OpenAPI document, so that they see the order endpoints as in the fixed JVM document.
    14.1. GIVEN Orders.Api is running WHEN a reader requests `GET /openapi/orders.json` THEN the response is 200, AND it has exactly the paths `/customers/{customerId}/orders`, `/customers/{customerId}/orders/{orderId}`, `/customers/{customerId}/orders/{orderId}/cancel`, `/customers/{customerId}/orders/{orderId}/retry-payment` and `/customers/{customerId}/orders/{orderId}/payments/{paymentId}/checkout-session`.
    14.2. GIVEN Orders.Api is running WHEN a reader requests `GET /swagger/v1/swagger.json` THEN the response is 404.
    14.3. GIVEN the `orders` document WHEN a reader reads its operation ids THEN they are `CustomerOrders`, `OrderStatus`, `CancelOrder`, `RetryOrderPayment` and `CreateCheckoutSession` on the matching paths.
    14.4. GIVEN the `orders` document WHEN a reader reads `POST .../cancel` and `POST .../retry-payment` THEN each has response 202 and no response 200.
    14.5. GIVEN the `orders` document WHEN a reader reads `x-eventcatalog-message-type` THEN it is `query` on both GET operations and `command` on cancel, retry-payment and checkout-session.
    14.6. GIVEN the `orders` document WHEN a reader reads its tags THEN the first tag is `Orders` with description `The customer's orders: their status, canceling, paying again and the checkout page of a payment`, AND every operation has the tag `Orders`.
    14.7. GIVEN the `orders` document WHEN a reader reads GET `/customers/{customerId}/orders/{orderId}` THEN response 200 has header `ETag` and content, responses 304 and 404 exist, AND response 503 has header `Retry-After`.
    14.8. GIVEN the `orders` document WHEN a reader reads every parameter named `If-Match` THEN each is `required: true` (The JVM orders document has none today, so this holds while none is added.)
    14.9. GIVEN the `orders` document WHEN a reader reads every 4xx and 5xx response that the JVM reference document lists THEN it has content of media type `application/problem+json` with a schema that has the properties `type`, `title`, `status`, `detail` and `instance`.
    14.10. GIVEN Orders.Api is running WHEN a person opens `/scalar/` THEN Scalar is served with status 200, AND the page lists `/openapi/orders.json`.
    14.11. GIVEN Orders.Api is running WHEN a person opens `/` THEN the response is 404: Swagger UI is no longer served.
    14.12. GIVEN `eventcatalog/specs/openapi-orders.json` AND Orders.Api's `/openapi/orders.json` WHEN both are normalized by the rules in Implementation Decisions THEN they are equal.
    14.13. GIVEN the JVM `orders/OrdersDocumentationTests` from criterion 2.1 WHEN its tests that read the OpenAPI document are ported THEN `Orders.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass.
    14.14. Criteria 14.2 and 14.11, and the document list in 14.10, have no JVM counterpart. They are extra tests in `Orders.Api.Tests`. Criterion 14.12 is a test in `ECommerce.Tests`.
15. A reader opens the orders AsyncAPI document, so that they see its own queues and what it sends to the other modules.
    15.1. GIVEN Orders.Api is running WHEN a reader requests `GET /asyncapi/orders.json` THEN the channels map as: `orders-internal` → PlaceOrder, RecordOrderPaymentAuthorization, RecordOrderStockReservation, RecordOrderPackageSent, RecordOrderPaymentCapture, RecordOrderPaymentFailure, RecordOrderShipmentFailure, CloseUnpaidOrder; `orders-shopping_carts-external` → ShoppingCartCheckedOut; `orders-payments-responses` → PaymentAuthorized, PaymentCaptured, PaymentFailed; `orders-shipments-responses` → StockReserved, PackageWasSent, ShipmentFailed; `payments-requests` → AuthorizePayment, CapturePayment, CancelPayment; `shipments-requests` → ReserveStock, RequestFulfillment, ReleaseStock.
    15.2. GIVEN the `orders` document WHEN a reader groups operations by channel and action THEN `orders-internal` is send and receive, `orders-shopping_carts-external`, `orders-payments-responses` and `orders-shipments-responses` are receive, and `payments-requests` and `shipments-requests` are send, and no other channel has an operation.
    15.3. GIVEN the `orders` document WHEN a reader reads channel descriptions THEN `orders-payments-responses` is ``Bound to `payments-responses` with `ecommerce.order.*`.``, `orders-shipments-responses` is ``Bound to `shipments-responses` with `ecommerce.order.*`.``, `orders-shopping_carts-external` is ``Bound to `shopping_carts-external` with `#`.``, AND `orders-internal` has an empty or missing description.
    15.4. GIVEN the `orders` document WHEN a reader reads operation ids THEN they include `orders-shopping_carts-external_receive_onShoppingCartCheckedOut`, `orders-internal_send_onShoppingCartCheckedOut`, `payments-requests_send_onOrderPlaced`, `shipments-requests_send_onOrderPlaced`, `orders-payments-responses_receive_onPaymentAuthorized` and `payments-requests_send_onOrderCanceled`.
    15.5. GIVEN the `orders` document WHEN a reader reads the server protocols THEN they are exactly `in-memory`, `kafka` and `amqp`.
    15.6. GIVEN the `orders` document WHEN a reader reads the binding names of every operation and every message THEN each is exactly `x-in-memory`.
    15.7. GIVEN the `orders` document WHEN a reader counts messages per operation THEN every operation has exactly one message.
    15.8. GIVEN the `orders` document WHEN a reader reads operation and message descriptions THEN no operation description is blank or `Auto-generated description`, AND no message description is blank.
    15.9. GIVEN the `orders` document WHEN a reader reads `info.description` THEN it is non-blank.
    15.10. GIVEN Orders.Api is running WHEN a person opens `/scalar/` THEN the page lists both `/openapi/orders.json` and `/asyncapi/orders.json`.
    15.11. GIVEN `eventcatalog/specs/asyncapi-orders.json` AND Orders.Api's `/asyncapi/orders.json` WHEN both are normalized by the rules in Implementation Decisions THEN they are equal.
    15.12. GIVEN the JVM `orders/OrdersDocumentationTests` from criterion 2.1 WHEN its tests that read the AsyncAPI document are ported THEN `Orders.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass.
    15.13. The document list in 15.10 has no JVM counterpart. It is an extra test in `Orders.Api.Tests`. Criterion 15.11 is a test in `ECommerce.Tests`.
16. A developer of a later step finds the JVM order scenarios in .NET, so that implementing orders means turning them on.
    16.1. GIVEN the JVM `OrdersApiTests` (46 tests) WHEN they are ported THEN `Orders.Api.Tests` has 46 Ogooreck tests with the same scenarios.

### Whole app

17. A reader checks what spans the modules, so that the app-level JVM documentation tests exist in .NET too.
    17.1. GIVEN the JVM `ECommerceDocumentationTests` after criterion 2.3 WHEN its tests are ported THEN `ECommerce.Tests` has one test per JVM test with the same scenario, using each module's API.
    17.2. GIVEN the four documents WHEN a reader reads `info.description` THEN each is non-blank AND the four are different.
    17.3. GIVEN the copied EventCatalog pages and Orders.Api's documents WHEN a reader asks the JVM `AnsweringFromTheDocsOnly` questions THEN the orders service page says it receives `PaymentFailed`, the shipments service page names the `shipments` team as owner, the payments ubiquitous language has `Capture`, the `orders-payments-responses` channel is ``Bound to `payments-responses` with `ecommerce.order.*`.``, AND the orders OpenAPI document has response 202 on `POST .../cancel`.
    17.4. GIVEN each of the four APIs is running WHEN a person opens `/scalar/` THEN it answers 200; this is the .NET form of the JVM tests that the AsyncAPI UI and Swagger UI are served.
    17.5. GIVEN the JVM tests of publishing from the AsyncAPI UI WHEN they are ported THEN they are skipped by criterion 5.1, because publishing from the UI is out of scope.
    17.6. GIVEN the JVM test of the combined `/v3/api-docs` document WHEN it is ported THEN it is skipped by criterion 5.1, because .NET serves one document per API and no combined one.

### Purchase

18. A developer of a later step finds the JVM purchase scenarios in .NET, so that the whole purchase can be turned on once the modules work.
    18.1. GIVEN the JVM abstract `PurchaseTests` (28 tests) WHEN they are ported THEN `ECommerce.Tests` has 28 Ogooreck tests with the same scenarios, ported once and not once per bus.

### Shopping carts behaviour (Q24)

19. A customer uses the current shopping cart through the API, so that the cart works as in the JVM sample.
    19.1. GIVEN the ported `ShoppingCartsApiTests` in `Carts.Api.Tests` (`AddingProductItem`, `RemovingProductItem`, `CheckingOut`, `GettingCart` and `ReceivingMessages`) WHEN they run THEN they run and pass, not skipped.
    19.2. GIVEN the JVM tests of the shopping carts module `ShoppingCartTests`, `ProductItemTests`, `ProductItemsTests`, `RandomProductPriceCalculatorTests`, `CartsTests`, `CustomerShoppingCartsTests`, `ShoppingCartSummariesTests` and `ShoppingCartExternalEventForwarderTests` WHEN they are ported THEN `Carts.Tests` or `Carts.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass. `ShoppingCartFacadeTests` is deleted in the JVM and not ported (Q26).
    19.7. GIVEN the JVM `core/commands/CommandHandlerTests` WHEN the tests of what the copied `Core.Marten` `CommandHandler` does are ported THEN `Marten.Integration.Tests/Commands/CommandHandlerTests` has one test per JVM test with the same scenario, the competing writer being a Marten session listener, AND they run and pass. The JVM tests of spans, metrics and continuing a trace are not ported, because the .NET handler has none of them (Q26).
    19.3. GIVEN the JVM `ShoppingCartsDocumentationTests.theRealErrorBodyMatchesTheDocumentedOne` WHEN its .NET port runs THEN it runs and passes, not skipped.
    19.4. GIVEN the old cart model (the `api/Carts` endpoints, the `ShoppingCart` aggregate with Open, Confirm and Cancel, its projections, `CartFinalized`) WHEN this group is done THEN it and its tests are deleted.
    19.5. GIVEN the six document comparison tests in `ECommerce.Tests` WHEN they run after this group THEN they still pass.
    19.6. GIVEN a customer checked out a cart WHEN Orders reads `ShoppingCartCheckedOut` from the `shopping_carts-external` Kafka topic THEN the existing order saga starts an order, as it did from `CartFinalized` (Q25).

20. A customer shops through the HTML pages, so that the pages work as in the JVM sample.
    20.1. GIVEN the ported `CartPages` tests in `Carts.Api.Tests` WHEN they run THEN they run and pass, not skipped.
    20.2. GIVEN the JVM templates `shoppingcarts/products.html`, `shoppingcarts/cart.html` and the shared `shop/fragments.html` WHEN they are ported THEN Carts.Api renders them as Razor pages with the same content, forms and links, AND a page that uses htmx in the JVM uses Htmx.Net.
    20.3. GIVEN the JVM `ShopPages` (login, logout and the layout data: customer name, Grafana and EventCatalog URLs from config) and its `ShopPagesTests` (12 tests) WHEN they are ported THEN Carts.Api serves them, the header keeps every JVM link, AND the 12 tests run and pass (Q25).

### Kafka as in the JVM (Q26)

21. A developer runs the sample against a broker set up as in the JVM, so that messages go only to declared topics and keep their order per entity.
    21.1. GIVEN the root Compose Kafka and `KafkaContainerFixture` WHEN they start THEN the broker does not create topics automatically (`KAFKA_AUTO_CREATE_TOPICS_ENABLE=false`), as in the JVM Compose file and test databases.
    21.2. GIVEN an app that uses `Core.Kafka` WHEN it starts THEN it declares the topics it produces to and consumes from, AND the ported JVM `KafkaMessageBusTests.brokerDoesNotCreateATopicThatAProducerSendsToWithoutDeclaringIt` and `publishToAnUndeclaredChannelFailsAndCreatesNoTopic` run and pass.
    21.3. GIVEN a message published through `Core.Kafka` WHEN it is sent THEN its key is the entity id the JVM routes by (the cart id for `ShoppingCartCheckedOut`) and its type travels in a header, as in the JVM `KafkaMessageBus`, AND the consumer reads the type from that header.
    21.4. GIVEN the module API tests WHEN they run THEN only they replace the Kafka producer and consumer; the cross-module tests in `ECommerce.Tests` use real Kafka on both sides.

### Shipments call (Q26)

22. When Shipments is implemented, Orders sends a package as in the JVM.
    22.1. GIVEN an order whose payment is recorded WHEN the saga sends `SendPackage` THEN the request reaches the Shipments route that exists, Shipments runs in the Aspire AppHost, AND a test covers the call.

Groups 23 to 33 port the JVM messaging and the modules that depend on it (open-decisions Q1 to Q14). Once they are done, 21.2 and 21.3 are delivered through the bus (groups 25 and 26) instead of through `KafkaProducer` alone, and 22.1 is delivered by Orders sending `RequestFulfillment` to Shipments through the bus (group 31).

### One envelope for commands and events (open-decisions Q6, Q10)

23. A developer reads one envelope type for every message, so that commands and events, from the bus or from the event store, carry the same metadata as in the JVM.
    23.1. GIVEN Core's envelope WHEN a developer reads it THEN the types are `MessageEnvelope<T>`, `IMessageEnvelope` and `MessageMetadata`, the envelope's payload is `Message`, AND the metadata's id is `MessageId`.
    23.2. GIVEN a message published through the bus WHEN a handler receives it THEN its metadata has the message id, the correlation id, the causation id, the customer id when the message belongs to a customer, the trace context, AND where the message came from: a stream (stream id, stream position, log position, appended at), a queue, a channel, or unrouted, as the JVM `MessageMetadata` and `MessageSource`. The JVM transaction id is not ported: it orders the checkpoints of the JVM PostgreSQL event store, which is Marten's job here. GIVEN a message read from Kafka WHEN a handler receives it THEN its source is not a queue or a channel: the message value carries no source, as nothing reads a broker source, AND the URN in the message and the key taken from it say where it came from (25.9) (Oskar: "What is the value of sending the source?", "we have urn, right?").
    23.3. GIVEN a message published while another message is handled WHEN the handler is retried after a failure and publishes again THEN the republished message has the same message id, derived from the handled message id, the message type and its position in the published list, as in the JVM `MessageContext`.
    23.4. GIVEN a request that carries a customer WHEN it causes messages, and those cause more messages THEN every message of the flow carries that customer id (the four customer-id tests of `PurchaseTests`).
    23.5. GIVEN the workshops and the EventsVersioning sample WHEN this group is done THEN their own envelope and metadata types are unchanged.

### One bus, three transports (open-decisions Q6, Q7, Q9, the transports answer to Q8)

24. A developer picks the transport of an app in configuration, so that the same code runs on the in-memory bus, Kafka or RabbitMQ, as in the JVM.
    24.1. GIVEN an app WHEN it starts THEN it registers one bus that implements `IMessageBus`, `IEventBus` and `ICommandBus`, AND the transport is in-memory, Kafka or RabbitMQ as its `Messaging:Bus` setting says, `kafka` when the setting is missing. Core reads the setting and picks among the transports the app registered: the in-memory transport from `Core`, Kafka and RabbitMQ registered by `Core.Kafka` and `Core.RabbitMQ`; an unknown value fails the start naming it and the allowed values, AND a known value whose transport the app did not register fails the start naming it (Oskar, on the bus switch: "The code should be that there's a core tha tboth messaging rely on and it does the switch, why would we have umbrella on top?!").
    24.2. GIVEN the in-memory bus WHEN a message is published or a command is sent THEN the handlers run inside the call, AND a failing handler's exception reaches the caller without a retry, as the JVM `InMemoryMessageBus`; the retry happens where the message is consumed: in the Kafka and RabbitMQ consumers (26.5) and in the store subscriptions, which retry a failing event as the JVM event store subscriptions do (`eventstore.subscriptions.retry.initial-interval=1s`, `eventstore.subscriptions.failed-after-attempts=3`) (plan r13 review, Steps-5). After the 3rd failed attempt, an event that fails for good (unreadable, or a database error that a retry cannot fix) goes to Marten's dead letters and the subscription goes on with the next event; on any other error the subscription keeps retrying the event, with the delay growing up to a cap, until the handler succeeds or the app stops, as the JVM `SubscriptionProgress.failed`; the retry uses Polly (open-decisions Q17).
    24.3. GIVEN the Kafka or RabbitMQ bus WHEN a message is published or a command is sent THEN the call returns once the broker has accepted it, AND the handler runs later in the consumer of the queue the message reaches.
    24.4. GIVEN `IMessageBus.Publish` on Kafka or RabbitMQ with a list of messages WHEN one of them has no route THEN none of them is sent, as the JVM Kafka and RabbitMQ buses route the whole list first; the in-memory bus routes and handles each message before the next, as the JVM `InMemoryMessageBus`.
    24.5. GIVEN an app on the in-memory bus WHEN it publishes THEN messages reach only handlers of the same app; `ECommerce.Tests` does not use the in-memory bus (plan r13 review).
    24.6. GIVEN the JVM core messaging tests (`MessageBusTests`, `BrokerMessageBusTests`, `MessageRouterTests`, `MessageFailureStrategyTests`, `InMemoryMessageBusTests`, `InMemoryMessageBusValuesTests`, `KafkaMessageBusTests`, `KafkaMessageBusFailureTests`, `RoutingAttemptsTests`, `RabbitMQMessageBusTests`, `RabbitMQMessageBusFailureTests`, `RabbitMQMessageBusRestartTests`, `MessageTypeMapperTests`, `MessageSerializerTests`, `MessageProcessorTests` (one span per handler that handles a message, none for a handler that does not, an error on the span of a failing handler), and the fault tests `MessageFaultsTests`, `InMemoryMessageFaultsTests`, `BrokerMessageFaultsTests`, `KafkaMessageFaultsTests`, `RabbitMQMessageFaultsTests`) WHEN they are ported THEN the Core test projects have one test per JVM test with the same scenario, against the .NET class each one tests, AND they run and pass. Tests of `whenCaughtUp`, `use` (middleware) and `subscribe` returning the bus are not ported, because the .NET bus has none of them (open-decisions Q8, Q13); thread-interrupt tests become cancelled-token tests.
    24.7. GIVEN a sample whose messages never leave its process (Tickets, SmartHome, KurrentDB ECommerce, KurrentDB Simple ECommerce, MarketBasketAnalytics, HotelManagement) WHEN it starts with its own configuration THEN it runs on the in-memory bus and needs no broker, AND it may opt out of routes with `Messaging:InMemory:Routes=none`: the bus then delivers each message to the handlers subscribed to its type, as today's `EventBus`, and handlers are subscribed without a queue. Without that setting a message with no route fails as in 25.3. Kafka and RabbitMQ always need routes. The JVM has no such mode (plan r13 review: "then do it").

### Declarations and routing (open-decisions Q2, Q3, Q9)

25. A module declares what it publishes and reads, so that messages go only where they are declared, as in the JVM.
    25.1. GIVEN a module WHEN it is registered THEN it declares its channels, its routes (for each message type: the channel and the key) and its type names, as the JVM `MessageChannel`, `MessageRoutes` and `MessageMapping`, AND what it reads in its transport's own terms: on RabbitMQ and the in-memory bus, queues bound to a channel with a routing pattern, as the JVM `MessageQueue`; on Kafka, which has no queues, consumer groups subscribed to topics (Oskar, on Kafka queues: "Kafka doesn't have queue concept and we shouldn't do it like that", "we shouldn't flat understanding of transports", "ok, let's start with first, we'll need to also adjust JVM").
    25.2. GIVEN an app on Kafka WHEN it starts THEN before the app takes requests every channel it declares exists as a topic, AND each of its consumer groups has a dead-letter topic `<group>-dlt`, all with 3 partitions and 1 replica. A consumer group reads its topic directly; no topic is created per reader and no consumer copies records between topics. The JVM `KafkaMessageBus`, which today gives a queue with a narrower pattern than `#` its own topic filled by a routing consumer, changes the same way (Oskar, on Kafka queues: "Kafka doesn't have queue concept and we shouldn't do it like that", "we shouldn't flat understanding of transports", "ok, let's start with first, we'll need to also adjust JVM").
    25.3. GIVEN a message type with no route WHEN it is published THEN publishing fails with "No route for message type ...".
    25.4. GIVEN a message routed to a channel that the app declares neither as its own nor as another module's channel it publishes to WHEN it is published THEN publishing fails with "Channel '...' of message type ... is not declared", AND no topic or exchange is created. GIVEN an app that declares another module's channel it publishes to, such as Orders' `payments-requests` WHEN it starts on Kafka or RabbitMQ THEN before the app takes requests the bus checks that the topic or exchange exists, AND fails the start naming the channel when it does not; it never creates it. An app never creates another module's channel (plan r13 review, Spec-1) (Oskar, on checking another module's channel at start: "seems fair but jvm also would need to adopt it eventually?").
    25.5. GIVEN the root Compose Kafka and `KafkaContainerFixture` WHEN they start THEN the broker creates no topic by itself (21.1). GIVEN a RabbitMQ service in the root Compose file, in the `rabbitmq` and `ci` profiles as in the JVM Compose file, and a RabbitMQ fixture in `Core.Testing` that reuses it or starts a Testcontainer, as the Kafka fixture does WHEN the purchase tests and the RabbitMQ bus tests run THEN they use it.
    25.6. GIVEN a queue on RabbitMQ or the in-memory bus bound with the pattern `#` WHEN a message reaches its channel THEN the queue gets it; GIVEN a narrower pattern such as `ecommerce.order.*` WHEN a message reaches the channel THEN the queue gets it only when the key matches (`*` one word, `#` any number), as the JVM `RoutingPattern`. On Kafka a consumer group gets every record of its topic (25.9).
    25.7. GIVEN the samples that used `IExternalEvent`, `EventBusDecoratorWithExternalProducer`, `IExternalEventProducer` or `KafkaConsumer` WHEN this group is done THEN they declare routes instead, AND those four types are deleted.
    25.8. GIVEN an app on RabbitMQ WHEN it starts THEN each declared channel exists as a durable topic exchange and each queue as a durable quorum queue bound to its channel's exchange with its routing pattern, before the app takes requests, AND each queue has a dead-letter exchange `<queue>-dlx` routing to a quorum queue `<queue>-dlq`, as the JVM `RabbitMQMessageBus`.
    25.9. GIVEN Orders' consumer group `orders-payments-responses` on Kafka, subscribed to the `payments-responses` topic WHEN a payment reply arrives THEN Orders acts on it only when its key, taken from the reference URN, is an order's (`ecommerce.order.*`), AND skips the others, as the article's requester checks the source of a reply; the same holds for `orders-shipments-responses` on `shipments-responses` (Oskar, on Kafka queues: "Kafka doesn't have queue concept and we shouldn't do it like that", "we shouldn't flat understanding of transports", "ok, let's start with first, we'll need to also adjust JVM").

### Kafka and RabbitMQ records (open-decisions Q11, Q26)

26. A consumer reads messages from Kafka or RabbitMQ in order per entity and by a name it trusts, so that it never deserializes a type it did not declare.
    26.1. GIVEN a routed message WHEN it is sent to Kafka THEN its key is the route's key, AND messages with the same key keep their order.
    26.2. GIVEN a message WHEN it is sent THEN its type name travels in the `__TypeId__` header and its message id in the `messageId` header, as the JVM `KafkaMessageBus`.
    26.3. GIVEN a type name WHEN it is written THEN it is the message class's full name, unless the module registered an explicit name for it.
    26.4. GIVEN a received message WHEN its type name is read THEN it resolves only to a type the reading app registered by name or whose namespace the app trusts, AND otherwise the message is unreadable. An app that reads another app's message registers the name the writing app writes for its own copy, for every message between the apps; for example, Orders reads the shopping carts checkout into its own `ShoppingCartCheckedOut` by registering the name the shopping carts app writes (plan r13 review: "fine for now").
    26.5. GIVEN a handler on Kafka or RabbitMQ that keeps failing WHEN the message is handled THEN it is retried twice, first after 1 second and then after 2 seconds, each with up to half a second of jitter, AND then it goes to the queue's or consumer group's dead-letter destination; an unreadable message goes there at once, as the JVM `MessageFailureStrategy.retryUnlessUnreadable` with `RetryBackOff.exponential` and `messaging.retry.initial-interval=1s`.
    26.6. GIVEN four apps in one test process WHEN each registers its type names THEN each app has its own type mapper, AND one app's names do not change another's.
    26.7. Removed: Kafka has no routing consumers (25.2).

### Handlers (open-decisions Q6, Q7, Q15)

27. A developer writes handlers as today, so that moving to the bus does not change how handlers look.
    27.1. GIVEN a handler subscribed per queue and message type, as the JVM `subscribe(queue, type, handler)`, through an `IServiceCollection` extension that returns the collection, for example `services.Subscribe<PaymentAuthorized, OrderSaga>("orders-payments-responses")` WHEN a message is read from a queue THEN the bus calls the handlers subscribed to its type on that queue, AND skips a message whose type has none there, as `MessageBusTests.messageWithNoSubscriberInTheQueueIsSkippedAndTheNextOneIsHandled`.
    27.2. GIVEN `ICommandBus.Send` WHEN the command has no route THEN it fails as in 25.3; `ICommandBus.TrySend` is deleted.
    27.3. GIVEN the e-commerce HTTP endpoints WHEN they change state THEN they call their module's code directly, as the JVM controllers call their facades; the code that publishes through the bus is what publishes in the JVM: the order saga, the external event forwarders, the timeout and expiry workers, the payments capture gateway client and the sandboxes.

### Dropping the async command bus (open-decisions Q12)

28. A developer finds one way to send a command, so that commands for later go through the bus.
    28.1. GIVEN `IAsyncCommandBus`, its Marten and KurrentDB implementations, `CommandForwarder`, the `useExternalBus` flag, and `IExternalCommandBus` with `ExternalCommandBus` and `DummyExternalCommandBus` WHEN this group is done THEN they and their tests are deleted; nothing uses them once 32.5 deletes the old Orders handlers.
    28.2. GIVEN HotelManagement's group checkout saga and its choreography domain service WHEN they send commands THEN they use `ICommandBus`, AND `GroupCheckoutSagaTests` checks the sent commands through the in-memory bus instead of a hand-written stub.

### Other samples (open-decisions Q5, Q9)

29. A reader of any sample that uses Core's buses finds the same bus as in e-commerce, so that the repo has one way to send messages.
    29.1. GIVEN MeetingsManagement, Tickets, SmartHome, KurrentDB ECommerce, KurrentDB Simple ECommerce, MarketBasketAnalytics and HotelManagement WHEN this group is done THEN they use the bus, the single-process ones with routes opted out (24.7), AND their existing tests pass unchanged, except the HotelManagement test changed by 28.2. KurrentDB Simple ECommerce and MarketBasketAnalytics are in the list because their KurrentDB subscriptions publish through `IEventBus`.
    29.2. GIVEN MeetingsManagement, whose two apps exchange events through Kafka WHEN this group is done THEN the events go through the Kafka bus with routes, its controllers call their command handlers directly, as the e-commerce endpoints do (27.3), so a response still follows the handling, AND its tests pass.
    29.3. GIVEN EventPipelines (its own `EventBus` is what it teaches), Helpdesk and Helpdesk.Wolverine (their own Kafka producer, or Wolverine) and the workshops WHEN this group is done THEN they are unchanged.
    29.4. GIVEN a sample's README WHEN it shows code that changed THEN its example is updated.
    29.5. GIVEN `Core.Scheduling` and `Core.Testing`, which publish through or listen to `IEventBus` today WHEN this group is done THEN they use the bus through `IEventBus`, AND the samples' tests that use them pass. GIVEN the Marten and KurrentDB store subscriptions, which publish saved events through `IEventBus` today WHEN this group is done THEN they call their handlers directly, as the JVM event store subscriptions do: `MartenEventPublisher` calls the event handlers registered for the event, `MartenExternalProjection` and `ElasticSearchProjection` become batch handlers that the KurrentDB subscription calls, as `EntityFrameworkProjection` already is, and `EventBusBatchHandler` is deleted, AND the samples' tests that use them pass (plan r13 review, Spec-2 and Spec-6).
    29.6. GIVEN a store subscription WHEN it hands a batch of saved events to its processors THEN each processor gets, as one batch, the messages of the types it says it handles, as the JVM `MessageProcessor.canHandle`: a projection loads the views of the whole batch at once and saves them, as `EntityFrameworkProjection` does today, and a reactor, a forwarder or a plain processor handles the messages one by one, AND each processor has its kind, `projection`, `reactor`, `forwarder` or `processor`, as in the JVM, AND `IEventBatchHandler` is replaced by the processor, named after messages, not events (Oskar: "I don't want to drop batching", "IEventBatchHandler - shouldn't it be message not event?").
    29.7. GIVEN a processor handling a batch WHEN it is traced THEN it follows Emmett: the batch has one span, named with the kind's verb as in the JVM (`project`, `react`, `forward`, `process`) and the processor's name, that links to the trace context of each message in the batch, AND each message handled one by one gets its own span, a child of the message's own trace context as today, with the message's correlation id and the message id as causation, so what its handler publishes follows the message's flow, AND a projection that handles the whole batch at once applies each message in a span of its own, a child of that message's trace context, as Emmett's `propagate` mode does for message spans, that links to the batch span and to the span that fetched the batch, such as the subscription's poll, when there is one, so each message's trace still shows the projection applying it (Oskar: "Follow emmett", "Still message should follow the same propagation context", "don't get wild, and do just what's needed here", "creat child spans here with propagation per single message apply", "link should be to batch and poll or whatever").

### Payments (later-milestone items brought in, open-decisions Q8)

30. The payments module works as in the JVM, so that payment scenarios run.
    30.1. GIVEN the ported `PaymentsApiTests` in `Payments.Api.Tests` WHEN they run THEN they run and pass, not skipped.
    30.2. GIVEN the JVM payments tests `PaymentTests`, `PaymentContractTests`, `AuthorizedPaymentsTests`, `PendingPaymentsTests`, `PaymentExternalEventForwarderTests`, `PaymentSummariesTests`, `SandboxPaymentGatewayTests`, `SandboxPaymentsPageTests` and `SandboxCheckoutInBrowserTests`, with the sandbox pages they test, WHEN they are ported THEN `Payments.Tests` or `Payments.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass.
    30.3. GIVEN a pending payment WHEN Payments.Api gets `POST /payments/{paymentId}/checkout-session` with `{ referenceId, successUrl, cancelUrl }` THEN it reuses an open session or opens a new one, AND answers 200 with `{ url, expiresAt }`; it answers 404 when the payment does not exist or has another reference, 409 when it is not pending, and 502 when the gateway call fails, as the JVM `PaymentFacade.createCheckoutSession` and `ApiExceptionHandler`. The endpoint is listed in Payments' OpenAPI document `payments`, and the JVM gets the same endpoint (open-decisions Q16).
    30.4. GIVEN the old payments code and endpoints WHEN this group is done THEN they and their tests are deleted.

### Shipments (later-milestone items brought in, open-decisions Q8)

31. The shipments module works as in the JVM, so that shipment scenarios run.
    31.1. GIVEN the ported `ShipmentsApiTests` in `Shipments.Api.Tests` WHEN they run THEN they run and pass, not skipped.
    31.2. GIVEN the JVM shipments tests `ShipmentTests`, `ShipmentContractTests`, `ShipmentSummariesTests`, `SandboxWarehouseTests` and `SandboxWarehousePageTests`, with the sandbox page it tests, WHEN they are ported THEN `Shipments.Tests` or `Shipments.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass.
    31.3. GIVEN the old shipments code and endpoints WHEN this group is done THEN they and their tests are deleted, AND Shipments runs in the Aspire AppHost.

### Orders (later-milestone items brought in, open-decisions Q8)

32. The orders module works as in the JVM, so that order scenarios run.
    32.1. GIVEN the ported `OrdersApiTests` in `Orders.Api.Tests` WHEN they run THEN they run and pass, not skipped. The ported tests whose setup needs Payments or Shipments, such as those that send `ConfirmPaymentAuthorization` or open a checkout session in Payments, are in `ECommerce.Tests` instead, and the JVM moves the same tests out of its `OrdersApiTests` (plan r13 review, Oskar: "YES, SAME IN JVM").
    32.2. GIVEN the JVM orders tests `OrderTests`, `OrderContractTests`, `OrderIdSerializationTests`, `OrderSagaTests`, `CustomerOrderContractTests`, `CustomerOrdersTests`, `OrderStatusContractTests`, `OrderStatusesTests`, `PendingOrdersTests`, `OrdersAwaitingPaymentTests` and `UrnsTests` WHEN they are ported THEN `Orders.Tests` or `Orders.Api.Tests` has one test per JVM test with the same scenario, AND they run and pass.
    32.3. GIVEN a customer opening a checkout session for an order's payment WHEN Orders.Api handles `POST /customers/{customerId}/orders/{orderId}/payments/{paymentId}/checkout-session` THEN it calls Payments.Api over HTTP while the request waits, AND redirects to the session URL (JVM issue 101).
    32.4. GIVEN the order saga WHEN it reacts to shopping carts, payments and shipments messages THEN it publishes the same commands as the JVM `OrderSaga` through the bus, AND it subscribes as the JVM `OrdersConfig` does.
    32.5. GIVEN the old orders code and endpoints, the old `Orders`, `Payments`, `Shipments` and `Carts` topics and the `init-kafka` Compose service WHEN this group is done THEN they and their tests are deleted.
    32.6. GIVEN the JVM order templates `orders/orders.html`, `orders/order-placing.html` and `orders/order-status.html` WHEN they are ported THEN Orders.Api renders them as Razor pages with the same content, forms and links, a page that uses htmx in the JVM uses Htmx.Net, AND the page tests among the ported `OrdersApiTests` run and pass (open-decisions Q13).
    32.7. GIVEN the shop pages of Carts.Api and Orders.Api WHEN a shopper uses them THEN one YARP gateway on one origin routes each shop path to the app that owns the page, the shared shop header and layout come from a Razor class library both apps reference, AND the shopper stays logged in across them (Q27).
    32.8. GIVEN an order whose status view has not caught up WHEN a client reads it THEN Orders.Api answers 503 with `Retry-After: 1` and the reason as the ProblemDetails detail, as the JVM `ApiExceptionHandlerTests`, checked through the Orders API (open-decisions Q13).
    32.10. GIVEN the JVM `ShopInBrowserTests` WHEN they are ported THEN a real browser shops through the gateway, AND they run and pass; they drive Playwright directly until Ogooreck issue 49 adds a Playwright plugin, and how they start the apps is settled in the Aspire discussion (plan r13 review: "nothing stops you from porting them").
    32.9. GIVEN the JVM `LongPollingTests` and `ConditionalReadTests` WHEN they are ported THEN they test the .NET long polling and conditional reads that Carts.Api and Orders.Api use, AND they run and pass (open-decisions Q13).

### The purchase across apps (later-milestone items brought in, open-decisions Q8, Q9)

33. A customer buys across the four apps on a real broker, so that the whole purchase works as in the JVM.
    33.1. GIVEN the ported `PurchaseTests` in `ECommerce.Tests` WHEN they run on Kafka and on RabbitMQ THEN they run and pass, not skipped, as the JVM `PurchaseOnKafkaTests` and `PurchaseOnRabbitMQTests`; the JVM `PurchaseInMemoryTests` has no .NET counterpart, because end-to-end tests use real messaging (plan r13 review, Oskar: "Ecommerce.tests shouldn't use inmemory bus").
    33.2. GIVEN the JVM `DurablePurchaseTests` WHEN they are ported THEN they run and pass on the transports the JVM runs them on, with the JVM `SubscriptionFaults` ported for Marten subscriptions, its `SubscriptionFaultsTests` ported, and checkpoints read from Marten.
    33.3. GIVEN the JVM `ECommerceMessagingTests` WHEN they are ported THEN they check that each module declares its own channels, queues and type names, AND they run and pass.
    33.4. GIVEN the module API tests WHEN they run THEN they use the in-memory bus, with messages sent through Ogooreck into the app's bus; only `ECommerce.Tests` starts Kafka and RabbitMQ (21.4). `Carts.Api.Tests`, which starts a Kafka container today, no longer does.
    33.5. GIVEN a ported test whose check Ogooreck cannot make exactly yet WHEN the behaviour it tests works THEN it runs with the closest check Ogooreck has, AND `todo.md` lists the exact check that replaces it once Ogooreck issues 51, 52 and 53 are fixed.
    33.6. GIVEN the JVM `ShopTelemetryInBrowserTests` WHEN they are ported THEN a real browser shops through the gateway on Kafka, the pages show no error while the views catch up, the order page updates in place, AND the purchase reaches Grafana as one trace, as metrics and as logs; they drive Playwright directly until Ogooreck issue 49 adds a Playwright plugin (open-decisions Q13, Q14).
    33.7. GIVEN the six document comparison tests in `ECommerce.Tests` WHEN they run after groups 30 to 32 THEN they still pass; the stub handlers that carry the AsyncAPI attributes stay, as in 19.5.

## Implementation Decisions

- **Two repositories, in order.** The JVM ProblemDetails fix and the JVM documentation test move are done first, as two separate changes in EventSourcing.JVM `samples/e-commerce`, following that repository's rules. The .NET work starts after the regenerated documents are copied here.
- **JVM documentation test move.** Assertions move; none is added, dropped or weakened. A test that loops over the four groups, or asserts on two modules' documents, becomes one test per module in each module's class. What reads one app-wide thing stays in `ECommerceDocumentationTests` (criterion 2.3). The new classes use the same Spring test setup as `ECommerceDocumentationTests`.
- **JVM fix.** It ends with `./gradlew eventCatalogGenerate`, so `eventcatalog/specs` and the generated `eventcatalog/domains` pages change together, as the JVM CI drift check requires. springdoc documents every error response that the JVM OpenAPI documents already list (400, 404, 409, 412, 428 on the cart endpoints; 404 and 503 on order status) with media type `application/problem+json` and Spring's `ProblemDetail` schema. Existing headers on those responses stay. 2xx and 304 responses do not change.
- **EventCatalog.** All files Git tracks under the JVM `eventcatalog` folder are copied unchanged into `Sample/ECommerce/eventcatalog`, including its `.gitignore`, config, `package.json`, `package-lock.json`, Playwright config and test, and its `specs/` with the JVM documents. Java-specific text stays as it is until the port is finished. The `.gitignore` keeps `dist`, `node_modules` and the other build outputs out. The `specs/` files are refreshed by hand when the JVM sample changes, and they are the reference for the structural comparison. Running the catalog's build or Playwright test is not added to CI.
- **Where contracts live.** Each module project (Carts, Orders, Payments, Shipments) gets the new contract types and stub handlers in its own feature folders, next to the existing code and without changing it. Each API project serves the documents and maps the stub endpoints. As in the existing sample, modules do not reference each other: a module that reads or sends another module's message has its own copy of that record (Orders keeps its own copies of the payments, shipments and shopping-cart messages).
- **Message types.** One C# record per JVM message, named after the JVM message `title` (for example `AuthorizePayment`, `PaymentAuthorized`), with the JVM payload's property names and types. Nested types follow the JVM schemas. Where one module needs two different shapes with the same JVM title, the second one is nested in the record that uses it. This happens in Orders: its own `PricedProductItem` (flat `productId`, `quantity`, `unitPrice`, used by `PlaceOrder` and `OrderStatus`) is a top-level type, and the shopping-cart shape (`productItem` with `productId` and `quantity`, plus `unitPrice`) is nested in Orders' copy of `ShoppingCartCheckedOut`.
- **Other types the ported tests need.** Internal events, ids, test doubles and helpers that the ported JVM tests reference, such as `PaymentAuthorizationRequested` or a controllable clock, are added as the smallest stubs that let the tests compile. They are not part of the documents.
- **HTTP request and response types.** C# records for `AddProductItemRequest`, `Cart` with `Line`, `CustomerOrder`, `OrderStatus` with `PricedProductItem`, and the enums `Progress` (AwaitingPayment, PaymentFailed, OutOfStock, Processing, Shipped, Completed, Canceled, ClosedUnpaid) and `OrderAction` (PayNow, RetryPayment, CancelOrder), with the JVM property names and types. Ids that the JVM documents as plain strings (URNs such as `shoppingCartId`, `orderId`, `paymentId`) are strings; `customerId` and `productId` are GUIDs.
- **Stub endpoints.** Each JVM endpoint is mapped with its JVM route, method, path, query and header parameters, and request body. Every one returns `501 Not Implemented` with a ProblemDetails body. 501 is not added to the documents. No separate test checks the 501 answers: the ported tests replace them (Q12), and the document tests and the comparison show that the routes exist. The documented responses and headers come from metadata on the endpoint plus transformers, not from what the stub returns.
- **Stub handlers.** Exactly one C# method per JVM AsyncAPI operation, in the module that the document belongs to. Each throws `NotImplementedException`. The AsyncAPI comparisons (7.14, 9.12, 12.10, 15.11) show that every operation is declared; no separate test checks the handlers.
- **Old endpoints.** They stay and keep their tests. No existing route matches a JVM route, so no existing endpoint changes. The OpenAPI documents include only the new `/customers/...` endpoints.
- **OpenAPI generation.** `Microsoft.AspNetCore.OpenApi` (already pinned centrally) replaces Swashbuckle's `AddSwaggerGen`, `UseSwagger` and the `/swagger/v1/swagger.json` document in all four APIs. Carts.Api registers the `shopping_carts` document and Orders.Api the `orders` document. Payments.Api and Shipments.Api register none until 30.3 gives Payments.Api the `payments` document. Settings and transformers needed to match the JVM shape:
  - strict JSON number handling, so numbers are not documented as `["integer","string"]`;
  - `info.title` `E-Commerce` and `info.version` `1.0.0`;
  - operation ids, tags and tag descriptions as in the JVM documents;
  - `x-eventcatalog-message-type`: `query` for GET, `command` for the rest;
  - response headers `ETag`, `Location` and `Retry-After` where the JVM documents have them;
  - `If-Match` parameters required;
  - error responses with `application/problem+json` ProblemDetails, as in the fixed JVM documents.

  Core.WebApi's Swashbuckle filter is left as it is; other samples use it.
- **UI.** Scalar serves one UI for both kinds of document (Q15). `Scalar.AspNetCore` 3.4.1 is added to `Directory.Packages.props` and pinned; Bielu 3.4.0 has no UI of its own and its docs recommend this package. Each API maps `MapScalarApiReference()` at Scalar's default route `/scalar/`. Carts.Api and Orders.Api add their OpenAPI document and their AsyncAPI document to it; Payments.Api and Shipments.Api add only their AsyncAPI document. Swagger UI and the `Swashbuckle.AspNetCore` reference are removed from the four APIs. The Scalar page embeds its configuration, whose `sources` list each document's URL relative to the app root, for example `{"url":"asyncapi/payments.json"}` (checked with Scalar.AspNetCore 3.4.1); "the page lists a document" in the criteria means that list.
- **AsyncAPI generation.** `Bielu.AspNetCore.AsyncApi` 3.4.0 is added to `Directory.Packages.props` and pinned. Each API registers one document named after its module and serves it at `/asyncapi/{name}.json`. `AddOpenApi()` is registered before the AsyncAPI services, as the research found it requires. Because Bielu allows one channel and one operation per method, each JVM operation gets its own stub method, with the JVM operation id set explicitly. A document transformer per API sets what attributes do not:
  - AsyncAPI version `3.1.0`, `info.title` `E-commerce`, `info.version` `1.0.0`, `info.description` with the JVM module description, and `defaultContentType` `application/json`;
  - the servers `in-memory` (protocol `in-memory`), `kafka` (protocol `kafka`) and `rabbitmq` (protocol `amqp`), with the JVM hosts;
  - the `x-in-memory` binding on every operation and message;
  - `x-eventcatalog-message-type` on every message, as in the JVM documents;
  - channel descriptions for the Orders queues bound to other channels, with the JVM texts;
  - operation and message descriptions, taken from the JVM documents.
- **No bus wiring.** The stub handlers are not subscribed to Kafka, RabbitMQ or the in-process bus. The AppHost does not change. The messaging milestone replaces this decision: its handlers are subscribed through the bus (groups 27 and 30 to 32).
- **Normalization rules for the structural comparison.** Both documents are reduced to the same comparable shape, then compared as trees.
  - **What is compared.** Only what is reachable from OpenAPI paths and from AsyncAPI channels and operations, after resolving every `$ref`. The `components` section itself is not compared, so component keys, unused components (such as `HeadersNotDocumented`) and component names (`ProblemDetail` against `ProblemDetails`) do not matter.
  - **Allow-list.** Only these fields are kept. Everything else is dropped, including message `name`, operation `title`, descriptions, summaries, examples, schema titles, `style`, `x-generator`, document `id`, server hosts and descriptions, OpenAPI `servers`, and AsyncAPI message headers.
    - OpenAPI: the version, compared by its `3.1` prefix only (.NET writes `3.1.1`, springdoc `3.1.0`); paths; methods; operation ids; tags; `x-eventcatalog-message-type`; parameters (location, name, `required`, schema); request body schemas; response status codes; response header names; 2xx response body schemas; and 4xx/5xx response media types and schemas.
    - AsyncAPI: the version; `info.title`; `info.version`; `defaultContentType`; server names and protocols; channels (key, address, and the `title` of each message); operations (id, action, channel key, and the `title` of each message); binding names on operations and messages; message titles; message `x-eventcatalog-message-type`; and message payload schemas, taken from inside Springwolf's `schemaFormat` wrapper where there is one.
  - **Schemas.** Compared by property names, `type`, `format`, array item schemas and enum values. `null` in a `type` array is dropped. Schema-level `required` arrays are ignored. `const: x` counts as `enum: [x]`.
  - **ProblemDetails schemas** (on 4xx/5xx responses) are compared only on the standard members `type`, `title`, `status`, `detail` and `instance`: names and types, ignoring `format`. Extension members on either side, such as Spring's `properties` map, are dropped.
  - **Response bodies.** 2xx bodies are compared, except springdoc's placeholder for a response without a body (`{"type": "object"}` with no properties), which is dropped. 304 responses are compared by status code and headers only. Success media types (`*/*` against `application/json`) are not compared.
  - **Failures.** A failed comparison reports the path to the first differing node.

Messaging milestone (open-decisions Q1 to Q16; findings in `open-decisions/messaging-port/findings.md`):

- **A port, the .NET way.** The JVM messaging design is ported, not imitated on the existing .NET pieces: the bus, routes, channels, queues, type mapping, failure handling and the transports keep the JVM's behaviour, written as .NET code (DI registrations instead of Spring beans, hosted services instead of lifecycle beans, `Activity` and `Baggage` instead of Micrometer tracing) (Q4, Q5).
- **Where it lives.** In the root Core projects, replacing `EventBus` and `InMemoryCommandBus`: the in-memory transport in `Core`, Kafka in `Core.Kafka`, RabbitMQ in a new `Core.RabbitMQ` project next to it (Q5). `Core` owns the `Messaging:Bus` switch, and `Core.Kafka` and `Core.RabbitMQ` register their transports into it; `Core` references neither (24.1). Every sample that uses Core's buses moves to it (Q5, Q9).
- **Interfaces.** `IMessageBus` is the transport contract: publishing a list of messages. `IEventBus` and `ICommandBus` stay as the intent-specific interfaces application code depends on; each bus implements them explicitly, and DI registers one bus instance under all three (Q6 and its follow-up). `IMessageBus` has no catch-up method: tests wait through Ogooreck's plugins (Q8).
- **Choosing the transport.** A `Messaging:Bus` setting picks `in-memory`, `kafka` or `rabbitmq`, with `kafka` as the default, as the JVM `messaging.bus=kafka`. `Core` reads it, so apps do not copy the switch (24.1). The in-memory bus carries messages only inside one app (open-decisions Q8): samples whose messages never leave their process set `in-memory` in their own configuration, and may opt out of routes (24.7); module tests use it with the app's declarations. `ECommerce.Tests` uses only Kafka and RabbitMQ (33.1). In module tests, a message that another module would send is delivered by the in-memory Ogooreck plugin straight into the app's own queue, for example `PaymentAuthorized` into Orders' `orders-payments-responses`, as the broker would; the plugin also records what the app publishes.
- **`ICommandBus.Send` has the JVM meaning** (Q7): it hands the command to the bus. On the in-memory bus the handler runs inside the call; on Kafka and RabbitMQ it runs later in a consumer.
- **`KafkaProducer` has the role of Spring's `KafkaTemplate`** (Q1): it sends a record to the topic and key it is given, with headers. It declares nothing and knows no routes.
- **Declaring at start.** Each app's bus declares what it owns on the broker in a hosted service that runs before the app takes requests, as the JVM `KafkaMessageBus` does in its constructor (Q2). Each transport is configured in its own terms, not through one model that another transport imitates. On Kafka the app creates its channels' topics and its consumer groups' `<group>-dlt` topics, with 3 partitions and 1 replica; each consumer group reads its topic directly, and there are no queue topics or routing consumers (25.2). RabbitMQ follows the JVM `RabbitMQMessageBus` (25.8). Each queue or consumer group can run several consumers, as the JVM `ConsumersPerQueue`. (Oskar, on Kafka queues: "Kafka doesn't have queue concept and we shouldn't do it like that", "we shouldn't flat understanding of transports", "ok, let's start with first, we'll need to also adjust JVM")
- **Routes per publish.** Publishing looks up the route of each message (an in-memory lookup), adds the metadata, and on Kafka and RabbitMQ sends to the broker. The other samples get this on every publish because they move to the bus with their declarations (Q9).
- **Type names.** Each app has its own type mapper, injected, not the static `EventTypeMapper.Instance`. It maps a class to its full name by default and to explicit names a module registers, and resolves a received name only to registered names or to namespaces the module trusts, and maps old names with transformers, as the JVM `MessageTypeMapper` and `MessageMapping` (Q5 follow-up). `EventTypeMapper` is reused for this. KurrentDB's serializer and event filters use the app's mapper too, as the JVM event store uses the same `MessageSerializer` as the bus.
- **Headers.** The type name travels in `__TypeId__`, Spring Kafka's header name that the JVM uses (Q11); the message id in `messageId`; the trace context as `traceparent`.
- **Envelope.** `EventEnvelope<T>`, `IEventEnvelope` and `EventMetadata` become `MessageEnvelope<T>`, `IMessageEnvelope` and `MessageMetadata`; `Data` becomes `Message` and `EventId` becomes `MessageId` (Q10). The metadata gains the JVM fields: correlation id, causation id, customer id and the source (stream with positions, queue, channel or unrouted, 23.2); the trace context stays as `PropagationContext`.
- **Durability.** Messages that follow saved events are published from Marten subscriptions, which resume from their checkpoint after a crash, as the shopping carts forwarder already does and as the JVM publishes from event store subscriptions. No outbox is added (Q8). The e-commerce apps do not send every saved event to the bus: their projections and the order saga read internal events through store subscriptions, as the JVM `OrdersConfig`, and only explicit messages are published. Store subscriptions call their handlers directly, as the JVM event store subscriptions do, and the bus carries only explicit messages; this holds for the other samples too (29.5, plan r13 review, Spec-2 and Spec-6).
- **Dropped.** `IExternalEvent`, `EventBusDecoratorWithExternalProducer`, `IExternalEventProducer`, the old `KafkaConsumer`, `IAsyncCommandBus` with its Marten and KurrentDB implementations, `CommandForwarder`, the `useExternalBus` flag, `ICommandBus.TrySend` (Q12), and `IExternalCommandBus` by the same rule (28.1). The shopping carts `MessageBus` class becomes route and channel declarations.
- **Failure handling.** On Kafka and RabbitMQ, a failing handler is retried with the JVM back-off and then dead-lettered; an unreadable message is dead-lettered at once (26.5). The back-off uses Polly, so its delays are not tested on their own (open-decisions Q13). The in-memory bus does not retry and has no dead letters; a failure reaches the publisher, and a store subscription that published retries the event (24.2).
- **Fault injection.** The app's bus is wrapped, as the JVM `FaultyMessageBus` with `MessageFaults` wraps it, so tests can make a handler or a publish fail; the purchase tests use it, as the JVM `PurchaseTests` do, and the JVM fault tests are ported (24.6).
- **Module boundaries.** The e-commerce endpoints call their module's code directly; messages between modules go through the bus. Opening a payment checkout session is the one synchronous call between apps: Orders.Api calls a Payments.Api endpoint over HTTP and redirects (30.3, JVM issue 101).
- **Who declares what** (plan r13 review, Spec-1, following https://event-driven.io/en/predictable-identifiers-enabling). The module that offers a service owns its messaging: it declares its request and response channels, the queues of the modules that read its responses, and their bindings; Payments declares `orders-payments-responses` on `payments-responses`, bound with the pattern for Orders' ids. A module that sends to another module uses that module's published address, such as `payments-requests`, with the routing key taken from the message's URN, and declares that address only as a channel it publishes to: the bus checks at start that it exists and never creates it (25.4). Replies carry the requester's URN, so the bindings route them back without the owning module knowing its requesters. That is RabbitMQ; Kafka has no queues or bindings, so there the owning module creates only its topics, and each reader subscribes its own consumer group, named after the reader and the channel such as `orders-payments-responses`, to the owner's topic, creates its group's dead-letter topic, and acts only on replies whose URN names it as the requester (25.9) (Oskar, on Kafka queues: "Kafka doesn't have queue concept and we shouldn't do it like that", "we shouldn't flat understanding of transports", "ok, let's start with first, we'll need to also adjust JVM"). The JVM changes the same way: the reply queues and bindings declared in `OrdersConfig` move to the modules that own the channels (Oskar: "it should be like in the article").
- **Handlers.** Each handler is subscribed per queue and message type (27.1); queue declarations list no types (Q15). This is for now: registering a whole projection or saga at once, so that a handler type cannot be forgotten, is a follow-up (`to-discuss.md`).
- **JVM changes.** The JVM separates its modules inside the one app: each module has its own copies of the messages it sends or reads, routes what it publishes, registers the type names it reads, and the reply queues move to the modules that own the channels ("Who declares what"); `KafkaMessageBus` drops its queue topics and routing consumers (25.2); a module declares another module's channel it publishes to, which the bus checks at start and never creates (25.4); the buses stop recording a queue or channel as a received message's source, since nothing reads it and the URN in the message says where it came from, and `MessageSource` keeps the stream source that projections, checkpoints and the lag metric use (23.2; Oskar: "we have urn, right?", "can we fix it also on JVM eventually?"); the event store subscriptions handle events in batches, as the .NET KurrentDB subscription and Entity Framework projections do (29.5; Oskar: "I don't want to drop batching", "JVm also should have batches, eventually"); batches are traced as 29.7 says, with each projection apply in its own span under the message's trace, linked to the batch span and the poll (Oskar: "note down to align this in jv"). The rest of Emmett's telemetry spec (`brainstorms/otel-refactoring/spec.md` in the Emmett repo: naming rules, span kinds, a create span per appended message, the OpenTelemetry messaging attributes, the `links` propagation mode) is a later refactoring of both .NET and the JVM, not part of this milestone (Oskar: "we'll do that eventually in .Net and jvm also"). The JVM keeps its bus switch in `ECommerceApplicationConfig`, as it is one app. Splitting the JVM into four apps is a later JVM step, JVM issue 102 (https://github.com/oskardudycz/EventSourcing.JVM/issues/102). The JVM changes do not block the .NET work: a .NET step that needs a JVM result, such as a JVM document to compare with, gets it when the JVM change lands (Oskar: "I don't want JVM changes to block .net work").
- **Order of work.** The envelope renames come first, in their own pull request (open-decisions Q7). The plan orders the rest.

## Testing Decisions

- **Entry point.** Each API's HTTP surface, through the existing `TestWebApplicationFactory` and Ogooreck `ApiSpecification` setup, the same as the existing `*.Api.Tests`. Documents are fetched with GET over HTTP, as the JVM tests use MockMvc. The comparison helper's own failure tests (6.1, 6.2) call the helper directly on edited copies of the JVM documents, because the HTTP surface cannot produce a wrong document.
- **New test project.** `ECommerce.Tests` in `Sample/ECommerce`, added to the root `EventSourcing.NetCore.slnx` and to the sample's solutions. It references the four APIs. It holds:
  - the ported `PurchaseTests`;
  - the ported app-level `ECommerceDocumentationTests` (group 17);
  - the structural comparison tests (7.14, 9.12, 11.14, 12.10, 14.12, 15.11), next to the helper (Q14);
  - the shared normalize-and-compare helper and its failure tests (6.1, 6.2).
- **Ported module tests.** `ShoppingCartsApiTests` go into `Carts.Api.Tests`, `OrdersApiTests` into `Orders.Api.Tests`, `PaymentsApiTests` into `Payments.Api.Tests` and `ShipmentsApiTests` into `Shipments.Api.Tests`, next to the existing tests and without changing them. Each module's ported documentation tests (from its JVM `<Module>DocumentationTests`) and its extra checks with no JVM counterpart (named in the last criterion of each group) go into the same `*.Api.Tests`.
- **How tests are ported.** One .NET test per JVM test, with the same Given / When / Then scenario, written with Ogooreck and following `.agents/skills/ogooreck-tests/SKILL.md`. A test that fails against the stubs gets xUnit's `Skip` with a reason starting with `Not implemented`, for example `Not implemented: payments module`. A test that passes runs. Tests whose subject does not exist in .NET yet (for example publishing from the AsyncAPI UI, or the combined `/v3/api-docs` document) are ported and skipped by the same rule.
- **Good tests.** Each test checks what a caller observes: a response, a served document, an appended event, a published message. No test inspects transformers, attributes or registration code.
- **Existing tests.** All existing tests of the four modules keep passing unchanged (4.1).
- **Prior art.** The existing `ShoppingCartsApi` and scenario tests in `Carts.Api.Tests`, and the JVM test classes being ported.
- **Verification.** Run through `ogooreck_test_run`, then the CI-equivalent full run described in `AGENTS.md`.

- **Messaging milestone entry points.**
  - The ported API tests of each module, sending messages into the app's bus through Ogooreck's `PublishingWith`, on the in-memory bus (21.4, 33.4). They are turned on as the behaviour they test works; a test is skipped only while its code does not work.
  - The ported JVM bus tests, in the Core test projects, against the class each one tests (24.6). `MessageProcessorTests` run against `MartenEventPublisher`, the Marten subscription that calls several handlers (plan r13 review, Steps-7: "fine for now").
  - `ECommerce.Tests`, starting the four apps on Kafka and on RabbitMQ containers (33.1, 33.2).
  - The other samples' existing tests, unchanged (29.1).
- **Ogooreck gaps.** A test that needs a check Ogooreck cannot make exactly yet runs with the closest check it has. Ogooreck issues 51 (a gauge's value), 52 (Given steps without catch-up, `Eventually` in Given) and 53 (key, headers and metadata of published messages) are filed; `todo.md` lists the tests that switch to the exact check after each fix.
- **No hand-written stubs for the bus.** Tests check sent commands and published messages through the bus or Ogooreck, not through stubs (28.2).

## Out of Scope

- Publishing messages from the AsyncAPI UI.
- Exporting the .NET-generated documents to files, and aligning the EventCatalog with the .NET documents ("they'll be aligned when we finish").
- Rewriting Java-specific text in the copied EventCatalog.
- Running the EventCatalog build or its Playwright test in CI.
- The JVM event store tests (`core/eventstore` other than `SubscriptionFaultsTests`), `ProjectionTests`, `ViewTablesTests` and the JVM test-framework tests (`testing/*`): Marten and Ogooreck do that job here (open-decisions Q13).
- `SubscriptionCheckpointsTests` is not ported, because checkpoints are Marten's job; `RetryBackOffTests` is not ported, because it would test Polly's delays, and the failure tests check that a failing handler is retried and then dead-lettered (open-decisions Q13).
- Removing the old endpoints, domain code and tests is in scope module by module (30.4, 31.3, 32.5). Q24 did it for shopping carts.
- Changes to `Core.WebApi`'s Swashbuckle support.

## Further Notes

- **Settled in the next discussion.** Oskar: "after we settle that let's discuss aspire, grafana and the rest to extend the spec" and "yes, all will be ported, including dockerisation, workshop etc. eventually" (open-decisions Q14). That discussion settles: the Aspire AppHost (RabbitMQ in it, Kafka auto-create off, the gateway), Grafana with the JVM dashboards and alerts and the metric names they read, where `ShopTelemetryInBrowserTests` finds Grafana (33.6), the dockerisation, the workshop, and how the ported browser tests start the apps, and the JVM tests no group names yet: `StuckSubscriptionTests`, `ECommerceSettingsTests`, `NoOtlpEndpointTests`, `OtlpExportTests` and the MCP tests.

- Bielu.AspNetCore.AsyncApi is young (first release in 2026, one main maintainer). Oskar chose it "for now"; it is pinned, and the research lists ByteBard.AsyncAPI.NET as the fallback. See `asyncapi-openapi-generation/findings.md`.
- The research found a likely Bielu bug: `WithDefaultContentType` has no effect. The document transformer sets `defaultContentType` instead.
- The research found differences that need care during implementation: .NET adds ProblemDetails for `[ApiController]` error responses, emits schema `required` arrays, and lists several media types for controllers. The normalization rules and transformers above cover them.
- Each of the four APIs declares a global `public partial class Program`. `ECommerce.Tests` references all four, so the plan must give each a distinct name to reference, for example with extern aliases.

## Dropped by Q21

Q21 drops the JVM documentation tests that only repeated the framework or its config, so these criteria are not tested in the JVM or in .NET, and any temporary .NET check for them is removed: 7.1 (AsyncAPI 3.1.0); 7.5, 9.3, 12.4 and 15.5 (server protocols); 7.7, 9.5, 12.6 and 15.7 (one message per operation; orders keeps the handler-name check); the `info.title` and `info.version` part of 11.3; and 17.4 (the UI pages are served). 2.3 and 2.4 count those deletions as allowed. The runtime error-body test checks content type, `title`, `status`, `detail` and that no field is `null`; it does not check `type`, because Spring leaves it out and ASP.NET Core writes it.

## Dropped by Q22

Q22 drops the per-field tests of the generated documents, in the JVM and in .NET: the API has to match OpenAPI, AsyncAPI and their contracts, and the six comparison criteria (7.14, 9.12, 11.14, 12.10, 14.12, 15.11) check each whole document, message and response schemas included, against the JVM copy. So these criteria are not tested: 7.1 to 7.9, 7.15, 9.1, 9.2, 9.4, 9.6, 9.7, 9.13, 11.1, 11.3 to 11.11, 11.15, 12.1 to 12.3, 12.5, 12.7, 12.8, 12.11, 14.1, 14.3 to 14.9, 14.13, 15.1 to 15.4, 15.6, 15.8, 15.9 and 15.12. For 7.15, 9.13 and 15.12 only the tests that read the generated documents are dropped. Oskar's follow-up drops the JVM catalog tests too (`theCatalogUbiquitousLanguageNamesCapture`, `theCatalogShowsThatTheShipmentsTeamOwnsTheShipmentsService`, `theCatalogShowsThatOrdersReceivesPaymentFailed`), because the CI drift check covers the generated EventCatalog pages. The JVM tests of the custom documentation code are deleted for the same reason: the drift check covers all generated output. The four JVM publishing tests in `ECommerceDocumentationTests` stay in the JVM, because they check runtime behaviour, but publishing from the UI is out of scope for .NET, so they are not ported. So step 4 has no app-level documentation part: 17.1 to 17.6 are not tested, and 5.3 covers only the skipped cart runtime error-body test. 2.3 and 2.4 count the JVM deletions as allowed. The .NET `Documentation/` test folders of the four API test projects are deleted, and with them the .NET-only extras that lived there: 7.10, 7.11, 7.13, 9.8, 9.9, 9.11, 11.2, 11.13, 14.2 and 14.11 (no OpenAPI document, no Swagger document, no Swagger UI at `/`). The Scalar document-list extras 7.12, 9.10, 11.12, 12.9, 14.10 and 15.10 were removed earlier under Q21, as part of 17.4 (the UI pages are served). The skipped cart runtime error-body test stays, in `Carts.Api.Tests/ShoppingCarts/Opening/OpenShoppingCartTests.cs`. Step 4 has no .NET module documentation tests to follow; it follows the ECommerce.Tests fixtures and comparison tests. Both generators leave `type` out of string enums while the JVM documents have `"type": "string"`, so the shared conventions in `ECommerce.ServiceDefaults` add it: a schema transformer for OpenAPI and a pass over `components.schemas` in the AsyncAPI serialized transformer.
