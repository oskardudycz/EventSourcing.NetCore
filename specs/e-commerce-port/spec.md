# E-commerce port, step 1: the same API contracts as the JVM sample

Revision: 11

## Problem Statement

Oskar wants to port the JVM e-commerce sample (`EventSourcing.JVM/samples/e-commerce`) to .NET gradually, from the outside in. The first increment is the API shape: the .NET sample must expose the same HTTP endpoints and the same message channels as the JVM sample, described by generated OpenAPI and AsyncAPI documents, before any behaviour is ported.

The port replaces the existing `Sample/ECommerce` workshop step by step. Today that sample has four separate APIs (Carts.Api, Orders.Api, Payments.Api, Shipments.Api) with different routes (`api/Carts/...`, `api/Orders/...`), Swashbuckle-generated OpenAPI, no AsyncAPI, no EventCatalog, and only Kafka as a broker. Its existing behaviour and tests must keep working while the new contracts arrive.

When this step is done:

- each .NET API serves generated documents with the same endpoints, channels, operations and messages as the JVM documents, and a test proves it;
- the JVM end-to-end tests exist in .NET as Ogooreck tests, skipped where the behaviour is not implemented yet, so later steps turn them on one by one;
- the JVM EventCatalog lives in the .NET sample.

## Solution

Each of the four existing APIs gets the JVM contracts of its module, as stubs, next to the code it already has.

- **HTTP contracts.** Carts.Api gets the four JVM shopping-cart endpoints under `/customers/{customerId}/shopping-carts/current`, and Orders.Api gets the five JVM order endpoints under `/customers/{customerId}/orders`. Each endpoint accepts the JVM request shape and answers `501 Not Implemented` with a ProblemDetails body. The existing `api/...` endpoints stay as they are; none of them shares a route with the JVM endpoints.
- **Message contracts.** Each module gets C# records for the commands and events of its JVM document, and a stub handler per JVM operation. A stub handler carries the AsyncAPI attributes for its channel and operation and throws `NotImplementedException`. Nothing calls it yet: no bus is wired to the new channels in this step.
- **Generated documents.**
  - OpenAPI comes from `Microsoft.AspNetCore.OpenApi`, which replaces Swashbuckle in the four APIs. Carts.Api serves the `shopping_carts` document and Orders.Api serves the `orders` document, both at `/openapi/{name}.json`. The documents contain only the new contracts, not the old `api/...` endpoints. Payments.Api and Shipments.Api serve no OpenAPI document, as in the JVM sample.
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
- **OpenAPI generation.** `Microsoft.AspNetCore.OpenApi` (already pinned centrally) replaces Swashbuckle's `AddSwaggerGen`, `UseSwagger` and the `/swagger/v1/swagger.json` document in all four APIs. Carts.Api registers the `shopping_carts` document and Orders.Api the `orders` document. Payments.Api and Shipments.Api register none. Settings and transformers needed to match the JVM shape:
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
- **No bus wiring.** The stub handlers are not subscribed to Kafka, RabbitMQ or the in-process bus. The AppHost does not change.
- **Normalization rules for the structural comparison.** Both documents are reduced to the same comparable shape, then compared as trees.
  - **What is compared.** Only what is reachable from OpenAPI paths and from AsyncAPI channels and operations, after resolving every `$ref`. The `components` section itself is not compared, so component keys, unused components (such as `HeadersNotDocumented`) and component names (`ProblemDetail` against `ProblemDetails`) do not matter.
  - **Allow-list.** Only these fields are kept. Everything else is dropped, including message `name`, operation `title`, descriptions, summaries, examples, schema titles, `style`, `x-generator`, document `id`, server hosts and descriptions, OpenAPI `servers`, and AsyncAPI message headers.
    - OpenAPI: the version, compared by its `3.1` prefix only (.NET writes `3.1.1`, springdoc `3.1.0`); paths; methods; operation ids; tags; `x-eventcatalog-message-type`; parameters (location, name, `required`, schema); request body schemas; response status codes; response header names; 2xx response body schemas; and 4xx/5xx response media types and schemas.
    - AsyncAPI: the version; `info.title`; `info.version`; `defaultContentType`; server names and protocols; channels (key, address, and the `title` of each message); operations (id, action, channel key, and the `title` of each message); binding names on operations and messages; message titles; message `x-eventcatalog-message-type`; and message payload schemas, taken from inside Springwolf's `schemaFormat` wrapper where there is one.
  - **Schemas.** Compared by property names, `type`, `format`, array item schemas and enum values. `null` in a `type` array is dropped. Schema-level `required` arrays are ignored. `const: x` counts as `enum: [x]`.
  - **ProblemDetails schemas** (on 4xx/5xx responses) are compared only on the standard members `type`, `title`, `status`, `detail` and `instance`: names and types, ignoring `format`. Extension members on either side, such as Spring's `properties` map, are dropped.
  - **Response bodies.** 2xx bodies are compared, except springdoc's placeholder for a response without a body (`{"type": "object"}` with no properties), which is dropped. 304 responses are compared by status code and headers only. Success media types (`*/*` against `application/json`) are not compared.
  - **Failures.** A failed comparison reports the path to the first differing node.

## Testing Decisions

- **Seam.** Each API's HTTP surface, through the existing `TestWebApplicationFactory` and Ogooreck `ApiSpecification` setup, the same as the existing `*.Api.Tests`. Documents are fetched with GET over HTTP, as the JVM tests use MockMvc. The comparison helper's own failure tests (6.1, 6.2) call the helper directly on edited copies of the JVM documents, because the HTTP surface cannot produce a wrong document.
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

## Out of Scope

- Behaviour behind the stubs: event-sourced aggregates, projections, the order saga, payments and shipments logic. Q24 brings in the shopping carts behaviour.
- Real buses for the new channels: RabbitMQ, the in-memory bus, the JVM channel topics in Kafka, and wiring the stub handlers to any bus. Kafka, RabbitMQ and in-memory are a later milestone ("eventually the same stuff as in JVM"). Q24 brings in the `shopping_carts-external` Kafka topic, since Kafka is the .NET sample's only broker.
- Publishing messages from the AsyncAPI UI.
- Exporting the .NET-generated documents to files, and aligning the EventCatalog with the .NET documents ("they'll be aligned when we finish").
- Rewriting Java-specific text in the copied EventCatalog.
- Running the EventCatalog build or its Playwright test in CI.
- The per-bus runs of `PurchaseTests` (`PurchaseInMemoryTests`, `PurchaseOnKafkaTests`, `PurchaseOnRabbitMQTests`) and the two tests of `DurablePurchaseTests`; they need the real buses.
- Porting the other JVM tests: workshop, MCP, shop pages (Q24 brings in the cart pages), sandbox pages, settings, OTLP and broker infrastructure tests.
- Removing the old endpoints, domain code and tests; that happens module by module in later steps. Q24 does it for shopping carts.
- Changes to `Core.WebApi`'s Swashbuckle support.

## Further Notes

- Bielu.AspNetCore.AsyncApi is young (first release in 2026, one main maintainer). Oskar chose it "for now"; it is pinned, and the research lists ByteBard.AsyncAPI.NET as the fallback. See `asyncapi-openapi-generation/findings.md`.
- The research found a likely Bielu bug: `WithDefaultContentType` has no effect. The document transformer sets `defaultContentType` instead.
- The research found differences that need care during implementation: .NET adds ProblemDetails for `[ApiController]` error responses, emits schema `required` arrays, and lists several media types for controllers. The normalization rules and transformers above cover them.
- Each of the four APIs declares a global `public partial class Program`. `ECommerce.Tests` references all four, so the plan must give each a distinct name to reference, for example with extern aliases.

## Dropped by Q21

Q21 drops the JVM documentation tests that only repeated the framework or its config, so these criteria are not tested in the JVM or in .NET, and any temporary .NET check for them is removed: 7.1 (AsyncAPI 3.1.0); 7.5, 9.3, 12.4 and 15.5 (server protocols); 7.7, 9.5, 12.6 and 15.7 (one message per operation; orders keeps the handler-name check); the `info.title` and `info.version` part of 11.3; and 17.4 (the UI pages are served). 2.3 and 2.4 count those deletions as allowed. The runtime error-body test checks content type, `title`, `status`, `detail` and that no field is `null`; it does not check `type`, because Spring leaves it out and ASP.NET Core writes it.

## Dropped by Q22

Q22 drops the per-field tests of the generated documents, in the JVM and in .NET: the API has to match OpenAPI, AsyncAPI and their contracts, and the six comparison criteria (7.14, 9.12, 11.14, 12.10, 14.12, 15.11) check each whole document, message and response schemas included, against the JVM copy. So these criteria are not tested: 7.1 to 7.9, 7.15, 9.1, 9.2, 9.4, 9.6, 9.7, 9.13, 11.1, 11.3 to 11.11, 11.15, 12.1 to 12.3, 12.5, 12.7, 12.8, 12.11, 14.1, 14.3 to 14.9, 14.13, 15.1 to 15.4, 15.6, 15.8, 15.9 and 15.12. For 7.15, 9.13 and 15.12 only the tests that read the generated documents are dropped. Oskar's follow-up drops the JVM catalog tests too (`theCatalogUbiquitousLanguageNamesCapture`, `theCatalogShowsThatTheShipmentsTeamOwnsTheShipmentsService`, `theCatalogShowsThatOrdersReceivesPaymentFailed`), because the CI drift check covers the generated EventCatalog pages. The JVM tests of the custom documentation code are deleted for the same reason: the drift check covers all generated output. The four JVM publishing tests in `ECommerceDocumentationTests` stay in the JVM, because they check runtime behaviour, but publishing from the UI is out of scope for .NET, so they are not ported. So step 4 has no app-level documentation part: 17.1 to 17.6 are not tested, and 5.3 covers only the skipped cart runtime error-body test. 2.3 and 2.4 count the JVM deletions as allowed. The .NET `Documentation/` test folders of the four API test projects are deleted, and with them the .NET-only extras that lived there: 7.10, 7.11, 7.13, 9.8, 9.9, 9.11, 11.2, 11.13, 14.2 and 14.11 (no OpenAPI document, no Swagger document, no Swagger UI at `/`). The Scalar document-list extras 7.12, 9.10, 11.12, 12.9, 14.10 and 15.10 were removed earlier under Q21, as part of 17.4 (the UI pages are served). The skipped cart runtime error-body test stays, in `Carts.Api.Tests/ShoppingCarts/Opening/OpenShoppingCartTests.cs`. Step 4 has no .NET module documentation tests to follow; it follows the ECommerce.Tests fixtures and comparison tests. Both generators leave `type` out of string enums while the JVM documents have `"type": "string"`, so the shared conventions in `ECommerce.ServiceDefaults` add it: a schema transformer for OpenAPI and a pass over `components.schemas` in the AsyncAPI serialized transformer.
