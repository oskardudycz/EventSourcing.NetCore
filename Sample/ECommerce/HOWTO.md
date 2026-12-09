# How to try the e-commerce sample

This guide takes you through one purchase in the running shop: you log in, buy, pay on the sandbox payment page, send the package from the sandbox warehouse, and then look at the same purchase in the web API, the message documents, EventCatalog and Grafana. [README.md](./README.md) explains why the shop works the way it does.

- [What you need](#what-you-need)
- [1. Start the application](#1-start-the-application)
- [2. Log in](#2-log-in)
- [3. Add products to the cart](#3-add-products-to-the-cart)
- [4. Check out](#4-check-out)
- [5. Pay on the sandbox payment page](#5-pay-on-the-sandbox-payment-page)
- [6. Send the package from the sandbox warehouse](#6-send-the-package-from-the-sandbox-warehouse)
- [7. Call the web API in Scalar](#7-call-the-web-api-in-scalar)
- [8. Read the messages in Scalar](#8-read-the-messages-in-scalar)
- [9. Make a payment or a shipment fail](#9-make-a-payment-or-a-shipment-fail)
- [10. Browse the messages in EventCatalog](#10-browse-the-messages-in-eventcatalog)
- [11. Look at the purchase in Grafana](#11-look-at-the-purchase-in-grafana)
- [12. Run the tests](#12-run-the-tests)

## What you need

- the .NET 10 SDK;
- Docker, for PostgreSQL, Kafka, RabbitMQ and Grafana;
- Node.js, only to build EventCatalog yourself;
- PowerShell (`pwsh`), only to install the browser for the browser tests.

Run the commands from the repository root.

## 1. Start the application

**With Aspire.** The [ECommerce.AppHost](./ECommerce.AppHost/) starts everything: PostgreSQL with PgAdmin, Kafka, RabbitMQ, Grafana, EventCatalog, the Carts, Orders, Payments and Shipments applications, and the gateway in front of them.

```shell
dotnet run --project Sample/ECommerce/ECommerce.AppHost
```

The console prints the address of the Aspire dashboard. The dashboard lists every resource with its state and links: the gateway links to the shop and the two sandbox pages, each application to its Scalar page, and Grafana and EventCatalog to their own pages. The applications use Kafka. To use RabbitMQ, set the `messaging-bus` parameter:

```shell
dotnet run --project Sample/ECommerce/ECommerce.AppHost -- --Parameters:messaging-bus=rabbitmq
```

**Without Aspire.** Start PostgreSQL and Kafka with Docker Compose:

```shell
docker compose -f Sample/ECommerce/docker/docker-compose.yml --profile postgres --profile kafka up -d
```

Then start each application and the gateway, each in its own terminal:

```shell
dotnet run --project Sample/ECommerce/Carts/Carts.Api
dotnet run --project Sample/ECommerce/Orders/Orders.Api
dotnet run --project Sample/ECommerce/Payments/Payments.Api
dotnet run --project Sample/ECommerce/Shipments/Shipments.Api
dotnet run --project Sample/ECommerce/ECommerce.Gateway
```

Carts.Api listens on <http://localhost:5500>, Orders.Api on <http://localhost:5501>, Payments.Api on <http://localhost:5502>, Shipments.Api on <http://localhost:5503> and the gateway on <http://localhost:5504>. To use RabbitMQ instead of Kafka, start it from the repository's root Compose file, `docker compose --profile rabbitmq up -d`, and start each application with `Messaging__Bus=rabbitmq` set in its environment. Without Aspire there is no Grafana and no EventCatalog: [step 10](#10-browse-the-messages-in-eventcatalog) shows how to build the catalog yourself.

## 2. Log in

Open the shop at <http://localhost:5504/shop>. Type a name and press **Log in**. The shop gives you a new random customer id and keeps it, with your name, in the `customer` cookie for 30 days. The same name in another browser gives a new customer.

## 3. Add products to the cart

The products page lists the demo products, each with a price. Choose a quantity and add a product. The first product starts your cart; the cart page shows the lines, their prices and the total. "Limited edition trail shoes" is out of stock in the sandbox warehouse from the start: the cart takes it, but the order with it is canceled, as in [step 9](#9-make-a-payment-or-a-shipment-fail).

The prices are random for each product and stay while Carts.Api runs. If you restart Carts.Api with a cart open, the checkout finds the changed prices, updates the cart and asks you to check out again.

## 4. Check out

On the cart page, press **Check out**. The shop opens the order status page. For a moment it can say "Your order is being placed": the order is placed in Orders.Api after the cart's event has gone through the broker. Then the page shows the order with **Awaiting payment**, the **Pay now** button and **Cancel order**. The page keeps itself up to date: it asks Orders.Api every second whether the order changed.

## 5. Pay on the sandbox payment page

Press **Pay now**. The shop sends you to the sandbox payment page, at `/sandbox/checkout/<payment id>`, laid out like Stripe Checkout. The card number field suggests two Stripe test cards:

- `4242 4242 4242 4242` pays;
- `4000 0000 0000 0002` is declined, and the page lets you try again.

Any other number asks you to use a test card. Pay with the first card. The sandbox sends you back to the order status page, which shows **Processing**: the payment is authorized, the products are reserved, and the order waits for the warehouse.

## 6. Send the package from the sandbox warehouse

Open the sandbox warehouse at <http://localhost:5504/sandbox/warehouse>. It lists the stock of each product, the packages that the warehouse was asked to send, and the stock checks and requests of each shipment. Press **Send** next to your package. The warehouse sends the package with the carrier "Sandbox Express" and a tracking number, the shop charges the payment, and the order status page shows **Completed**, with the carrier and the tracking number. **Reject** instead cancels the order and releases the payment, and **Deliver**, after the package was sent, records the delivery.

The sandbox payment page at <http://localhost:5504/sandbox/payments> lists each payment with the calls that the sandbox got for it, such as `capture:200`.

## 7. Call the web API in Scalar

Each application serves [Scalar](https://scalar.com/) at `/scalar/`, with its OpenAPI and AsyncAPI documents:

- the shopping carts' web API: <http://localhost:5500/scalar/>;
- the orders' web API: <http://localhost:5501/scalar/>;
- the payments' checkout-session endpoint, which Orders.Api calls: <http://localhost:5502/scalar/>.

Under Aspire, each application's Scalar link is in the dashboard, because the applications get their ports from Aspire. Each endpoint has a **Test Request** button. Try the orders of your customer: copy your customer id from the shop's address bar, call `GET /customers/{customerId}/orders`, and then `GET /customers/{customerId}/orders/{orderId}` with the id of an order. The answer carries an `ETag`. Send it back in `If-None-Match`: if the order doesn't change within a second, the answer is `304 Not Modified`.

The cart's web API is not routed through the gateway, so call it on Carts.Api itself. Adding a product answers with the cart's version in `ETag`. Removing a product and checking out need that version in `If-Match`: an older one answers `412 Precondition Failed`, and none at all `428 Precondition Required`.

## 8. Read the messages in Scalar

Scalar also shows each module's AsyncAPI document, `/asyncapi/{module}.json`: the channels the module owns or reads, the messages on each channel, whether the module sends or receives each of them, and what each message carries. Open the AsyncAPI document in the document picker of each application's Scalar page; Shipments.Api has only its AsyncAPI document, at <http://localhost:5503/scalar/>. The README's [Documenting the messages](./README.md#documenting-the-messages) explains what the documents hold.

Scalar only shows the messages. It can't publish one on the bus.

## 9. Make a payment or a shipment fail

**Out of stock.** On the sandbox warehouse page, press **Mark out of stock** next to a product, then buy it. The reservation fails, and the order is canceled once the payment has answered. If you paid before the warehouse answered, the shop cancels the payment, so no money stays held. **Restock** puts the product back.

**A rejected package.** Buy and pay, then press **Reject** next to the package on the warehouse page. The order is canceled, and the payment is released.

**A declined card.** On the sandbox payment page, pay with `4000 0000 0000 0002`. The page shows the decline, and you can pay again with the other card.

**A failed charge.** On the sandbox payment page at <http://localhost:5504/sandbox/payments>, switch on **RefuseTheFirstCapture** for your payment before you send the package. The charge fails, the order shows **Payment failed**, and **Retry payment** makes a new payment that you pay with **Pay now**; the charge follows at once. The other faults of the payment page are **Unreachable**, which fails every call to the sandbox for that payment, and **RefuseEverythingAfterAuthorizing**, which fails the charge, the cancel and the expiry of the payment page. The warehouse page has **StockCheckFails**, **Unreachable** and **TooLongTrackingNumbers** for each shipment.

**A payment that times out.** A payment that the customer doesn't pay times out after `Payments:Validity`, 24 hours in the running shop, and the workers check every `Workers:Interval`, one minute. To see a time-out without waiting a day, start Payments.Api with a shorter validity, for example `Payments__Validity=00:02:00`, then check out and don't pay. About two minutes later the order shows **Payment failed** and offers **Retry payment**. If you still don't pay, `UnpaidOrdersWorker` cancels the order at its due date (`Orders:PaymentTerms`, 7 days; shorten it the same way on Orders.Api with `Orders__PaymentTerms`).

## 10. Browse the messages in EventCatalog

[EventCatalog](https://www.eventcatalog.dev/) builds one website from the OpenAPI and AsyncAPI documents of all modules. Under Aspire, its link is in the dashboard. To build it yourself, write the documents and the catalog's pages, then build the website and serve it:

```shell
dotnet run --project Sample/ECommerce/ECommerce.EventCatalog
cd Sample/ECommerce/eventcatalog
npm install
npm run build
npm run preview
```

The first command starts each application in memory, saves its documents to `eventcatalog/specs` and runs `npm run generate`. `npm run preview` serves the catalog on <http://localhost:3001>. Open **E-Commerce** in the domains to see the context map and the purchase flow, then a service, such as **Payments**, to see what it sends and receives, and a message, such as **PaymentAuthorized**, to see who sends it and who reads it.

## 11. Look at the purchase in Grafana

Under Aspire, Grafana's link is in the dashboard; the shop's header links to it too. Without Aspire, there is no Grafana.

### Find the purchase's traces

In Grafana, open **Explore**, choose **Tempo** and search with TraceQL by the order's stream:

```
{ span.eventdriven.stream.name = "Order-<order id>" }
```

The order id is the last part of the order status page's address. A purchase has two traces: **Check out** starts one, and **Pay now** starts the other. Open one: it starts with the HTTP request and goes through `handle <message type>` and `process <handler>` spans in each module, down to the `command.handle` spans and Marten's appends.

### Look at the dashboards

Open **Dashboards**. **Purchases** counts orders, payments and shipments, shows what went wrong under **Watch out**, and the business numbers under **Business**. **Commands and event store** shows the command handlers and how far each subscription lags behind. **Purchase flow** shows the messages published, handled and failed in each channel. A panel needs two readings of a counter to show growth, so after your first purchase, some panels fill in only with the second one.

### See the alert rules

Open **Alerting**, then **Alert rules**. The eight rules of the sample are in the **E-Commerce** folder. They have no contact point, so they show only here. Fail a charge, as in [step 9](#9-make-a-payment-or-a-shipment-fail), and **Capture failed** fires.

## 12. Run the tests

The tests need only Docker: they use the running Compose services, or start PostgreSQL, Kafka and RabbitMQ with Testcontainers. Run one project or the sample's whole solution:

```shell
dotnet test --project Sample/ECommerce/Orders/Orders.Api.Tests/Orders.Api.Tests.csproj
dotnet test --project Sample/ECommerce/ECommerce.Tests/ECommerce.Tests.csproj
dotnet test --solution Sample/ECommerce/PracticalEventSourcing.slnx
```

The browser tests run Chromium through Playwright. Install it once after building:

```shell
pwsh Sample/ECommerce/ECommerce.Tests/bin/Debug/net10.0/playwright.ps1 install --with-deps chromium
```

The catalog's tests build its preview and check it in Chromium:

```shell
cd Sample/ECommerce/eventcatalog
npx playwright install chromium
npm test
```
