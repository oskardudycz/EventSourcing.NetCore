# Try the e-commerce sample

This guide takes you through one purchase in the sample shop, step by step. After it, you look at the same purchase from the inside: the web API and the messages in Scalar, the whole system in EventCatalog, and the traces, metrics, logs and alerts in Grafana. The [README](./README.md) explains what happens in each step and why.

- [Try the e-commerce sample](#try-the-e-commerce-sample)
  - [What you need](#what-you-need)
  - [1. Start the application](#1-start-the-application)
    - [Start it with Docker only](#start-it-with-docker-only)
    - [Start the workshop setup from your code](#start-the-workshop-setup-from-your-code)
    - [Start the applications one by one](#start-the-applications-one-by-one)
  - [2. Log in](#2-log-in)
  - [3. Add products to the cart](#3-add-products-to-the-cart)
  - [4. Check out](#4-check-out)
  - [5. Pay on the payment provider's page](#5-pay-on-the-payment-providers-page)
  - [6. Send the package and see the completed order](#6-send-the-package-and-see-the-completed-order)
  - [7. Call the web API in Scalar](#7-call-the-web-api-in-scalar)
  - [8. Read the messages in Scalar](#8-read-the-messages-in-scalar)
  - [9. Make a payment or a shipment fail](#9-make-a-payment-or-a-shipment-fail)
  - [10. Browse the catalog in EventCatalog](#10-browse-the-catalog-in-eventcatalog)
  - [11. Look at the purchase in Grafana](#11-look-at-the-purchase-in-grafana)
  - [12. Run the tests](#12-run-the-tests)
  - [13. Check what the agents answer in an exercise](#13-check-what-the-agents-answer-in-an-exercise)

## What you need

- The .NET 10 SDK.
- The [Aspire CLI](https://get.aspire.dev) (version matching `Aspire.Hosting.AppHost` in [Directory.Packages.props](../../Directory.Packages.props), currently 17.0.1), to start the shop with Aspire.
- Docker. Aspire starts PostgreSQL, Kafka, RabbitMQ, Grafana and the other tools in it. The tests start their servers in it too.
- PowerShell (`pwsh`), only to install the browser for the browser tests (step 12).

With Docker and no .NET SDK, you can run the shop from its Docker images (see [Start it with Docker only](#start-it-with-docker-only)). You can then follow steps 2 to 11.

Run all commands in this folder, `Sample/ECommerce`.

## 1. Start the application

```shell
dotnet run --project ECommerce.AppHost
```

[Aspire](https://aspire.dev) starts everything the shop needs, and the console prints the address of the Aspire dashboard. The dashboard lists every resource with its state, its logs and its links. The first start pulls the images, which takes a few minutes. You can also start the AppHost with `aspire run` from `Sample/ECommerce`, which uses [aspire.config.json](./aspire.config.json).

If building or starting the AppHost fails with `ASPIRE009` (for example, `Unrecognized command or argument 'setup'`), the Aspire CLI on your `PATH` is older than the Aspire packages the AppHost uses, and MSBuild's `dnx` fallback is not available on `PATH`. Install or update the Aspire CLI, verify it with `aspire --version`, and run the AppHost again:

```shell
# Linux / macOS
curl -sSL https://aspire.dev/install.sh | bash

# Windows (PowerShell)
irm https://aspire.dev/install.ps1 | iex
```

If you manage the .NET SDK with `dnvm` on Linux or macOS and want MSBuild's automatic `dnx` fallback to work as well, mark `dnx` executable and symlink it next to `dotnet` (for example, `chmod +x ~/.local/share/dnvm/dn/dnx && ln -sf ~/.local/share/dnvm/dn/dnx ~/.local/share/dnvm/dnx`).

Aspire runs the shop's four modules (shopping carts, orders, payments and shipments) as four applications, `carts`, `orders`, `payments` and `shipments`, with the `gateway` in front of them on port 8080. The gateway also serves a payment provider and a warehouse. Kafka carries the messages between the modules, and PostgreSQL keeps their events and the views of the events, with Marten. Next to them, Aspire starts Grafana LGTM, EventCatalog, the browser tools, the read-only MCP servers and the shopper, all described in [Start it with Docker only](#start-it-with-docker-only). Start with `-- --UseDevTools=false` to leave those out.

One setting changes that. Set it on the command line, for example `dotnet run --project ECommerce.AppHost -- --Parameters:messaging-bus=rabbitmq`:

| Setting | Values | Default |
| --- | --- | --- |
| `messaging-bus` | `kafka`, `rabbitmq` | `kafka` |

PostgreSQL and Kafka keep their data in Docker volumes between starts. If you ran an older version of the sample, its queues, tables and stored events have an older shape. Remove the volumes once in the Aspire dashboard or with `docker volume ls` and `docker volume rm`, or start once with `-- --UseVolumes=false`, which keeps no data.

When you stop the AppHost with Ctrl+C, Aspire stops the applications, the shopper and the dev-tool containers (Grafana, EventCatalog, pgweb, Kafbat UI and the MCP servers), while `postgres-db`, `kafka` and `rabbitmq` stay running so the next start is fast. Stop or remove those three containers in Docker (or with `docker rm -f`) when you want a clean slate.

The payment provider and the warehouse are *sandboxes*: small stand-ins for the real services, built into the shop. The sandbox payment provider shows a payment page like Stripe's and accepts Stripe's test card numbers. The sandbox warehouse has a page where you send packages and change the stock. They let you go through a whole purchase without an account at a real provider.

### Start it with Docker only

The workshop on event-driven architecture, with its exercises in the [workshop kit](./workshop/README.md), runs the sample from Docker images, so you don't need the .NET SDK:

```shell
docker compose -f docker/docker-compose.yml --profile workshop up
```

Compose pulls the applications' images from GitHub Container Registry and starts them with PostgreSQL as the event store and the views' database, Kafka as the bus, and Grafana LGTM. It also starts RabbitMQ and the browser tools:

| Tool | Address |
| --- | --- |
| The shop | <http://localhost:8080/shop> |
| Grafana | <http://localhost:3000> |
| EventCatalog | <http://localhost:3001> |
| Kafbat UI, for Kafka | <http://localhost:8090> |
| RabbitMQ management UI | <http://localhost:15672>, user `guest`, password `guest` |
| pgweb, for PostgreSQL | <http://localhost:8081> |

Aspire starts the same tools on the same ports.

pgweb opens the database read-only. On its **Query** tab, the **Template** menu loads saved queries: the events of one stream with their metadata, the events of one correlation id, the events of the latest purchase across the modules, the subscriptions' checkpoints and the views of one order. Each query shows the latest stream, correlation id or order, and its comment tells you where to put another id.

Compose also starts four read-only MCP servers, so an AI agent can read the same data: Grafana MCP, Postgres MCP Pro, Kafbat UI's MCP and the RabbitMQ MCP server. The sample ships their config for Claude Code (`.mcp.json`), Codex (`.codex/config.toml`), OpenCode (`opencode.json`) and Antigravity (`.agents/plugins/ecommerce-workshop/`), and instructions for the agent in `AGENTS.md`. The [workshop kit](./workshop/README.md#the-agent-and-its-mcp-servers) explains them.

To use RabbitMQ instead of Kafka, set `MESSAGING_BUS`:

```shell
MESSAGING_BUS=rabbitmq docker compose -f docker/docker-compose.yml --profile workshop up
```

Compose also starts the shopper: a program that buys in the shop, as a person does, through the shop's web API and the sandbox pages. About every 10 to 20 seconds a new customer buys something. One in 20 pays with a declined card, one in 20 buys the sold-out shoes and cancels, and one in 20 gets the package rejected, so the dashboards and the alerts have something to show. The shopper decides only its own customers' packages, so your own packages wait for you on the sandbox warehouse page.

To pick a scenario, set `WORKSHOP_SCENARIO` when you start:

```shell
WORKSHOP_SCENARIO=observability docker compose -f docker/docker-compose.yml --profile workshop up
```

A scenario switches on its faults and brings its named customers, who shop at fixed moments with fixed ids, so the faults happen the same way on every machine. The scenarios are `tools`, `observability`, `idempotency`, `delivery-guarantees`, `concurrency-and-consistency`, `ordering`, `compensation-and-deadlines`, `tests` and `incident-01` to `incident-06`. An unknown name stops the applications with the list of names. **Developer tools** › **Developer tools: scenario and faults**, at <http://localhost:8080/developer-tools>, shows the running scenario and the switches of the faults that an exercise turns on or off while the workshop runs. In `ordering`, on Kafka and RabbitMQ, it also has the switch "Two consumers per queue".

If a port is taken on your machine, set another one with its variable: `SHOP_PORT`, `GRAFANA_PORT`, `EVENTCATALOG_PORT`, `KAFBAT_UI_PORT`, `RABBITMQ_MANAGEMENT_PORT` and `PGWEB_PORT` for the browser tools, `POSTGRES_PORT`, `KAFKA_PORT`, `RABBITMQ_PORT`, `OTEL_GRPC_PORT` and `OTEL_HTTP_PORT` for the servers, and `GRAFANA_MCP_PORT`, `POSTGRES_MCP_PORT`, `POSTGRES_MCP_BRIDGE_PORT`, `KAFBAT_MCP_BRIDGE_PORT` and `RABBITMQ_MCP_PORT` for the MCP servers. If you change an MCP server's port, change it in your agent's config file too.

The image tag comes from [docker/.env](./docker/.env), where `ECOMMERCE_IMAGE_TAG=latest`. For a workshop, put a commit SHA there, so that everybody runs the same version. Compose pulls an image only if you don't have it yet. To get a newer `latest`, run `docker compose -f docker/docker-compose.yml --profile workshop pull`.

To build the images from your local code instead, with Docker only, run this before `up`:

```shell
docker compose -f docker/docker-compose.yml --profile workshop build
```

### Start the workshop setup from your code

With the .NET SDK, Aspire runs the applications from your local code next to the same services:

```shell
dotnet run --project ECommerce.AppHost --launch-profile workshop
```

The `workshop` launch profile runs the applications in the `Workshop` environment, as the Docker images do. Add `-- --Parameters:workshop-scenario=<name>` to pick a scenario, for example `dotnet run --project ECommerce.AppHost --launch-profile workshop -- --Parameters:workshop-scenario=observability`. Both ways use the same short deadlines, from each application's `appsettings.Workshop.json`, so a deadline passes within a session: a payment times out after 5 minutes, the provider holds the money for 10 minutes, a customer whose payment failed has 10 minutes to pay again, and the workers look for what is due every 15 seconds. Add `--Parameters:messaging-bus=rabbitmq` to use RabbitMQ. The shopper's log is in the Aspire dashboard, under the `shopper` resource.

To remove the services of the Docker-only way, run `docker compose -f docker/docker-compose.yml --profile workshop down`. Add `-v` to remove their data too.

### Start the applications one by one

Without Aspire, start PostgreSQL and Kafka with Docker Compose:

```shell
docker compose -f docker/docker-compose.yml --profile postgres --profile kafka up -d
```

Then start each application and the gateway, each in its own terminal:

```shell
dotnet run --project Carts/Carts.Api
dotnet run --project Orders/Orders.Api
dotnet run --project Payments/Payments.Api
dotnet run --project Shipments/Shipments.Api
dotnet run --project ECommerce.Gateway
```

Carts.Api listens on <http://localhost:5500>, Orders.Api on <http://localhost:5501>, Payments.Api on <http://localhost:5502>, Shipments.Api on <http://localhost:5503> and the gateway on <http://localhost:5504>, so the shop is at <http://localhost:5504/shop>. To use RabbitMQ instead of Kafka, start it too with `--profile rabbitmq`, and start each application with `Messaging__Bus=rabbitmq` set in its environment. To get Grafana, add `--profile otel`. This way has no EventCatalog: [step 10](#10-browse-the-catalog-in-eventcatalog) shows how to build it yourself.

## 2. Log in

Open <http://localhost:8080/shop>.

![The login page](./assets/howto/1-login.png)

Type any name and click **Log in**. There is no password. The shop gives you a new random customer id and keeps it, with your name, in a cookie. So when you come back in the same browser, you get the same cart and the same orders. The id says nothing about your name: if you log in with the same name in another browser, or after **Log out**, you are a new customer.

## 3. Add products to the cart

The shop opens the **Products** page. The header has links to your **Products**, **Cart** and **Orders**. **Developer tools** opens links to Grafana (step 11), Scalar for each module (steps 7 and 8), EventCatalog (step 10), the sandbox warehouse (step 6), the sandbox payments (step 9) and the page of the workshop's scenario and faults (step 1). The header also shows your name.

![The products page](./assets/howto/2-products.png)

Click **Add to cart** on two products. After each click, the shop shows your cart. To add the second product, go back to **Products**.

![The cart with two products](./assets/howto/3-cart.png)

## 4. Check out

Click **Check out**. The shop opens the **Order status** page of your new order.

![The order waits for the payment](./assets/howto/4-order-awaiting-payment.png)

The order shows **Awaiting payment**. In the moment between the click and this page, the modules have exchanged messages:

1. The shopping carts module recorded that you checked out and told the orders module.
2. The orders module placed the order.
3. The orders module asked the payments module for a payment, and asked the shipments module to set aside your products in the warehouse.
4. The warehouse set the products aside and answered.

The payment can't go further without you. Only you can enter your card details.

## 5. Pay on the payment provider's page

Click **Pay now**. The shop sends you to the payment provider's page. This is the sandbox page.

![The sandbox payment page](./assets/howto/5-sandbox-checkout.png)

Click the card number field and pick `4242 4242 4242 4242`, the test card that pays, or type it. Then click the **Pay** button, which shows the amount. You can leave the other fields empty.

To see a declined card, pick `4000 0000 0000 0002` instead. The page says the card was declined, and you can try again, as on Stripe's page.

## 6. Send the package and see the completed order

After the payment, the payment provider sends you back to the **Order status** page. The order shows **Processing**: it waits for the warehouse. Meanwhile:

1. The payment provider told the payments module that you authorized the payment. Authorized means that the provider keeps the amount for the shop, but doesn't charge you yet.
2. The payments module told the orders module. Because the products were already set aside, the order was confirmed.
3. The orders module asked the shipments module to send the products, and the shipments module asked the warehouse.

Open **Developer tools** › **Sandbox warehouse** in a new tab. Your package waits there:

![The sandbox warehouse page](./assets/howto/6-sandbox-warehouse.png)

Click **Send**. Go back to the order tab: the page updates by itself.

![The completed order](./assets/howto/6-order-completed.png)

The order shows **Completed**, with the carrier and the tracking number. After the package left, the orders module asked the payments module to charge you. The payment provider confirmed the charge, and the order completed. The shop charges only for what it sent.

The **Orders** page lists all your orders.

![The orders page](./assets/howto/7-orders.png)

## 7. Call the web API in Scalar

The shop pages call the same code as the web API. Each module serves [Scalar](https://scalar.com/) through the gateway: <http://localhost:8080/carts/scalar/>, <http://localhost:8080/orders/scalar/>, <http://localhost:8080/payments/scalar/> and <http://localhost:8080/shipments/scalar/>. Open the orders one.

![Scalar with the orders' web API](./assets/howto/8-scalar-web-api.png)

Each module has its own OpenAPI document: a file that lists the module's endpoints, what they take and what they return. Scalar opens it as "orders: web API"; the document picker at the top switches between the module's documents. To call an endpoint:

1. Open it and click **Test Request**.
2. For `customerId`, use your customer id. It is the part after `/customers/` in the address of any shop page.
3. Click **Send**.

For example, `GET /customers/{customerId}/orders` returns the orders that you placed in the shop.

## 8. Read the messages in Scalar

The modules talk through messages, which have no URLs to call. A module publishes its messages on named *channels*, such as `payments-internal`, and other modules receive them from there. An AsyncAPI document describes them: each channel, the messages on it, which module sends or receives them, and what each message means. Each application writes its document from its code, and Scalar shows it. [Documenting the messages](./README.md#documenting-the-messages) explains both. In Scalar for orders, pick "orders: messages" in the document picker.

![Scalar with the orders' messages](./assets/howto/9-scalar-messages.png)

Each module has its own document, at `/carts/asyncapi/shopping_carts.json`, `/orders/asyncapi/orders.json`, `/payments/asyncapi/payments.json` and `/shipments/asyncapi/shipments.json`.

Each module's web API also has `POST /messages`, which sends a message to the module's message bus. Its body has the message's `type`, as the messages document names it, and its `payload`. The optional `correlationId`, `causationId` and `customerId` headers set the ids that the message carries. The module handles it like any other message. The next step uses it.

## 9. Make a payment or a shipment fail

In a real shop, a payment fails when the customer doesn't pay in time. In the sample, that time is 24 hours, or 5 minutes with the workshop setup. You can make it happen at once, by sending the message that the payments module sends itself when the time runs out.

1. Add a product to the cart and check out, but don't pay.
2. Copy the order's id from the address of the **Order status** page: the part after `/orders/`. It looks like `b7313efd-c0b2-3d42-bdf9-3eb4c7a5c2af-1`. The payment has the same id.
3. Open Scalar for payments, as in [step 7](#7-call-the-web-api-in-scalar), and open `POST /messages`.
4. Send this body, with `paymentId` set to `urn:ecommerce:payment:` followed by the order's id, and `timedOutAt` set to a date at least 24 hours later than now. The payment ignores a time-out that comes before its deadline.

   ```json
   {
     "type": "Payments.Messaging.TimeOutPayment",
     "payload": {
       "paymentId": "urn:ecommerce:payment:<order id>",
       "timedOutAt": "<a date 24 hours from now, such as 2030-01-01T00:00:00Z>"
     }
   }
   ```

Reload the **Order status** page. The order now shows **Payment failed** and offers **Retry payment**. The order keeps your products set aside and waits for you to pay again.

You can make a shipment fail on the sandbox warehouse page:

- **Out of stock.** Add **Limited edition trail shoes** to the cart and check out. The warehouse doesn't have them, so the order shows **Out of stock** and offers only **Cancel order**. To try it with another product, click **Mark out of stock** next to it on the warehouse page.
- **Rejected.** Pay for an order, then click **Reject** next to its package. The order is canceled: the payments module releases the money it held, and the shipments module puts the products back.

Each sandbox can also fail for one payment or one shipment. Below the packages, the warehouse page lists every stock check and fulfillment request that the shop sent, per shipment, with a switch for each fault: **StockCheckFails** fails the shipment's stock check, **Unreachable** fails its fulfillment request, and **TooLongTrackingNumbers** sends the package with a tracking number longer than the shop accepts. A fault acts on the next request: check out, switch on **Unreachable** for the shipment, then pay, and the warehouse never gets the package. **Developer tools** › **Sandbox payments** lists every call that the shop made to the payment provider, per payment, such as `capture:200`, with three faults: **Unreachable** fails all of the payment's calls, **RefuseEverythingAfterAuthorizing** fails the capture, the cancel and the expiry, and **RefuseTheFirstCapture** fails the next capture only. Click the same button again to switch the fault off.

## 10. Browse the catalog in EventCatalog

EventCatalog builds a website from the OpenAPI and AsyncAPI documents. Aspire and the Docker-only way serve the published image of it on <http://localhost:3001>. To build and open it yourself, run:

```shell
dotnet run --project ECommerce.EventCatalog
cd eventcatalog
npm install
npm run build
npm run preview
```

The first command starts each application in memory, saves its documents to [eventcatalog/specs](./eventcatalog/specs/) and runs `npm run generate`, which writes the catalog's pages from them. `npm run preview` serves the catalog on <http://localhost:3001>. The first run downloads the catalog's packages, which takes a few minutes.

![The catalog's home page](./assets/howto/10-eventcatalog-home.png)

The catalog shows the E-Commerce domain with four subdomains, one for each module. Each subdomain is a bounded context. **Domains** › **E-Commerce** › **Diagrams** › **Context map** is the context map: the contexts and the two outside systems, with the pattern on each side of every relationship. The E-Commerce page explains the patterns. **Top level diagrams** › **System Context Diagram** draws the same contexts as systems, with the customer who uses them.

![The context map in the catalog](./assets/howto/16-eventcatalog-context-map.png)

The domain's **Diagram** draws the messages between the contexts, from the documents. **Flows** › **Purchase** walks through the purchase step by step, with what the shop undoes when a step fails. Each subdomain also has its dictionary of terms, under **Ubiquitous language**, and a page for its aggregate, such as **Order**, with its state and its state diagram.

![The domain diagram in the catalog](./assets/howto/17-eventcatalog-domain-diagram.png)

Each module is a service in its subdomain. A service page shows what the module receives and sends, and which team owns it.

![The Payments service in the catalog](./assets/howto/11-eventcatalog-service.png)

**Discover** lists all commands, events and queries. For each event, it shows which module produces it and which consumes it.

![The events in the catalog](./assets/howto/12-eventcatalog-events.png)

## 11. Look at the purchase in Grafana

The applications report what they do as *traces*, *metrics* and *logs*. A trace follows one request through every module, as a tree of *spans*: one span for each step, with the time it took. Metrics count and time what happens. Logs are the applications' log lines. [Seeing what happens](./README.md#seeing-what-happens-traces-metrics-and-logs) explains them.

Aspire and the Docker-only way run Grafana LGTM: Grafana, with Tempo for the traces, Prometheus for the metrics and Loki for the logs. After a purchase, open Grafana at <http://localhost:3000>. It needs no login. If Grafana doesn't run, the shop works the same.

Under Aspire, the applications send the same traces, metrics and logs to both Grafana LGTM (Tempo, Loki and Prometheus, unless started with `-- --UseDevTools=false`) and the Aspire dashboard. Open the dashboard address printed in the terminal when the AppHost starts (by default `https://localhost:17004`, or `http://localhost:15060` with `--launch-profile workshop`, with its login token):

- **Resources** and **Console** show each app and container's state, links and live console output, including the `shopper` log.
- **Traces** lists every trace, with the same spans as Tempo. Filter by resource, such as `orders`, search by span name or attribute (such as `PlaceOrder`, `Order-<order id>`, `customerId` or `correlationId`), click a trace to inspect its span tree and attributes, or jump to its logs.
- **Structured logs** lists the log lines of all applications, with their `traceId` and `correlationId`. Filter by resource and level, search for text such as `Subscription` or a `customerId`, and click a log line's trace id to open its trace.
- **Metrics** shows each application's metrics. Pick a resource, such as `orders`, then the `eventsourcing.net` meter: it holds the business metrics, such as `ecommerce.order.revenue`, `ecommerce.order.lead.time`, `ecommerce.orders.in.progress` and `ecommerce.orders.awaiting.payment`, and the metrics of the commands, the message handlers, the dead letters and the subscriptions' lag. Marten's own metrics are under the `Marten` meter.

The dashboard keeps what it gets in memory only, and it has no dashboards across applications and no alert rules. Grafana has both, so the rest of this step uses Grafana.

### Find the purchase's traces

A purchase has two traces: one from **Check out** and one from **Pay now**, because each click is a new HTTP request. Open **Explore**, choose the **Tempo** data source and search with TraceQL. `{ span.eventdriven.command.type = "PlaceOrder" }` finds the orders placed, and `{ span.eventdriven.stream.name = "Order-<order id>" }` finds both traces of one order.

Open the trace of the checkout. It goes from the HTTP request through every module:

- each `handle ...` span handles one message. Its `messaging.message.id` says which message it was, `messaging.message.correlation_id` which request it came from, and `messaging.message.causation_id` which message caused it;
- inside it, a `command.handle` span shows the command (`eventdriven.command.type`), the stream, the stream's versions before and after, and the events it appended;
- the `eventStore.readStream` and `eventStore.appendToStream` spans show each read and append.

To see the log lines of a span, open its **Logs**, or choose the **Loki** data source in **Explore**. Each application logs under its own service name: `carts`, `orders`, `payments`, `shipments` and `gateway`. Each log line has the `traceId` of its span and the `correlationId` of its request.

### Read the dashboards

Open **Dashboards**. Three dashboards come with the sample, and each chart links to its traces in Tempo.

**Purchases** counts what customers do and what goes wrong, from the events that the modules append: the orders placed, completed, canceled and closed unpaid, and the payments and shipments. Under **Watch out**, it shows the failed commands, append conflicts, timeouts, dead letters and failed message handlers. **Dead letters** and **Failed message handlers** show "No data" until a message fails.

![The Purchases dashboard](./assets/howto/13-grafana-purchases.png)

Scroll down to **Business**. It shows the numbers a shop owner asks about: how many checkouts became orders, how many orders got paid, how many payments failed, how many reservations found a product out of stock, the revenue and the average order value, how many orders are still running or wait for the customer to pay again, and how long an order takes to be paid, sent and completed.

![The Business row of the Purchases dashboard](./assets/howto/18-grafana-business.png)

**Commands and event store** shows how the command handlers and the event store work: the commands by type and status, their latency, the reads and appends of the event store, and how far each subscription is behind the appends. It has the same shape as Emmett's dashboard.

![The Commands and event store dashboard](./assets/howto/14-grafana-commands-and-event-store.png)

**Purchase flow** shows the messages published, handled and failed in each channel, and the dead letters.

![The Purchase flow dashboard](./assets/howto/15-grafana-purchase-flow.png)

### See the alert rules

Open **Alerting** › **Alert rules** and choose **List**. The folder **E-Commerce** holds the sample's eight rules. Each says what it watches, such as **Capture failed**: a package left the warehouse, but the provider refused to charge. A rule shows **Normal** while what it watches doesn't happen. **Capture failed**, **Money lost** and **Dead letters** fire at once, because each of them means one customer or one message needs a person. The other rules show **Pending** first and fire only when what they watch stays bad: a rate for 2 or 5 minutes, or, for **Views falling behind**, a subscription's lag for 1 minute. A single slow moment doesn't do that. The [alerts table](./README.md#seeing-what-happens-traces-metrics-and-logs) in the README lists when each one fires.

![The alert rules](./assets/howto/19-grafana-alert-rules.png)

To see one fire, time out five payments as in [step 9](#9-make-a-payment-or-a-shipment-fail), within 15 minutes. **Payments failing** counts the payments that timed out, failed to capture or expired. It needs at least five payments in the last 15 minutes, with more than 20% of them failed. Then it shows **Pending**, and after 5 more minutes **Firing**.

## 12. Run the tests

```shell
dotnet test --solution ECommerce.slnx
```

The tests of the web API and the business logic run each application in the test process. The tests of the Kafka, RabbitMQ and PostgreSQL implementations, and the tests that run a purchase on real servers, use the repository's Docker Compose services when they run, and start their own servers with Testcontainers when they don't. The same goes for Grafana LGTM: when the Docker Compose one runs, the tests send their traces, logs and metrics to it, so you can look at a test run there. To run one project, use `dotnet test --project`, such as `dotnet test --project Orders/Orders.Api.Tests`.

The browser tests in ECommerce.Tests start the applications and go through the purchase above in Chromium. Install it once, after the first build:

```shell
pwsh ECommerce.Tests/bin/Debug/net10.0/playwright.ps1 install --with-deps chromium
```

One of them shops on Kafka and PostgreSQL, where the views catch up after the writes. It checks that the pages never show an error while they wait, that the order page updates in place until the order is completed, and that the purchase reaches Grafana as one trace, as metrics and as logs.

```shell
dotnet test --project ECommerce.AppHost.Tests
```

These tests start the shop with the Aspire AppHost, once on Kafka and once on RabbitMQ, and go through the purchase on it. The purchase tests start only the shop, the dashboard tests start the shop with Grafana, and the health, link and saved-query tests start Grafana, the browser tools and the shopper too. They reuse the AppHost's containers between runs and are marked `SkipCI`, as they take several minutes.

```shell
dotnet test --project ECommerce.WorkshopKit.Tests
```

These tests check the workshop kit: the Compose file, the agent configs, the links in the docs and, in the tests marked `SkipCI`, [the Docker-only](#start-it-with-docker-only) way in. Those build the images, start the workshop on Kafka and on RabbitMQ, buys through the shop, and check that the shop, the browser tools and the MCP servers answer. They use their own Compose projects, so the services you run stay as they are. They take several minutes.

```shell
cd eventcatalog
npx playwright install chromium
npm test
```

This builds the catalog and checks it in Chromium: each service lists what it sends and receives and shows its team, the listings have every command, event and query, and the browser reports no errors.

The screenshots in this guide come from the same tests. To take them again, run:

```shell
SCREENSHOTS_DIR=$PWD/assets/howto dotnet test --project ECommerce.Tests -- --filter-class '*ShopInBrowserTests' --filter-class '*ShopTelemetryInBrowserTests'
(cd eventcatalog && SCREENSHOTS_DIR=$PWD/../assets/howto npm test)
```

## 13. Check what the agents answer in an exercise

For trainers: before a workshop, or after changing an exercise, check what Claude Code and Codex answer to its "Ask the agent" questions against a running workshop. In Claude Code or OpenCode, opened in this folder, run:

```text
/check-exercise e02_integration
```

The command starts the exercise's scenario in its own Compose project, `workshop-check`, on fresh volumes, so your own data stays as it is. It asks both agents the README's questions word for word, each with only the agent config this folder ships, lists every MCP call behind each answer next to the facts that the exercise's `SOLUTION.md` lists under "Check its answer against these facts", and checks each claim against the running workshop and those facts. For a new or changed exercise, it also lets Claude Code play an attendee who does the tasks without a browser and reports where the README gave the answer away, left it guessing or linked the wrong line. A wrong answer becomes one more fact in that list, with the call that shows it; a question the agents can't answer becomes a fix in the README or in `AGENTS.md`.

The command never starts on its own: the model can't call it, only you can. In a session started in this folder, Claude Code, Codex, OpenCode and Antigravity can't read the exercises' `SOLUTION.md` files or `ECommerce.Workshop/Scenarios.cs`: `.claude/settings.json`, `.codex/config.toml`, `opencode.json` and `.agents/plugins/ecommerce-workshop/hooks.json` deny it, so an attendee's agent can't spoil the exercises. To change them, start the agent at the repository root. Its scripts are in [.agents/check-exercise](./.agents/check-exercise/), and you can run them directly, such as `node .agents/check-exercise/ask.ts e02_integration --customer <customer id>`. Codex has no project commands, so the scripts ask it from the command line. Run their tests with `node --test .agents/check-exercise/*.spec.ts`.
