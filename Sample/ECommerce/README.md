[<img src="https://img.shields.io/badge/LinkedIn-0077B5?style=for-the-badge&logo=linkedin&logoColor=white" height="20px" />](https://www.linkedin.com/in/oskardudycz/) [![Github Sponsors](https://img.shields.io/static/v1?label=Sponsor&message=%E2%9D%A4&logo=GitHub&link=https://github.com/sponsors/oskardudycz/)](https://github.com/sponsors/oskardudycz/) [![blog](https://img.shields.io/badge/blog-event--driven.io-brightgreen)](https://event-driven.io/?utm_source=event_sourcing_net) [![blog](https://img.shields.io/badge/%F0%9F%9A%80-Architecture%20Weekly-important)](https://www.architecture-weekly.com/?utm_source=event_sourcing_net)

# Distributed process with compensation: an online shop with Event Sourcing

- [Distributed process with compensation: an online shop with Event Sourcing](#distributed-process-with-compensation-an-online-shop-with-event-sourcing)
  - [Cross-module processes with compensation](#cross-module-processes-with-compensation)
    - [A purchase, from the customer's side](#a-purchase-from-the-customers-side)
    - [Reserve first, charge last](#reserve-first-charge-last)
    - [Where the steps come from](#where-the-steps-come-from)
    - [The whole purchase](#the-whole-purchase)
    - [The order decides, the saga only translates](#the-order-decides-the-saga-only-translates)
    - [When a step fails](#when-a-step-fails)
    - [Messages between modules](#messages-between-modules)
    - [Delivering messages reliably](#delivering-messages-reliably)
    - [The payment provider and the fulfillment service](#the-payment-provider-and-the-fulfillment-service)
    - [The web API and the shop](#the-web-api-and-the-shop)
    - [Running the sample](#running-the-sample)
    - [Breaking it on purpose: faults, scenarios and the shopper](#breaking-it-on-purpose-faults-scenarios-and-the-shopper)
    - [Testing the application](#testing-the-application)
    - [Seeing what happens: traces, metrics and logs](#seeing-what-happens-traces-metrics-and-logs)
    - [Documenting the messages](#documenting-the-messages)
    - [Where the code lives](#where-the-code-lives)
    - [What this sample doesn't cover](#what-this-sample-doesnt-cover)

This sample shows how to handle distributed processes with Event Sourcing. For more background, check my articles [Saga and Process Manager - distributed processes in practice](https://event-driven.io/en/saga_process_manager_distributed_transactions?utm_source=event_sourcing_net) and [No, it can never happen!](https://event-driven.io/en/no_it_can_never_happen/?utm_source=event_sourcing_net). It is the .NET port of the [JVM e-commerce sample](https://github.com/oskardudycz/EventSourcing.JVM/tree/main/samples/e-commerce): the same shop, the same messages and the same web API.

An event-driven distributed process accepts that one transaction across modules and databases, a *two-phase commit*, is not possible. Instead of one big transaction, it runs a sequence of _microtransactions_. Each operation is handled by the module that's the source of truth and can make autonomous decisions. An event recorded and published in the system starts the process, e.g. shopping cart checked out. Then another module can subscribe to it and take it from there. It knows what should be the next operation, e.g. initiating the order process. It sends a command that is handled, and business logic creates another event. This event is the trigger for the next step of the workflow. Such _lasagne_ of event/command/event/command continues until the process is finished (with success or failure).

![lasagne](https://raw.githubusercontent.com/oskardudycz/EventSourcing.JVM/main/samples/e-commerce/assets/lasagne.png)

The sample shows:

- a purchase in an online shop, where a later step can fail after earlier steps have finished, and the finished steps have to be undone;
- how modules, each running as its own application, send each other commands and events, and why each module keeps the events it shares apart from its own;
- how to deliver messages without losing them when an application crashes, and without breaking anything when a message arrives twice;
- a web API and shop pages that read views updated after each write, and that don't show the customer an error while a view catches up;
- how to test the whole shop from the outside, through its web API, its messages and its pages;
- how to follow one purchase across the modules with traces, metrics and logs, and how to watch the shop with dashboards and alerts;
- how to document the messages, so that other teams can find and use them.

To try the purchase yourself, follow [HOWTO.md](./HOWTO.md). It takes you through the shop, the web API, the messages, the catalog and Grafana, step by step.

## Cross-module processes with compensation

The [group checkout of hotel guests](../HotelManagement/README.md) undoes nothing. If the checkout of one guest fails, the other checkouts stay done, and you can run the group checkout again after you fix the problem. A purchase can't work that way. If the shop can't send the goods, it has to cancel the customer's payment. If the customer doesn't pay, the shop has to put the goods it set aside back on sale. Undoing the steps that already happened is called *compensation*.

The e-commerce sample shows such a process. One purchase goes through four modules: [shopping carts](./Carts/Carts/), [orders](./Orders/Orders/), [payments](./Payments/Payments/) and [shipments](./Shipments/Shipments/). Each module runs as its own application ([Carts.Api](./Carts/Carts.Api/), [Orders.Api](./Orders/Orders.Api/), [Payments.Api](./Payments/Payments.Api/) and [Shipments.Api](./Shipments/Shipments.Api/)), has its own data, and the modules talk only through messages. The only exception is the payment page: Orders.Api asks Payments.Api for it over HTTP while the customer waits, as described in [The payment provider and the fulfillment service](#the-payment-provider-and-the-fulfillment-service).

A message is a command or an event. A *command* asks a module to do something, such as `CapturePayment`. The module decides, and it can ignore the command. An *event* records something that already happened, such as `PaymentCaptured`. Each module takes its commands through its *facade*: one class, such as `PaymentFacade`, with one `Handle` method for each command.

The modules use Event Sourcing: they store every change as an event, in an *event store*, instead of storing the current state. Each application keeps its events in PostgreSQL through [Marten](https://martendb.io/). A module keeps its business rules in a *decider*, such as `OrderDecider` or `PaymentDecider`: a function that takes a command and the current state, checks the rules and returns the new events. The state is an immutable *entity*, such as `Order` or `Payment`, and its `Evolve` function applies one event to it. Each entity's events form one *stream*, an ordered list, and adding events to it is called *appending*. To handle the next command, a [CommandHandler](../../Core.Marten/Commands/CommandHandler.cs) reads the stream, rebuilds the entity's state from its events with `Evolve`, calls the decider and appends the events that the decider returns.

### A purchase, from the customer's side

The customer logs in, adds products to the cart and clicks **Check out**. The shop shows the new order, which waits for the payment.

The customer clicks **Pay now**, and the shop sends them to the payment provider's page, as Stripe or Adyen do. In the sample, a *sandbox* plays the payment provider: a small stand-in, built into the Payments application, that shows a page like Stripe's and accepts Stripe's test cards.

After the payment, the provider sends the customer back to the shop, and the order shows **Processing**: it waits for the warehouse. A second sandbox, built into the Shipments application, plays the warehouse, with its own page, where a person sends the package or rejects it, and marks products out of stock.

Once the package is sent, the customer is charged, and the order page updates to **Completed**, with a carrier and a tracking number.

The customer saw three pages. Behind them, more than fifteen messages went between the modules: the cart told the orders module about the checkout, the orders module asked the payments module for a payment and the shipments module for the products, each of them answered, and so on until the order completed. The rest of this part explains those messages: what they are, why the process needs each of them, and how the modules handle them when something fails.

### Reserve first, charge last

A purchase needs two things: the customer's money and the goods. They are in two separate systems: the money at the payment provider, the goods in the warehouse. No single transaction covers both. So the shop can't take both at once, and if one step fails, nothing undoes the other step automatically.

Shops solve this in two steps. First, they reserve both, without taking either:

- the customer *authorizes* the payment on the provider's page. The provider checks that the customer can pay and keeps the amount for the shop, but doesn't charge the customer yet;
- the warehouse *reserves* the products: it sets them aside for the order, so that nobody else can buy them.

Only when both reservations are in place does the shop take what it reserved: the warehouse sends the package, and the shop *charges* the customer. The payment providers call the charge a *capture*.

```
authorize the payment ──┐
                        ├──> both reserved ──> send the package ──> charge the customer
reserve the products  ──┘
```

The two reservations end differently. An authorization lasts only for a limited time. For online card payments, [Stripe](https://docs.stripe.com/payments/place-a-hold-on-a-payment-method) keeps an authorization for 7 days on the major card networks. If it expires before the capture, the funds are released and the payment becomes `canceled`. So the customer is never charged for an order that the shop forgot. For the shop, the expiry is a deadline: it has to charge before it. The reserved products have no timer. Shopify calls them **committed**: "units that are part of a placed order but aren't yet fulfilled". They stay committed until the order ships or is canceled.

The charge comes last on purpose. Shops that sell physical goods charge when the goods leave, not when the order is placed: Amazon charges the card when the item ships, and Shopify can charge when the order is fulfilled, that is, sent. So the customer is never charged for something that didn't ship. And an order that fails before the package leaves only has to release its two reservations. Nobody was charged, so there is nothing to refund. A payment that fails after the package left is a different case, described in [When a step fails](#when-a-step-fails).

### Where the steps come from

The names in the sample come from the providers' own documentation. Each command matches an operation of a real provider, or a *webhook*: an HTTP call from the provider to the shop, and each state is one that a provider reports, so you can compare the diagrams below with their docs. The sources are collected in [real-world-flow.md](https://github.com/oskardudycz/EventSourcing.JVM/blob/0231ccc18ee3bf72fd9751a49bc6c34638ec665b/samples/e-commerce/plans/saga-and-outbox/real-world-flow.md).

**The cart.** The workshops in this repository start a cart with an `OpenShoppingCart` command. Real shops have no such step: in Shopify, WooCommerce, Amazon and Allegro, the first "Add to cart" starts the cart, so the first event in a cart's stream is `ProductItemAddedToShoppingCart`. The sample assumes that the customer is logged in, as on Allegro, where buying needs an account. Each cart is a short stream, named by the cart's id, `urn:ecommerce:cart:{customerId}-{n}`. A customer has at most one open cart, and the first product after a checkout starts cart `n + 1`. The [CustomerShoppingCarts](./Carts/Carts/CurrentCart/CustomerShoppingCarts.cs) *projection* knows which cart is the current one. A projection is a read model, like a table kept for queries, that a module builds from its events and updates with each new one. This README also calls it a *view*. If two requests start the same new cart, the slower append finds the stream already there. It then retries, as described in [The order decides, the saga only translates](#the-order-decides-the-saga-only-translates), and adds the product to the cart that the other request started.

The customer chooses a product and a quantity, never a price. The price list gives the price when the product first enters the cart, and a later add of the same product keeps the line's price. The cart does not promise that price. Amazon's [cart](https://us.amazon.com/gp/cart/view.html) "reflects each item's most recent price", and Shopify's checkout can say ["Prices for these items have changed and are updated in your cart"](https://community.shopify.com/t/prices-for-these-items-have-changed-and-are-updated-in-your-cart/284837). So `CheckOutShoppingCart` reads the current prices. If one changed, the cart records `ProductItemPriceChanged` and stays open. Each change gives the cart a new version, and a checkout carries the version that the customer saw. So after a price change, the customer has to look at the new prices and check out again. If no price changed, the cart records `ShoppingCartCheckedOut`. The name is the one the shops use: "Proceed to checkout" on Amazon and WooCommerce, "Check out" on Shopify, "Go to checkout" on Allegro. No shop has a "cancel cart" action, so the sample has none: a customer leaves the cart, and nothing happens. The sample's price list, [RandomProductPriceCalculator](./Carts/Carts/Pricing/RandomProductPriceCalculator.cs), draws a random price for each product the first time it is asked and keeps it while Carts.Api runs, so a price changes only when Carts.Api restarts.

A price can still change between the check and the append. The shops accept that: the price at the click is the price of the order. On Allegro, [the price stays as it was when the customer clicked "Buy now"](https://spolecznosc.allegro.pl/t5/dyskusje-kupuj%C4%85cych/pytanie/m-p/705830). Amazon handles a wrong price after the order, by its [terms of sale](https://www.pinsentmasons.com/out-law/guides/amazons-pricing-error): it may contact the buyer or cancel. Locking the price list during checkout would need one transaction across pricing and the cart, which is the two-phase commit this sample avoids.

**The payment.** Payment providers keep authorizing and charging as two separate steps. Stripe calls this [place a hold on a payment method](https://docs.stripe.com/payments/place-a-hold-on-a-payment-method) and switches it on with `capture_method: manual`. Adyen calls the second step [capture](https://docs.adyen.com/online-payments/capture) and supports delaying it. Both let the shop cancel an authorized payment before the customer is charged: Stripe calls it canceling the PaymentIntent, its object for one payment, and this sample calls it `CancelPayment`. Stripe's payment page for one payment is a *Checkout Session*, described in **The payment page** below.

```mermaid
stateDiagram-v2
    [*] --> Pending: AuthorizePayment
    Pending --> Pending: CreateCheckoutSession (the customer opens the payment page)
    Pending --> Authorized: ConfirmPaymentAuthorization
    Pending --> Failed: TimeOutPayment
    Authorized --> CaptureRequested: CapturePayment
    Authorized --> Canceled: CancelPayment
    Authorized --> Failed: ExpirePaymentAuthorization
    CaptureRequested --> Captured: ConfirmPaymentCapture
    CaptureRequested --> Failed: FailPaymentCapture
    Captured --> [*]
    Canceled --> [*]
    Failed --> [*]
```

| Ours | Stripe | Adyen |
|---|---|---|
| `CreateCheckoutSession` | create a Checkout Session with `capture_method: manual` | create a payment session |
| `ConfirmPaymentAuthorization` | the `payment_intent.amount_capturable_updated` webhook, with `capture_before` | the `AUTHORISATION` webhook |
| `TimeOutPayment` | expire the Checkout Session | no such operation |
| `CapturePayment` | capture the PaymentIntent | capture |
| `CancelPayment` | cancel the PaymentIntent | cancel |
| `ExpirePaymentAuthorization` | the authorization lapses and the funds are released | the transaction expires |

There's no single answer to how long an authorization lasts. Stripe lists around 7 days for online card payments, and [Adyen's table for each card network](https://docs.adyen.com/online-payments/adjust-authorisation) shows the spread: Mastercard 7 days for a final authorization and 30 for a pre-authorization, Visa 5 to 30 depending on the kind of shop, JCB up to a year. That's why the provider's answer brings the deadline, Stripe's `capture_before`, and `CaptureBefore` travels on the event. The payments module records the deadline that the provider gave, instead of a number that isn't true for every card.

**The payment page.** Only the customer can authorize a payment: with 3-D Secure (an extra confirmation of a card payment), BLIK (a Polish mobile payment code) or a transfer, on the provider's own page. When the customer clicks "Pay", the shop asks the provider for a payment page and sends the customer there with an HTTP 303 redirect: Stripe's [Checkout Session](https://docs.stripe.com/checkout/quickstart), Adyen's payment session, PayPal's order with its `payer-action` link. The provider sends the customer back to the shop's page, but that return decides nothing. Stripe says ["you can't rely on triggering fulfillment only from your checkout landing page"](https://docs.stripe.com/checkout/fulfillment?ui=full-page), because the customer can lose the connection before the page loads. The outcome comes in a webhook.

Allegro shows how that looks to the customer. After "Buy and pay", Allegro [redirects the customer to a page where the payment is completed](https://allegro.pl/pomoc/dla-kupujacych/przelew-bankowy/jak-zaplacic-za-przedmiot-kupiony-na-allegro-YLKol7RVxI0). Back on Allegro, "My purchases" shows "Your payment is being processed" until the payment is settled. A customer who closes the page without paying can cancel the payment, and the purchase is then marked unpaid. "Pay" pays it later, and "Retry payment" retries a failed payment.

The sample follows Stripe. `AuthorizePayment` only records that the payment waits for the customer. "Pay now" on the order status page goes to Orders.Api, which asks Payments.Api for a Checkout Session (`POST /payments/{paymentId}/checkout-session`). Payments.Api calls `PaymentFacade.CreateCheckoutSession`: the payments module asks the provider for a Checkout Session that expires in 30 minutes, and records `CheckoutSessionCreated` with the session's URL and expiry. A second click before the expiry gets the same page, so one payment can never be authorized twice. After the expiry, the next click creates a new session for the same payment, as Stripe's recovery link for an expired session does. A new payment comes only from "Retry payment". The provider's webhook answers with `ConfirmPaymentAuthorization`, carrying `CaptureBefore`. A declined card is not an answer: Stripe's page shows the decline, and the customer tries again on the same page. A customer who never pays is timed out when the time for the payment runs out (`TimesOutAt`, 24 hours in the running application, `Payments:Validity`).

**The products.** The cart reserves nothing: on Allegro, putting a product in the cart [does not reserve it](https://spolecznosc.allegro.pl/t5/dyskusje-kupuj%C4%85cych/zmiana-cen-po-dodaniu-do-koszyka/td-p/657648). Placing the order reserves the products. Shopify's [inventory states](https://help.shopify.com/en/manual/products/inventory/managing-inventory-quantities/inventory-states) separate *available* from *committed*, and placing an order moves units from one to the other. WooCommerce [creates the order when the customer clicks "Place order"](https://wordpress.org/support/?p=10149006), before the payment, and reserves its products. WooCommerce's "Hold stock (minutes)" is a timer on the unpaid order: [when it runs out, the order is canceled and the products go back on sale](https://www.businessbloomer.com/woocommerce-automatically-cancel-orders/). The sample does the same with the order's `DueAt`: an order still unpaid at that date is canceled, and its products are released.

Sending the package is a request to a fulfillment service, the company that runs the warehouse, which answers later. Shopify's [fulfillment request](https://help.shopify.com/en/manual/fulfillment/fulfilling-orders/app-fulfillment) is accepted or rejected by the service. This sample has no merchant step after a rejection, so a rejected request cancels the order.

```mermaid
stateDiagram-v2
    [*] --> Reserved: ReserveStock
    [*] --> ProductsOutOfStock: ReserveStock (not everything is available)
    Reserved --> FulfillmentRequested: RequestFulfillment (only once the order is confirmed)
    Reserved --> Released: ReleaseStock
    FulfillmentRequested --> Sent: ConfirmPackageSent
    FulfillmentRequested --> FulfillmentRejected: RejectFulfillment
    FulfillmentRequested --> Released: ReleaseStock
    FulfillmentRejected --> Released: ReleaseStock
    Sent --> Delivered: DeliverPackage
    Delivered --> [*]
    Released --> [*]
    ProductsOutOfStock --> [*]
```

Both diagrams have the same shape: a reservation, a step that takes what was reserved, and a way to release the reservation.

### The whole purchase

The diagram below shows the messages of one purchase. `OrderSaga`, in the orders module, connects the modules: it reacts to events and sends commands. *External* marks an event that a module publishes for the other modules, and *internal* an event that stays in its module, as described in [Internal and external events](#internal-and-external-events).

```mermaid
sequenceDiagram
    participant Customer
    participant Cart as ShoppingCarts
    participant Process as OrderSaga
    participant Order as Orders
    participant Pay as Payments
    participant Ship as Shipments

    Customer->>Cart: CheckOutShoppingCart
    Cart->>Process: ShoppingCartCheckedOut (external)
    Process->>Order: PlaceOrder
    Order->>Process: OrderPlaced (internal)

    par payment
        Process->>Pay: AuthorizePayment
        Customer->>Order: "Pay now" on the order status page
        Order->>Pay: CreateCheckoutSession (HTTP)
        Order-->>Customer: 303 to the provider's payment page
        Note over Customer: pays on the provider's page, then comes back to the order status page
        Pay->>Pay: the provider's webhook answers with ConfirmPaymentAuthorization
        Pay->>Process: PaymentAuthorized (external)
        Process->>Order: RecordOrderPaymentAuthorization
    and products
        Process->>Ship: ReserveStock
        Ship->>Process: StockReserved (external)
        Process->>Order: RecordOrderStockReservation
    end

    Note over Order: the second reservation to arrive confirms the order
    Order->>Process: OrderConfirmed (internal, carries the paymentId and the shipmentId)

    Process->>Ship: RequestFulfillment
    Ship->>Ship: the fulfillment service answers with ConfirmPackageSent
    Ship->>Process: PackageWasSent (external, carries the carrier and the tracking number)
    Process->>Order: RecordOrderPackageSent
    Order->>Process: OrderPaymentDue (internal, carries the paymentId)
    Process->>Pay: CapturePayment
    Pay->>Pay: the provider confirms the charge
    Pay->>Process: PaymentCaptured (external)
    Process->>Order: RecordOrderPaymentCapture

    Note over Order: sent and charged, so the order completes
```

The order completes once the package was sent and the customer was charged, which is what Shopify and commercetools call fulfilled and paid. Neither waits for the delivery. The shipment still records `PackageWasDelivered`, but nothing outside it reacts. The goods move before the money does: `RecordPaymentCapture` acts only once the package was sent, and `RecordPackageSent` only while the payment is still authorized, so nothing leaves the warehouse after the authorization expired.

### The order decides, the saga only translates

The process has two parts. `Order` decides: it knows where the payment and the shipment stand, and it decides when the order is confirmed, completed or canceled. `OrderSaga` only translates: it passes messages between the order and the other modules. This section explains both, starting with the order.

`Order` holds one status for the payment and one for the shipment, just as the [hotel sample's](../HotelManagement/README.md) `GroupCheckout` holds one status for each guest stay:

| Participant | Statuses |
|---|---|
| payment | `Pending` → `Authorized` → `Captured` (only after `Sent`), or `Failed`; paying again goes from `Failed` to `Retrying` and then `Authorized`, before the confirmation or after `Sent`; on a canceled order, a late authorization of the current payment also makes it `Authorized`, once the order asked to release it |
| shipment | `Pending` → `Reserved` → `Sent`, or `Failed` (out of stock), or `Rejected` (the products are still reserved) |

The order itself goes through these statuses:

```mermaid
stateDiagram-v2
    [*] --> Opened: PlaceOrder
    Opened --> Confirmed: both reservations recorded
    Opened --> Canceled: a shipment failure, CancelOrder, or CloseUnpaidOrder at DueAt
    Confirmed --> Completed: package sent and customer charged
    Confirmed --> Canceled: the fulfillment service rejects the request, or the authorization expires before the package is sent
    Confirmed --> ClosedUnpaid: CloseUnpaidOrder at DueAt, after the package was sent
    ClosedUnpaid --> Completed: the customer pays the payment made again and is charged
    Completed --> [*]
    Canceled --> [*]
    ClosedUnpaid --> [*]
```

The command that completes a step appends a second event in the same batch: `OrderConfirmed` once both reservations are in, `OrderCompleted` once the customer is charged after the package was sent, and `OrderCanceled` when a failure ends the order. Recording the sent package also appends `OrderPaymentDue`, which names the payment to charge. There's no `CompleteOrder` or `ConfirmOrder` command, because only the order knows when it moved on.

Every decision is idempotent: a command that arrives twice, or too late, decides no events, so nothing is appended. Two late answers still decide something, because money is at stake: a payment authorized after the order was canceled, which the order asks once to release (see [When a step fails](#when-a-step-fails)), and a payment made again that is authorized after the order was closed unpaid, which the order charges (see **Deadlines and workers**). This is [OrderDecider](./Orders/Orders/OrderDecider.cs):

```csharp
public static OrderEvent[] RecordPaymentAuthorization(RecordOrderPaymentAuthorization command, Order state)
{
    var authorized = new OrderPaymentAuthorized(state.OrderId!, command.PaymentId, command.AuthorizedAt);

    if (state.Status == OrderStatus.Opened && state.Payment == PaymentProgress.Pending)
        return WithProgress(state, command.AuthorizedAt, authorized);

    if (command.PaymentId != state.PaymentId)
        return NoEvents;

    if (state.Status == OrderStatus.Canceled && state.Payment != PaymentProgress.Authorized)
        return [new OrderPaymentReleaseRequested(state.OrderId!, command.PaymentId, command.AuthorizedAt)];

    if (state.Payment != PaymentProgress.Retrying)
        return NoEvents;

    if (state.Status == OrderStatus.Opened)
        return WithProgress(state, command.AuthorizedAt, authorized);

    if (state.Status is OrderStatus.Confirmed or OrderStatus.ClosedUnpaid)
        return [authorized, new OrderPaymentDue(state.OrderId!, command.PaymentId, command.AuthorizedAt)];

    return NoEvents;
}
```

Idempotency also keeps the process moving. A handler that throws inside an asynchronous process blocks it: the message is delivered again, fails again, and the messages behind it wait. So orders, payments and shipments ignore a message they can't use: the method returns and appends nothing. `ShoppingCart` still throws, because its commands come from a person over HTTP, where a rejected action has to reach the caller as an error. The order also gets two commands from a person, `CancelOrder` and `RetryOrderPayment`, but it ignores them too, because the same order is in the middle of the process. The web API answers both with 202 Accepted, and the customer sees the result on the order page.

Two handlers can also append to the same stream at the same moment. `CommandHandler` reads the stream, folds it into the current state with `Evolve`, lets the decider decide, and appends only if the stream is still at the version it read. Otherwise Marten refuses the append, and `CommandHandler` turns that into a `ConcurrencyException`. For a command without a version, `CommandHandler` retries the conflict through a [Polly](https://www.pollydocs.org/) retry: it reads the stream again and decides again, up to three attempts in all. That is safe because the deciders are idempotent. Without the retry, the handler would throw, and the bus or the event store subscription would have to deliver the message again. A cart command from a person carries the version that the person saw, the *expected version*, so its conflict is not retried. It goes back to the caller.

The whole process is one class, [OrderSaga](./Orders/Orders/OrderSaga.cs). It has one `Handle` method for each event it reacts to, and each of them only translates: it takes an event and sends a command built from that event's data alone. That takes some care, because an event doesn't always carry what the next command needs. `PackageWasSent` doesn't know which payment to charge, and it shouldn't: the shipments module has never heard of a payment. So the saga records the sent package on the order, and the order answers with its own `OrderPaymentDue`, which carries the `PaymentId`. The saga sends the charge from that event:

```csharp
public Task Handle(PackageWasSent @event, CancellationToken ct) =>
    ForAnOrder(@event.ReferenceId, orderId => new RecordOrderPackageSent(
        orderId.Value, @event.Carrier, @event.TrackingNumber, @event.SentAt), ct);

public Task Handle(OrderPaymentDue @event, CancellationToken ct) =>
    messageBus.Publish([new CapturePayment(@event.PaymentId, null)], ct);
```

`OrderPaymentDue` is an internal event. The saga belongs to the orders module, so it reads the order's own events straight from the event store, and the other modules' external events from the message bus. A module that drove its own process through its external events would have to publish whatever that process needs, such as a `PaymentId` here, a `ShipmentId` there and the internal statuses on a cancellation. Its external events would turn into a dump of its internals.

The saga has no state, no store, no clock and no id generator. Its only dependency is the message bus. Identifiers are derived instead of generated: the order id comes from the cart id, the payment and shipment ids from the order id, and the id of a payment made again from the order id and the attempt number. So handling the same event twice sends two identical commands, and the modules ignore the second one.

### When a step fails

Four kinds of failure cancel an order. In each of them, the order decides what to release:

```mermaid
sequenceDiagram
    participant Customer
    participant Worker as UnpaidOrdersWorker
    participant Process as OrderSaga
    participant Order as Orders
    participant Pay as Payments
    participant Ship as Shipments

    alt the products are out of stock, or the fulfillment service rejects the request
        Ship->>Process: ShipmentFailed (external)
        Process->>Order: RecordOrderShipmentFailure
        Note over Order: cancels once the payment has answered
    else the customer cancels before the confirmation
        Customer->>Order: CancelOrder
    else the order is still unpaid at its DueAt, and nothing was sent
        Worker->>Order: CloseUnpaidOrder
    else the authorization expires between the confirmation and sending the package
        Pay->>Process: PaymentFailed (external)
        Process->>Order: RecordOrderPaymentFailure
    end

    Order->>Process: OrderCanceled (internal, carries where the payment and the products stood)
    Process->>Pay: CancelPayment (only if the payment is still authorized)
    Process->>Ship: ReleaseStock (only if the products are still reserved)
```

A failed payment doesn't cancel the order on its own. Before the confirmation the customer can still pay again, so the order records the failure, keeps its products reserved and waits until its `DueAt`. A failed shipment cancels the order, but only once the payment has answered, because whether the payment needs canceling depends on that answer. The same wait covers the normal path, where both modules answer at the same time: the two reservations can arrive in either order, and the order ends up the same.

The order, not the saga, decides what to release. The internal `OrderCanceled` carries `PaymentStatus` and `ShipmentStatus`, and the saga only reads them:

| Status | The saga sends |
|---|---|
| `PaymentStatus = Authorized` | `CancelPayment` |
| `ShipmentStatus = Reserved` | `ReleaseStock` |
| anything else | nothing, because there is nothing to release |

A customer can cancel while the payment still waits, and then pay on the provider's page, which stays open. `OrderCanceled` said `PaymentStatus = NotAuthorized`, so the saga sent no `CancelPayment`, and the authorization reaches an order that is already canceled. The order then records `OrderPaymentReleaseRequested` with that `PaymentId`, and the saga translates it into `CancelPayment`, so no money stays held on the card:

```csharp
if (state.Status == OrderStatus.Canceled && state.Payment != PaymentProgress.Authorized)
    return [new OrderPaymentReleaseRequested(state.OrderId!, command.PaymentId, command.AuthorizedAt)];
```

From then on the order counts the payment as authorized, so an authorization delivered again decides nothing. An order canceled with `PaymentStatus = Authorized` decides nothing either, because its cancel already sent `CancelPayment`. The same release covers an order canceled after its payment failed, when an authorization of that payment still arrives. An authorization of any payment other than the order's current one changes nothing, as everywhere else.

The same can happen to the products. The saga sends `AuthorizePayment` and `ReserveStock` at once, so a customer can cancel before the warehouse answers. `OrderCanceled` said `ShipmentStatus = NotReserved`, so the saga sent no `ReleaseStock`, and the reservation reaches an order that is already canceled. The order then records `OrderStockReleaseRequested` with that `ShipmentId`, and the saga translates it into `ReleaseStock`, so no products stay held:

```csharp
if (state.Status == OrderStatus.Canceled && state.Shipment == ShipmentProgress.Pending)
    return [new OrderStockReleaseRequested(state.OrderId!, command.ShipmentId, command.ReservedAt)];
```

From then on the order counts the products as reserved, so a reservation delivered again decides nothing. An order canceled with `ShipmentStatus = Reserved` decides nothing either, because its cancel already sent `ReleaseStock`.

There's no refund in that table, because an order can only be canceled before the package leaves, and nobody is charged before that. Once the package has left, canceling is a return, and returns are a process of their own, refund included. A chargeback is another reversal, but the shop can't start it: it starts when the customer disputes the payment. Read more about why compensation matters in [What texting your Ex has to do with Event-Driven Design?](https://event-driven.io/en/what_texting_ex_has_to_do_with_event_driven_design?utm_source=event_sourcing_net).

**Paying again.** A payment can fail before the order is confirmed, when the customer never pays on the provider's page. It can also fail after the package left, when the authorization expires before the charge, or the charge itself fails. Both arrive as `PaymentFailed`, and in both cases the order records `OrderPaymentFailed` and stays open. Before the confirmation it keeps its products reserved, as an unpaid purchase waits on Allegro. After the package left, it can't cancel, because the goods are gone, and it can't complete, because nobody was charged. In both cases, the customer pays again:

- `RetryOrderPayment` makes the order record `OrderPaymentRetried` with a new `PaymentId`, derived from the order id and the attempt number, because the failed `Payment` ignores every command;
- the saga sends `AuthorizePayment` for it, the order status page shows "Pay now" for the new payment, and the customer pays on a new Checkout Session;
- before the confirmation, the authorization confirms the order once the products are reserved. After the package left, it makes the order record `OrderPaymentDue`, so the charge follows at once, also when the order was already closed unpaid;
- a payment made again that fails waits for the customer again;
- `RecordOrderPaymentFailure` and `RecordOrderPaymentCapture` carry the `PaymentId`, and the order ignores them for any payment other than its current one, so a late answer about the first payment can't change an order that already moved to the second.

Only an authorization that expires between the confirmation and sending the package cancels the order: the products are released, and nobody was charged.

**Deadlines and workers.** Nothing in the process may wait forever. Three *workers*, background jobs that run on a schedule, watch the deadlines:

| Worker | Watches | Sends |
|---|---|---|
| `PaymentTimeoutWorker` | `TimesOutAt` on a payment that waits for the customer: a customer who never pays, or a provider that never answers | `TimeOutPayment` |
| `AuthorizationExpiryWorker` | `CaptureBefore` on an authorized payment | `ExpirePaymentAuthorization` |
| `UnpaidOrdersWorker` | `DueAt` on an order whose payment failed | `CloseUnpaidOrder` |

The payment workers end at the order as `PaymentFailed`, so the order never waits for a message that isn't coming. Each worker reads a to-do list, as the [event-driven architecture](../../Workshops/EventDrivenArchitecture/) workshop calls it: a projection that lists which order or payment to wake up and when. The worker keeps no rules. The decider decides, and a wake-up that comes too early, or twice, appends nothing. Each worker has `Handle(now, ct)`. Its `Scheduled` variant, such as [ScheduledPaymentTimeoutWorker](./Payments/Payments/Authorization/ScheduledPaymentTimeoutWorker.cs), is a hosted `BackgroundService` that calls it every `Workers:Interval`, one minute by default, with the current time, through `HandleAll`. `Workers:Scheduled=false` leaves the workers out, and the tests move the clock and call `HandleAll` themselves.

The deadlines come from policies that the facades run, because they are the shop's rules and change more often than the process. `PaymentValidity` gives `PaymentFacade` the `TimesOutAt` of a new payment (`Payments:Validity`). `PaymentTerms`, Shopify's name for when an order must be paid, gives `OrderFacade` the `DueAt` of a failed payment (`Orders:PaymentTerms`). The authorization's `CaptureBefore` comes from the provider, not from the shop, so it has no policy.

If the order is still unpaid at `DueAt`, `UnpaidOrdersWorker` sends `CloseUnpaidOrder`, and the order decides: an order whose package never left is canceled and its products released, and one whose package left ends with `OrderClosedUnpaid`, Shopify's order close. Chasing the customer for the money after that is outside the sample. A customer who still pays the payment made again, on its checkout page, is charged, and the order completes: `ClosedUnpaid` moves to `Completed`, and no hold is left to expire.

**Failure events instead of exceptions.** [CaptureGatewayClient](./Payments/Payments/Capture/CaptureGatewayClient.cs), the class that asks the payment provider for the charge, calls the provider inside a try/catch and sends `FailPaymentCapture(UnexpectedError)` if the call throws. A charge that didn't go through is a business outcome. Rethrowing it would only leave the payment pending forever.

**Canceling by request.** `CancelOrder(orderId, Requested)` from the web API cancels an order that is not confirmed yet, through the same `Order` as every other cancellation. Once the order is confirmed, `CancelOrder` does nothing: the fulfillment request is on its way to the warehouse, as Shopify allows canceling only before fulfillment starts.

### Messages between modules

Commands and events travel on one [IMessageBus](../../Core/Messaging/IMessageBus.cs), because they differ in intent, not in transport. A person's commands don't use the bus: they come through the [web API](#the-web-api-and-the-shop), which calls the modules' facades directly.

#### Internal and external events

Each module records events for itself: these are its *internal* events. If a module exposed them to the other modules, every other module would depend on its internal names and data. That is the leaking abstraction described in [Events should be as small as possible, right?](https://event-driven.io/en/events_should_be_as_small_as_possible?utm_source=event_sourcing_net). So each module that others react to also has [external events](https://event-driven.io/en/internal_external_events/?utm_source=event_sourcing_net), made for the other modules. A *forwarder*, a subscriber of the module's internal events, publishes the external ones:

| Module | External events | Read by |
|---|---|---|
| shopping carts | `ShoppingCartCheckedOut` | orders |
| payments | `PaymentAuthorized`, `PaymentCaptured`, `PaymentFailed` | orders |
| shipments | `StockReserved`, `PackageWasSent`, `ShipmentFailed` | orders |

Each module declares its external events as records in its `Messaging` namespace, such as [PaymentExternalEvent.cs](./Payments/Payments/Messaging/PaymentExternalEvent.cs). The modules run as separate applications and share no code, so the orders module keeps its own copy of each message it sends to or receives from another module, such as [Orders/Orders/Messaging/PaymentExternalEvent.cs](./Orders/Orders/Messaging/PaymentExternalEvent.cs). Both copies are registered under the same explicit type name, as described in [Type names](#type-names), and [ECommerceMessagingTests](./ECommerce.Tests/Messaging/ECommerceMessagingTests.cs) checks that what one module writes, the other reads.

Payments and shipments are generic services: they know an amount or a list of products, and a `ReferenceId`, the id of whatever the client pays or ships for, never an order. For the orders module, the `ReferenceId` is the order id. Their external events carry what any client of such a service needs. The orders module publishes no external events: no module in this sample reacts to the order's events, and an external event that nobody reads is only a guess at what someone might need. The order's events are read only by its own saga and its own views.

Two external events cover more than one internal event. `PaymentFailed` stands for `PaymentTimedOut`, `PaymentAuthorizationExpired` and `PaymentCaptureFailed`, and carries no reason, because the order handles all three the same. `ShipmentFailed` stands for `ProductWasOutOfStock` and `FulfillmentRejected`, and carries which one it was, because the order cancels with a different reason, and after a rejection it still has products to release. Inside the module they stay separate events, because the module needs to tell them apart.

Each external event carries only what its reader uses: the `ReferenceId`, the ids it passes on, the time and, for a shipment, the carrier and tracking number. Amounts, products and deadlines stay inside the module that owns them. Some internal events have no external event at all: `PaymentCanceled` and `StockReleased` end compensations that no module waits for.

#### The projections behind the external events

An external event often needs more than the internal event that triggered it. The internal `ShoppingCartCheckedOut` carries the cart id and a timestamp, but the external `ShoppingCartCheckedOut` has to carry the customer, the products and the total, because the orders module can't call back into the cart to ask. The same is true of `PaymentAuthorized`: internally it has no `ReferenceId`, and the order needs one.

The forwarder could rebuild the entity from its stream, but then the entity would have to hold this data. The entity keeps only the state that the decider's rules need. `ShoppingCart` holds its products and their prices, but not the customer id or the total that the external event needs. So each module has a projection for its forwarder, called a *summary*, and the forwarder reads it. The cart's [ShoppingCartSummaryProjection](./Carts/Carts/External/ShoppingCartSummaryProjection.cs) is a Marten *live* projection: nothing stores it, and [ShoppingCartExternalEventForwarder](./Carts/Carts/External/ShoppingCartExternalEventForwarder.cs) builds it from the cart's stream up to the version of the event it forwards:

```csharp
public async Task Handle(
    IEvent<ShoppingCartEvent.ShoppingCartCheckedOut> @event,
    IQueryEventStore events,
    CancellationToken ct
)
{
    var cart = (await events.AggregateStreamAsync<ShoppingCartSummary>(@event.StreamKey!, @event.Version, token: ct))!;

    var externalEvent = new ShoppingCartCheckedOut(
        @event.Data.ShoppingCartId,
        cart.CustomerId,
        cart.ProductItems,
        cart.TotalPrice,
        @event.Data.CheckedOutAt
    );

    await messageBus.Publish([externalEvent], ct);
}
```

The payments and shipments summaries are stored. Each is a Marten `SingleStreamProjection` that says which events create and change its *document* (the stored record of the view, such as one `PaymentSummary`). This is [PaymentSummaryProjection](./Payments/Payments/External/PaymentSummaryProjection.cs):

```csharp
public class PaymentSummaryProjection: SingleStreamProjection<PaymentSummary, string>
{
    public PaymentSummary Create(PaymentAuthorizationRequested requested) =>
        new(requested.PaymentId, requested.ReferenceId);
}
```

The module registers it as an *inline* projection (`ProjectionLifecycle.Inline` in its [Config](./Payments/Payments/Config.cs)), so Marten updates the document in the same transaction that appends the event. The forwarder therefore always finds the summary of the event it handles. A summary keeps only what its forwarder adds to the internal events: `PaymentSummary` holds the `ReferenceId`, because only the authorization request carries it. `ShipmentSummary` does the same for shipments: the requester's id is stored once, in `StockReserved` or `ProductWasOutOfStock`, the events that record the request, and the later shipment events don't repeat it. Marten creates and updates the documents' tables when the application starts (`AutoCreate.CreateOrUpdate`, set in [MartenConfig](../../Core.Marten/MartenConfig.cs)).

Besides the summaries, the modules keep views that answer a question that no single stream can answer, because the question spans many of them. All of them are inline Marten projections:

| View | Answers |
|---|---|
| `PendingPayments` | which payments still wait for the customer at their `TimesOutAt` |
| `AuthorizedPayments` | which authorized payments have passed `CaptureBefore` |
| `OrdersAwaitingPayment` | which orders with a failed payment are still unpaid at their `DueAt` |
| `PendingOrders` | which orders are still in progress |
| `CustomerShoppingCarts` | which cart is the customer's current one, and how many carts the customer has had |

The first three are the workers' to-do lists. `PendingOrders` has no worker; the `ecommerce.orders.in.progress` gauge counts it. `ShoppingCartFacade` reads `CustomerShoppingCarts` to choose the cart for the customer's next product. The customer's pages get views of their own, described in [The web API and the shop](#the-web-api-and-the-shop).

#### Channels and queues

A *channel* is a named place where a module publishes messages. A *queue* is where a module receives them: it is bound to one or more channels. Each message also gets a *routing key*, a dotted text such as `ecommerce.order.42-1`, and a queue gets only the messages whose key matches the pattern it was bound with. Each module owns its channels and names them `<module>-<purpose>`. The purposes come from [Internal and external events](https://event-driven.io/en/internal_external_events/?utm_source=event_sourcing_net) and [Predictable identifiers](https://event-driven.io/en/predictable-identifiers-enabling/?utm_source=event_sourcing_net): `internal` for the module's own commands, `external` for the events it publishes to anyone, `requests` for the commands that other modules send it, and `responses` for its answers to them.

| Channel | Carries | Who sends | Queue that reads it |
|---|---|---|---|
| `shopping_carts-external` | `ShoppingCartCheckedOut` | the cart forwarder | `orders-shopping_carts-external`, owned by orders |
| `orders-internal` | `PlaceOrder`, the `RecordOrder...` commands, `CloseUnpaidOrder` | the saga, `UnpaidOrdersWorker` | `orders-internal` |
| `payments-requests` | `AuthorizePayment`, `CapturePayment`, `CancelPayment` | the saga | `payments-requests` |
| `payments-responses` | `PaymentAuthorized`, `PaymentCaptured`, `PaymentFailed` | the payment forwarder | `orders-payments-responses`, owned by orders |
| `payments-internal` | `ConfirmPaymentAuthorization`, `ConfirmPaymentCapture`, `FailPaymentCapture`, `TimeOutPayment`, `ExpirePaymentAuthorization` | the payment workers, the capture client, the payment provider (the sandbox) | `payments-internal` |
| `shipments-requests` | `ReserveStock`, `ReleaseStock`, `RequestFulfillment` | the saga | `shipments-requests` |
| `shipments-responses` | `StockReserved`, `PackageWasSent`, `ShipmentFailed` | the shipment forwarder | `orders-shipments-responses`, owned by orders |
| `shipments-internal` | `ConfirmPackageSent`, `RejectFulfillment`, `DeliverPackage` | the fulfillment service (the sandbox) | `shipments-internal` |

A channel carries many message types. The type only picks the handler inside the queue, so adding a message adds no channel.

Each module has its own messaging configuration, such as [PaymentsMessaging](./Payments/Payments/PaymentsMessaging.cs). It registers its type names, its channels and its routes, with [MessageRoutes](../../Core/Messaging/MessageRoutes.cs):

```csharp
public static class PaymentsMessaging
{
    public const string Requests = "payments-requests";
    public const string Responses = "payments-responses";
    public const string Internal = "payments-internal";

    internal static IServiceCollection AddPaymentsMessaging(this IServiceCollection services) =>
        services
            .AddSingleton(new MessageMapping()
                .Trust(typeof(PaymentsMessageHandlers).Namespace!)
                .Register<AuthorizePayment>("orders:authorize_payment:v1")
                .Register<CapturePayment>("orders:capture_payment:v1")
                .Register<CancelPayment>("orders:cancel_payment:v1")
                .Register<PaymentAuthorized>("payments:payment_authorized:v1")
                .Register<PaymentCaptured>("payments:payment_captured:v1")
                .Register<PaymentFailed>("payments:payment_failed:v1"))
            .AddSingleton(new MessageChannel(Requests))
            .AddSingleton(new MessageChannel(Responses))
            .AddSingleton(new MessageChannel(Internal))
            .AddSingleton(new MessageRoutes()
                .RouteTarget<AuthorizePayment>(_ => Requests)
                .RouteTarget<CapturePayment>(_ => Requests)
                .RouteTarget<CancelPayment>(_ => Requests)
                .Route<PaymentAuthorized>(@event => new RoutingTarget(Responses, RoutingKeyOf(@event.ReferenceId)))
                .Route<PaymentCaptured>(@event => new RoutingTarget(Responses, RoutingKeyOf(@event.ReferenceId)))
                .Route<PaymentFailed>(@event => new RoutingTarget(Responses, RoutingKeyOf(@event.ReferenceId)))
                .RouteTarget(MessageRoutes.InNamespace(typeof(PaymentsMessageHandlers).Namespace!), Internal)
                .RouteKey<AuthorizePayment>(command => RoutingKeyOf(command.PaymentId))
                .RouteKey<CapturePayment>(command => RoutingKeyOf(command.PaymentId))
                .RouteKey<CancelPayment>(command => RoutingKeyOf(command.PaymentId))
                .RouteKey<ConfirmPaymentAuthorization>(command => RoutingKeyOf(command.PaymentId))
                .RouteKey<ConfirmPaymentCapture>(command => RoutingKeyOf(command.PaymentId))
                .RouteKey<FailPaymentCapture>(command => RoutingKeyOf(command.PaymentId))
                .RouteKey<TimeOutPayment>(command => RoutingKeyOf(command.PaymentId))
                .RouteKey<ExpirePaymentAuthorization>(command => RoutingKeyOf(command.PaymentId)));

    // ...
}
```

The module's [Config](./Payments/Payments/Config.cs) registers a handler for each message type it receives, and the application's [Program.cs](./Payments/Payments.Api/Program.cs) says which queue reads which channel, on each broker:

```csharp
.AddCommandHandler<AuthorizePayment, PaymentFacade>()
.AddCommandHandler<CapturePayment, PaymentFacade>()
.AddCommandHandler<CancelPayment, PaymentFacade>()
.AddCommandHandler<ConfirmPaymentAuthorization, PaymentFacade>()
// ...
.AddEventHandler<PaymentEvent.PaymentAuthorized, PaymentExternalEventForwarder>()
// ...
```

```csharp
.AddPaymentsModule(builder.Configuration)
.AddKafkaMessageBus(builder.Configuration, kafka => kafka
    .ConsumerGroup(PaymentsMessaging.Requests, topic: PaymentsMessaging.Requests)
    .ConsumerGroup(PaymentsMessaging.Internal, topic: PaymentsMessaging.Internal))
.AddRabbitMQMessageBus(builder.Configuration, rabbit => rabbit
    .Queue(PaymentsMessaging.Requests, boundTo: PaymentsMessaging.Requests)
    .Queue(PaymentsMessaging.Internal, boundTo: PaymentsMessaging.Internal))
.AddMessageBus(builder.Configuration)
```

- the `MessageMapping` tells the serializer which namespaces hold the module's messages, and gives a message an explicit name or maps an old name to the current class (see [Type names](#type-names));
- the routes decide the channel and the routing key of each message that the module publishes. A message with no route fails the publish with an error that names the message type;
- a `MessageChannel` declares a channel that the module owns and creates. `MessageChannel.OfAnotherModule(name)` declares one that the module only publishes to, as orders does with `payments-requests`;
- a queue (a RabbitMQ queue, or a Kafka consumer group) reads a channel for the routing keys that match a pattern: `*` matches one word, `#` any number of words. A queue can read another module's channel, as orders reads `payments-responses`, using that module's public channel name;
- `AddCommandHandler` and `AddEventHandler` register a handler for one message type that reaches the module, from the bus or from the module's own event store.

Each application creates its own channels when it starts, in the background, and retries every `Messaging:Retry:InitialInterval` until the broker answers. So an application takes requests while its broker is down, and a publish waits for the channels within the publish timeout (`Messaging:Kafka:PublishTimeout` or `Messaging:RabbitMQ:PublishTimeout`, 10 seconds by default) and then fails naming the channel. A module never creates another module's channel: a queue on another module's channel starts reading once the owner has created it. No module uses another module's code: the modules share only the bus, the brokers, the other modules' public channel names and the type names of their messages.

#### Type names

Every message on the bus carries the name of its type, so the reader knows which class to create. On Kafka and RabbitMQ it is the `__TypeId__` header. A message that crosses modules has an explicit name, registered with `Register<TMessage>(name)`, such as `payments:payment_authorized:v1`, because the sender's and the receiver's classes live in different applications. The name has the form `{namespace}:{message name}:v{version}`; the namespace starts with the module that writes the message, and a longer namespace, such as `orders.returns:authorize_payment:v1`, tells apart two messages with the same name. A message that stays in its module, such as `TimeOutPayment`, is named after its class's full name, `Payments.Messaging.TimeOutPayment`. The event store doesn't use these names: Marten stores each event with its own type name.

A module does not trust every class name it reads. Its `MessageMapping` lists the namespaces that hold its messages, and a reader creates only classes from those namespaces or with an explicit name. A message with any other name, such as `System.Diagnostics.Process`, is not read: the bus dead-letters it.

A mapping can also map the name of an older version to the current class with a transformation, so an old message is read as the current class: `Register<TOldMessage, TMessage>(oldName, transform)` for a transformation from the old class, and `Register<TMessage>(oldName, transformJson)` for one from the JSON. [MessageSerializerTests](../../Core.Tests/Messaging/MessageSerializerTests.cs) and [MessageTypeMapperTests](../../Core.Tests/Messaging/MessageTypeMapperTests.cs) show them.

[MessageTypeMapper](../../Core/Messaging/MessageTypeMapper.cs) merges the mappings of the application; two classes under one explicit name stop the application from starting. [MessageSerializer](../../Core/Messaging/MessageSerializer.cs) uses it to write and read the messages on every bus, so a message round-trips the same way everywhere.

A response goes back to whoever asked, without payments knowing who that is. Its routing key comes from the `ReferenceId`, which is a *URN*: a standard text id made of a namespace, a type and a value, such as `urn:ecommerce:order:42-1`. That URN becomes the key `ecommerce.order.42-1` ([Urns](../../Core/Ids/Urns.cs)). Orders binds its queue to `payments-responses` with `ecommerce.order.*`, so it gets the answers about orders and nothing else. Another client of payments would bind its own queue with its own prefix. The requester owns the queue that reads the responses, as orders owns `orders-payments-responses`.

The routing-key matching follows the rules of [RoutingPattern](../../Core/Messaging/RoutingPattern.cs). RabbitMQ's topic exchanges match the same patterns. Kafka has no such matching, so with Kafka each consumer group reads the whole topic of the channel and skips the records whose key doesn't match. [KafkaMessageBus](../../Core.Kafka/Messaging/KafkaMessageBus.cs) and [RabbitMQMessageBus](../../Core.RabbitMQ/Messaging/RabbitMQMessageBus.cs) carry the channels, the `<module>-internal` channels included. `Messaging:Bus` chooses the bus: `kafka` (the default), `rabbitmq` or `in-memory`. The [InMemoryMessageBus](../../Core/Messaging/InMemoryMessageBus.cs) carries messages only inside one application, so the shop needs Kafka or RabbitMQ; the in-memory bus serves the tests of one module and the generation of the documents.

A handler that fails is retried twice, with an exponential back-off that starts at `Messaging:Retry:InitialInterval` (1 second by default). After the third failed attempt, or at once for a message that can't be read, the bus moves the message to its dead-letter destination, logs "Message of type <type> moved to <destination> after <n> attempts", and counts it in `messaging.dead_lettered`, by `message.type` and `messaging.destination.name`. On Kafka the destination is the topic `<consumer group>-dlt`, on RabbitMQ the queue `<queue>-dlq`.

### Delivering messages reliably

A module that stores an event and then publishes a message has a problem: a crash between the two steps loses the message, or publishes a message for an event that was never stored. Two writes to two systems can't be made atomic without a distributed transaction. The *outbox pattern* solves this: the module writes the message to its own database in the same transaction as its data, and a separate process publishes it from there.

With Event Sourcing, the event store already is that outbox. A facade only appends events. The subscribers (the forwarders, the saga, and the clients that call the payment provider and the fulfillment service) read the stored events and publish from there. Each application runs Marten's *async daemon*, which reads the events that the application appended, in order, and keeps a *checkpoint*: the position of the last event it handled, stored in PostgreSQL. [MartenEventPublisher](../../Core.Marten/Subscriptions/MartenEventPublisher.cs), a Marten subscription that every application has, hands each event to the handlers registered for its type. The cart's forwarder runs in its own subscription, `shopping-carts-external` ([ShoppingCartsExternalSubscription](./Carts/Carts/External/ShoppingCartsExternalSubscription.cs)), which takes only `ShoppingCartCheckedOut`.

A subscription that fails on an event retries it with a back-off that starts at `EventStore:SubscriptionRetryInterval` (1 second by default). When it fails on the same event three times in a row, what it does depends on the failure. A failure that happens the same way on every attempt, data that PostgreSQL refuses (a non-transient `PostgresException`) or an event that can't be read, won't go away by trying again. The subscription *dead-letters* that event: it records it with the reason in Marten's dead-letter table, logs "Subscription 'MartenEventPublisher' dead-lettered the event at <sequence> after 3 attempts; it goes on with the next one", counts it in `messaging.dead_lettered` with the subscription's name as `messaging.destination.name`, and goes on. Any other failure, such as a lost connection or an unreachable broker, may go away. The subscription is then *failed* on that event: it logs "Subscription 'MartenEventPublisher' is failed after 3 attempts; it keeps retrying the event", the gauge `eventdriven.subscription.failed` (by `eventdriven.subscription.name`) shows 1 next to its lag, and it keeps retrying with its back-off, because setting a forwarder's event aside would lose its message. Once it handles the event, it is no longer failed, and the gauge goes back to 0. A forwarder publishes first and then the checkpoint moves, so a crash between the two publishes the message again, which the idempotent handlers absorb.

So each event reaches each subscriber at least once, and maybe more than once. That is called *at-least-once delivery*, and it is why every handler has to be idempotent.

Only forwarders publish events on the bus, so no module sees another module's internal events. The order saga listens to both sides: to the order's own events from the store, and to the other modules' external events from the bus.

Each application's `Program.cs`, such as [Orders.Api/Program.cs](./Orders/Orders.Api/Program.cs), is its *composition root*: it adds the module, the buses, the documentation and observability. Each module's own `Config`, such as [Orders/Config.cs](./Orders/Orders/Config.cs), adds its facade, projections, forwarder, saga and workers. [PurchaseTests](./ECommerce.Tests/Purchase/PurchaseTests.cs) drives whole purchases through the four running applications, from the outside, and checks the commands and the external events that they publish.

#### Waiting for a bus or a subscription to catch up

Tests don't wait a fixed time to see that nothing more happens. [Ogooreck](https://github.com/oskardudycz/Ogooreck) waits after each step until the application's Marten async daemon has handled every appended event and the bus consumers have handled every message published before. In [ECommerce.Tests](./ECommerce.Tests/), each step also waits for the other three applications ([ShopApps](./ECommerce.Tests/ShopApps.cs)), so a scenario checks its outcome once, on Kafka and on RabbitMQ alike.

### The payment provider and the fulfillment service

The payment provider and the fulfillment service are outside systems. Each sits behind an interface:

```csharp
public interface IPaymentGateway
{
    Task<CheckoutSession> CreateCheckoutSession(
        PaymentId paymentId,
        double amount,
        Uri successUrl,
        Uri cancelUrl,
        DateTimeOffset expiresAt,
        CancellationToken ct
    );

    Task ExpireCheckoutSession(PaymentId paymentId, CancellationToken ct);

    Task Capture(PaymentId paymentId, double amount, CancellationToken ct);

    Task Cancel(PaymentId paymentId, CancellationToken ct);
}

public interface IFulfillmentService
{
    Task Request(ShipmentId shipmentId, ProductItem[] productItems, CancellationToken ct);
}
```

The Checkout Session is created while the customer waits, in the request behind "Pay now". Orders.Api's [PaymentsClient](./Orders/Orders.Api/Payments/PaymentsClient.cs) calls Payments.Api's `POST /payments/{paymentId}/checkout-session` ([CheckoutSessionEndpoints](./Payments/Payments.Api/CheckoutSessions/CheckoutSessionEndpoints.cs)), at `Payments:BaseAddress`. `CheckoutSession` carries the page's URL and its expiry. The request brings the `SuccessUrl` and the `CancelUrl`, both the order status page, as Stripe's API takes them for each session, so payments still knows nothing about orders. If the provider fails to create the session, the request fails with 502 Bad Gateway and nothing is recorded: the customer can click again, and `PaymentTimeoutWorker` covers a customer who gives up.

The rest of the provider's API is called by small clients that react to the payment's own internal events. The [authorization](./Payments/Payments/Authorization/AuthorizationGatewayClient.cs) client cancels a canceled payment at the provider, and expires the open Checkout Session of a payment that timed out, so the customer can't pay what the shop no longer waits for. The [capture](./Payments/Payments/Capture/CaptureGatewayClient.cs) client asks for the charge. In production, the provider answers the authorization and the charge later, through a webhook. So the result always arrives as a command, as from a real webhook, and never as the return value of the call. Canceling does not answer back: an authorization that is not canceled expires on its own.

[FulfillmentServiceClient](./Shipments/Shipments/Fulfillment/FulfillmentServiceClient.cs) sends the request to the fulfillment service when the shipment records `FulfillmentRequested`. The service answers later by sending a command back: `ConfirmPackageSent` with the carrier and the tracking number, or `RejectFulfillment`, and later `DeliverPackage`. If the call itself fails, nothing is recorded, and the order is canceled when the authorization expires.

**The sandboxes.** When the shop runs, sandboxes play both outside systems, so that you can go through a purchase without an account at a real provider. [SandboxPaymentGateway](./Payments/Payments/Sandbox/SandboxPaymentGateway.cs), in the Payments application, serves its own payment page, laid out like Stripe Checkout ([SandboxCheckoutPage](./Payments/Payments.Api/Sandbox/SandboxCheckoutPage.cs)), and takes Stripe's test cards: 4242 4242 4242 4242 pays, and 4000 0000 0000 0002 is declined and stays on the page, so the customer can try again. The card number field suggests both cards. Paying sends `ConfirmPaymentAuthorization` with a `CaptureBefore` 7 days later (`Sandbox:AuthorizationHold`), as the webhook would, and sends the browser to the `SuccessUrl`. A charge is confirmed at once. The page's address is `/sandbox/checkout/<payment id>`, where the payment id is the last part of the payment's URN, so the shopper and the tests know it in advance.

[SandboxWarehouse](./Shipments/Shipments/Sandbox/SandboxWarehouse.cs), in the Shipments application, plays the warehouse and its fulfillment service. It keeps the stock and the packages it was asked to send, and its page at `/sandbox/warehouse` ([SandboxWarehousePage](./Shipments/Shipments.Api/Sandbox/SandboxWarehousePage.cs)) lets a person play the warehouse: **Send** sends `ConfirmPackageSent` with the carrier "Sandbox Express", **Reject** sends `RejectFulfillment`, and **Deliver** sends `DeliverPackage`. A product marked out of stock makes the next reservation fail. The demo product "Limited edition trail shoes" is out of stock from the start. The stock check gets the shipment it checks for, so the warehouse knows which shipment asks. Both sandboxes keep their state in memory, so it is gone when their application restarts.

Each sandbox records every call it gets, per payment or shipment, and fails a payment's or a shipment's calls when a fault is switched on for it. The payment gateway has three faults: `Unreachable` fails every call, `RefuseEverythingAfterAuthorizing` fails the capture, the cancel and the expiry of the checkout session, and `RefuseTheFirstCapture` fails the next capture only. The warehouse has three: `StockCheckFails`, `Unreachable`, for the fulfillment request, and `TooLongTrackingNumbers`, which sends a package with a tracking number longer than 255 characters. A person switches them on the sandbox pages: `/sandbox/payments` ([SandboxPaymentsPage](./Payments/Payments.Api/Sandbox/SandboxPaymentsPage.cs)) lists the calls of each payment, such as `capture:200`, and `/sandbox/warehouse` lists the stock checks and requests of each shipment. Both sandboxes can also switch the same faults for one customer (`SwitchOnForCustomer`): the sandbox reads the customer id from the context of the message it handles, so the fault hits that customer's payments or shipments and no others. The warehouse remembers the customer of each fulfillment request and sends what its page decides (`ConfirmPackageSent`, `RejectFulfillment`, `DeliverPackage`) for that customer. The tests use the same sandboxes: they switch a payment's or a shipment's faults through the same pages, so the running shop and the tests share one adapter of each outside system.

### The web API and the shop

The web API has an endpoint only for what a person does. The saga, the workers and the clients of the payment provider and the fulfillment service talk through the message bus, so their commands have no endpoint. The answers of the payment provider and the fulfillment service would be webhooks in production, and the sandboxes send them as commands instead. Each endpoint calls its module's facade or view directly. There is no real sign-in, so the customer id is part of the URL:

| Endpoint | Application | Does |
|---|---|---|
| `GET /customers/{customerId}/shopping-carts/current` | Carts.Api | reads the `Cart` view, newer than `If-None-Match` |
| `POST /customers/{customerId}/shopping-carts/current/product-items` | Carts.Api | `AddProductItemToShoppingCart` |
| `DELETE /customers/{customerId}/shopping-carts/current/product-items?productId=&quantity=` | Carts.Api | `RemoveProductItemFromShoppingCart`, with `If-Match` |
| `POST /customers/{customerId}/shopping-carts/current/checkout` | Carts.Api | `CheckOutShoppingCart`, with `If-Match` |
| `GET /customers/{customerId}/orders` | Orders.Api | reads the `CustomerOrders` view |
| `GET /customers/{customerId}/orders/{orderId}` | Orders.Api | reads the `OrderStatuses` view, newer than `If-None-Match` |
| `POST /customers/{customerId}/orders/{orderId}/cancel` | Orders.Api | `CancelOrder`, 202 Accepted |
| `POST /customers/{customerId}/orders/{orderId}/retry-payment` | Orders.Api | `RetryOrderPayment`, 202 Accepted |
| `POST /customers/{customerId}/orders/{orderId}/payments/{paymentId}/checkout-session` | Orders.Api, calling Payments.Api | `CreateCheckoutSession`, then 303 See Other to the provider's page |
| `POST /payments/{paymentId}/checkout-session` | Payments.Api | `CreateCheckoutSession`, for Orders.Api; answers the session's URL and expiry |

The ids in the URLs are the last parts of the URNs: an order's id is `{customerId}-{n}`, the same as its cart's, because the saga derives the order id from the cart id.

The cart answers every command with its new version as an `ETag`; the first product gives `W/"1"`. Removing a product and checking out need the version that the customer saw, in `If-Match`. A checkout that goes through answers 202 Accepted with `Location`, the order status: the saga places the order after the cart's event. A checkout that finds a changed price answers 409 Conflict with the new version in `ETag`, and the customer reads the cart again. A version conflict answers 412 Precondition Failed, a change without a version in `If-Match`, or with `*`, which would skip the check, 428 Precondition Required, a broken rule 409 Conflict, a cart, order or payment that does not exist 404 Not Found, and a provider that can't open the payment page 502 Bad Gateway. Each application's `ApiExceptionHandler`, such as [Carts.Api's](./Carts/Carts.Api/ApiExceptionHandler.cs), maps them to problem details, the standard JSON format for HTTP errors ([RFC 9457](https://www.rfc-editor.org/rfc/rfc9457)).

The customer's pages read views made only for them, named after Shopify's pages:

| View | Shopify's page | Shows |
|---|---|---|
| `Cart` | Cart | the lines with their unit prices, the total, and the cart's version |
| `CustomerOrders` | Orders | the customer's orders: when each was placed, its total and its progress |
| `OrderStatuses` | Order status page | the products, the total, the progress, the carrier and tracking number, the current payment, and what the customer can do now |

`OrderStatus` is also the page that the provider returns the customer to, as both the `SuccessUrl` and the `CancelUrl`. It offers "Pay now" while the payment waits for the customer, "Cancel order" until the order is confirmed, and "Retry payment" when a payment failed and the order can still be paid. "Pay now" carries the id of the payment that waits: the first one is derived from the order id, as the saga derives it, and the id of a payment made again comes in `OrderPaymentRetried`. The checkout-session endpoint sits under the order, so it builds both URLs from its own path and host, and needs no lookup. The view only shows what the order would accept. The order still decides.

Unlike the other views, `OrderStatuses` isn't an inline projection. The store subscription `order-statuses` ([OrderStatusesSubscription](./Orders/Orders/OrderStatuses/OrderStatusesSubscription.cs)) updates it after the events are stored, with [OrderStatusProjection](./Orders/Orders/OrderStatuses/OrderStatusProjection.cs). So a failure to update the view doesn't undo the order's events: an event the view can never hold, such as a tracking number longer than its `tracking_number` column (`varchar(255)`, set in the orders module's [Config](./Orders/Orders/Config.cs)), is set aside as a dead letter after three attempts, and the next events still reach the view. The view keeps the version of the last event it applied, and the subscription skips an event the view already has, so handling an event again after a failed commit doesn't apply it twice.

**The shop.** The same flow is also served as server-rendered Razor pages. Each module serves its own pages next to its web API: Carts.Api's [ShoppingCartsController](./Carts/Carts.Api/CurrentShoppingCarts/ShoppingCartsController.cs) serves Products and Cart, and Orders.Api's [OrderPages](./Orders/Orders.Api/Shop/OrderPages.cs) serves Orders and Order status. Carts.Api's [ShopController](./Carts/Carts.Api/Shop/ShopController.cs) serves the login, and the [Shop.Pages](./Shop.Pages/) Razor class library holds what the pages of both applications share: the page layout, the header and the styles. The [ECommerce.Gateway](./ECommerce.Gateway/), a [YARP](https://dotnet.github.io/yarp/) reverse proxy, serves all of them on one address and sends each path to the application that owns it ([appsettings.json](./ECommerce.Gateway/appsettings.json)): the order pages and `/customers/{customerId}/orders/...` to Orders.Api, the other `/shop/...` pages to Carts.Api, `/sandbox/payments` and `/sandbox/checkout/...` to Payments.Api, and `/sandbox/warehouse` to Shipments.Api. So the `customer` cookie and the redirects between the applications work as in one shop. The login asks only for a name and gives the customer a new random id. The `customer` cookie keeps the id with the name for 30 days, so the same browser opens the same orders again. The id can't be worked out from the name, so it carries no personal data, and logging in with the same name in another browser gives a new customer. A few demo products stand in for a catalog of products. The pages call the same facades and views as the web API. The running shop gives the customer 7 days to pay a failed payment again (`Orders:PaymentTerms`, Shopify's "Within 7 days", in [Orders.Api's appsettings.json](./Orders/Orders.Api/appsettings.json)) and 24 hours for a payment (`Payments:Validity`, in [Payments.Api's appsettings.json](./Payments/Payments.Api/appsettings.json)), and runs the three workers every minute (`Workers:Interval`).

**Reading what you just wrote.** Most views in this sample are inline projections, updated in the transaction that appends the event, so a read after a write already sees it. The order status comes a moment after the order's events, from its store subscription, and across applications it comes later still. For example, the order status page opens right after the checkout, but the order is placed a moment later, in Orders.Api, after the cart's event has gone through the bus. The application doesn't make the client try again. It waits on the server instead, as described in [Long-polling, how to make our async API synchronous](https://event-driven.io/en/long_polling_and_eventual_consistency/?utm_source=event_sourcing_net): [LongPolling](../../Core/Projections/LongPolling.cs) reads the view again, with a growing delay of at most 50 ms, for up to one second (`Api:LongPolling:Deadline`). The waits are asynchronous, so a request that waits for a view doesn't block a thread that other requests need.

The web API uses the `ETag` for that. A read of the cart or the order status can send `If-None-Match` with the `ETag` of the version the client has already seen. The answer is then the first newer version, with its `ETag`, or `304 Not Modified` if nothing newer came within the second ([ConditionalRead](../../Core.WebApi/Http/ConditionalRead.cs)). An order whose view isn't there after the second answers `404 Not Found`. Right after a checkout, that can mean the order isn't placed yet: the cart's event reaches the orders module through the bus, and when the subscriptions or the broker are behind, `OrderPlaced` comes seconds later. So a client that follows the checkout's `Location` asks again for a few seconds before it believes a `404`. Paying, canceling and retrying a payment wait for the order's view the same way before they answer `404`. The shop's order page does the same: it says "Your order is being placed" instead of "not found".

The order page waits for the order, and if it still isn't there, it says "Your order is being placed". From then on, [htmx](https://htmx.org/) keeps the page up to date: every second it asks for news with `If-None-Match`, and the server answers either the new order status, which htmx swaps into the page without reloading it, or `304`, after which nothing changes. A completed, canceled or closed order is shown without the polling, so the polling stops. The pages use htmx through [Htmx](https://github.com/khalidabuhakmeh/Htmx.Net) and its tag helpers. Without JavaScript, the "being placed" page reloads itself every second instead.

### Running the sample

The shop runs on real infrastructure: each application keeps its events and views in PostgreSQL through Marten, and Kafka or RabbitMQ carries the messages between them. There are two ways to start it, both described in [the HOWTO](./HOWTO.md#1-start-the-application):

- the [ECommerce.AppHost](./ECommerce.AppHost/Program.cs) starts everything with Aspire: PostgreSQL with pgweb, Kafka, RabbitMQ, Grafana, EventCatalog, the four applications and the gateway. Its dashboard shows their traces, metrics and logs, and links to the shop, the sandbox pages, each application's Scalar page, Grafana and EventCatalog;
- without Aspire, Docker Compose starts PostgreSQL and Kafka from [docker/docker-compose.yml](./docker/docker-compose.yml), and you start each application and the gateway with `dotnet run`.

Running `ECommerce.AppHost` requires the [Aspire CLI](https://get.aspire.dev) matching the AppHost's Aspire version (currently `17.0.1`). If `dotnet run --project ECommerce.AppHost` fails with `ASPIRE009` (such as `Unrecognized command or argument 'setup'`), update the Aspire CLI (`curl -sSL https://aspire.dev/install.sh | bash` on Linux/macOS or `irm https://aspire.dev/install.ps1 | iex` in Windows PowerShell) and verify `aspire --version`; [the HOWTO](./HOWTO.md#1-start-the-application) also explains how to enable the `dnx` fallback under `dnvm`.

Each application reads these settings, with their defaults in its `appsettings.json`:

| Setting | Values | Default |
| --- | --- | --- |
| `Messaging:Bus` | `in-memory`, `kafka`, `rabbitmq` | `kafka` |
| `ConnectionStrings:kafka`, `ConnectionStrings:rabbitmq` | the broker's address | `localhost:9092`, `amqp://guest:guest@localhost:5672` |
| `EventStore:ConnectionString` | the PostgreSQL connection string | `localhost:5432`, database `postgres` |
| `Payments:Validity`, `Sandbox:AuthorizationHold` (Payments.Api) | a time span | 24 hours, 7 days |
| `Orders:PaymentTerms` (Orders.Api) | a time span | 7 days |
| `Workers:Interval` (Payments.Api, Orders.Api) | a time span | 1 minute |

A `Messaging:Bus` value outside the list stops the start and names the setting. The modules don't change with the settings: they call the same `IMessageBus` and Marten. Each application uses its own schemas in the database (`EventStore:WriteModelSchema` and `EventStore:ReadModelSchema`), so the four can share one PostgreSQL. In the AppHost, the `messaging-bus` parameter sets `Messaging:Bus` for all four applications.

The `Workshop` environment runs the applications for the workshop on event-driven architecture, with short deadlines so that a deadline passes within a session (`Payments:Validity` 5 minutes, `Sandbox:AuthorizationHold` 10 minutes, `Orders:PaymentTerms` 10 minutes and `Workers:Interval` 15 seconds, in each application's `appsettings.Workshop.json`). The `workshop-services` Docker Compose profile adds RabbitMQ, EventCatalog and the browser tools for the brokers and the database. The sample's [Dockerfile](./Dockerfile) builds the image of each application, and an image that serves the catalog. CI publishes them to GitHub Container Registry on each push to `main`, for amd64 and arm64, so nobody builds an image on first start. `docker compose -f docker/docker-compose.yml --profile workshop up` runs them with no .NET SDK, and the AppHost's `workshop` launch profile runs the applications from the local code next to the same services. [The workshop kit](./workshop/README.md#start-the-workshop) shows both.

### Breaking it on purpose: faults, scenarios and the shopper

For the workshop, things go wrong while the shop runs, the same way on every machine, and only at the edges: on the bus, in the event store's subscriptions, in the views' database, in the sandboxes and in time. The sample's own code stays as it is.

- [FaultyMessageBus](../../Core/Messaging/Faults/FaultyMessageBus.cs) wraps the bus. A fault in [MessageFaults](../../Core/Messaging/Faults/MessageFaults.cs) matches a message type and a customer id: `RemoveTraceContext` sends the message without `traceparent`, but with its message id and its correlation and causation ids, `DeliverTwice` publishes it twice with one message id, `Delay` publishes it later without holding the messages behind it, `SlowHandling` holds the consumer for a time while it handles a matching message, so the queue waits behind it as it does behind a slow handler, and `FailEveryPublish` fails every publish for a time, as if the broker were unreachable. The waits use the faults' clock, so a test moves the clock instead of waiting. The durations are the settings `Workshop:StockReservedDelay` (20 seconds) and `Workshop:SlowSend` (30 seconds).
- [FaultyMartenEventPublisher](../../Core.Marten/Subscriptions/Faults/FaultyMartenEventPublisher.cs) wraps the handling of `MartenEventPublisher`. A fault in [SubscriptionFaults](../../Core.Marten/Subscriptions/Faults/SubscriptionFaults.cs) matches a subscription, an event type and a customer id: `FailOnceAfterHandling` fails once after the handler ran, with a lost database connection, so the subscription handles the event again, `FailEveryWrite` fails every time with the same transient error, so the subscription keeps retrying that event, and `SlowWrite` holds it for a time (`Workshop:SlowWrite`, 10 seconds).
- [DatabaseFaults](./ECommerce.Workshop/DatabaseFaults.cs) works in the views' database itself. `CommitOfTheCapturedPaymentInTheOrderStatusFailsOnce` adds a trigger on the order status view's table that makes PostgreSQL refuse, once, to commit the transaction that marks a customer's payment as captured, with a serialization failure. So the error comes from PostgreSQL: the commit of the `order-statuses` subscription fails, and the subscription handles the event again, as after any transient database error.
- A [Scenario](./ECommerce.Workshop/Scenario.cs) lists its faults and its named customers, each with a fixed id, a moment after the shopper starts and what the customer does. `Scenarios` in the same project holds one per exercise and `incident-01` to `incident-06`. The setting `Workshop:Scenario` (the environment variable `WORKSHOP_SCENARIO` under Docker Compose, the `workshop-scenario` parameter in the AppHost) picks one at start, and an unknown name stops the start, naming the scenarios. Without it, no fault is on. Each application switches on the faults at its own edges: the payments module the payment provider's, the shipments module the warehouse's, the orders module the database's.
- The Developer tools page, `/developer-tools` ([DeveloperToolsController](./Carts/Carts.Api/Workshop/DeveloperToolsController.cs)), names the running scenario and switches the faults that an exercise turns on or off while the shop runs. It asks every application through its `/workshop` endpoints ([Config](./ECommerce.Workshop/Config.cs)). In `concurrency-and-consistency` it also slows down the order statuses of the logged-in customer. In `ordering`, on Kafka and RabbitMQ, it also has the switch "Two consumers per queue", off at start, which gives every queue two consumers and changes no customer's messages, so it isn't a `MessageFaults` fault. The `ordering` scenario has Gaby, Hugo, Ivy and Igor: Gaby's and Ivy's `StockReserved` come 20 seconds late, Hugo cancels and then pays, Ivy cancels right after checkout, and the warehouse's `ConfirmPackageSent` for Igor, whom the shopper lets send and deliver at once every two minutes, takes 30 seconds to handle.
- The [Shopper](./ECommerce.Shopper/Shopper.cs) is an application of its own. It shops through the HTTP API and the sandbox pages, as a person does: a background customer every 10 to 20 seconds, of whom one in 20 pays with a declined card, one in 20 buys the sold-out product and cancels, and one in 20 gets the package rejected, and the scenario's named customers at their moments. They log in through `/shop/named-customers/login`, which gives them their fixed id and answers only while a scenario runs. The shopper decides only its own customers' packages, and it tries a step again with back-off when the shop answers with something else than it expects, such as `404` for an order or a package that isn't there yet, while it goes on with the other customers. It stops when the shop hasn't answered for a minute. The AppHost and `docker compose --profile workshop up` start it next to the shop, and Compose starts it again when it stopped.
- The [workshop kit](./workshop/README.md) has the exercises, one folder per scenario, each with a `README.md` and a `SOLUTION.md`. [ScenarioTests](./ECommerce.Tests/Workshop/ScenarioTests.cs) checks that each scenario turns on its faults only for its named customers, [DeveloperToolsTests](./ECommerce.Tests/Workshop/DeveloperToolsTests.cs) the switches, and [ShopperTests](./ECommerce.Tests/Workshop/ShopperTests.cs) the shopper.
- For the agents, the `workshop` and `workshop-services` Compose profiles start four read-only MCP servers: Grafana MCP with `--disable-write`, Postgres MCP Pro in restricted mode with a read-only database user ([agent-role.sql](./docker/mcp/postgres/agent-role.sql)), Kafbat UI's MCP on a read-only cluster, and the RabbitMQ MCP server without its mutative tools. The RabbitMQ MCP server ships no image and its own HTTP mode listens only inside its container, so it runs over stdio in supergateway's image with uv, which installs it on start with `--exclude-newer`: only package versions released by that date, so everybody gets the same dependencies on any day. Two bridges ([supergateway](https://github.com/supercorp-ai/supergateway)) serve the SSE-only servers over Streamable HTTP, for Codex, OpenCode and Antigravity. [.mcp.json](./.mcp.json), [.codex/config.toml](./.codex/config.toml), [opencode.json](./opencode.json) and [.agents/plugins/ecommerce-workshop/mcp_config.json](./.agents/plugins/ecommerce-workshop/mcp_config.json) connect Claude Code, Codex, OpenCode and Antigravity to them, and to a fifth server, `aspire`, which the Aspire CLI runs with `aspire agent mcp` when the shop runs under the AppHost. `AGENTS.md` tells the agent what the sample is and how to use each server.

### Testing the application

#### Module tests

The tests treat each application as a black box. They reach it the way the outside world does: the customer sends HTTP requests, the other modules, the payment provider and the warehouse send messages on the bus, and time passes for the workers. Then they check what the outside world can see: the response, the messages that the application published, and the trace. They use [Ogooreck](https://github.com/oskardudycz/Ogooreck)'s `ApiSpecification`, an `ApiE2ESpecification` in the style of [Emmett](https://github.com/event-driven-io/emmett)'s helper of the same name, on ASP.NET Core's `WebApplicationFactory`. Before you add or change one, read the repository's [ogooreck-tests skill](../../.agents/skills/ogooreck-tests/SKILL.md).

Each application with endpoints has one test class per area next to it, such as [ShoppingCartsApiTests](./Carts/Carts.Api.Tests/CurrentShoppingCarts/ShoppingCartsApiTests.cs) and [OrdersApiTests](./Orders/Orders.Api.Tests/CustomerOrders/OrdersApiTests.cs), with a nested class per endpoint. A test sets the module up with named scenarios: arrays of steps named after the state they lead to. The orders get their order from the cart's `ShoppingCartCheckedOut`, as in production, not from the cart's endpoints:

```csharp
placedOrder = [Publish(CheckedOut(customerId, cartId))];
orderWithFailedPayment = Scenario(placedOrder,
    Publish(new PaymentFailed(orderId.Value, paymentId.Value, time.Now)));
```

```csharp
[Fact]
public Task RetryOrderPayment_Succeeds_WithANewPaymentToAuthorize_AfterThePaymentFailed() =>
    api.Given(orderWithFailedPayment)
        .When(RetryOrderPayment(customerId, orderId))
        .Then([
            ExpectResponse(Accepted),
            ExpectPublished(new AuthorizePayment(retriedPaymentId.Value, orderId.Value, totalPrice, null, null))
        ], ct);
```

`ExpectResponse` checks the status, and optionally the headers and the body. `ExpectError` does the same for problem details. `ExpectPublished` checks the messages that the `When` step published, and `ExpectNothingAppended` and `ExpectNothingPublished` that a step changed nothing. `Publish` is a message arriving on the bus. The ids are known up front: the first order of a customer is `{customerId}-1`. The business logic has its own unit tests next to each module, such as [OrderTests](./Orders/Orders.Tests/OrderTests.cs) and [OrderSagaTests](./Orders/Orders.Tests/OrderSagaTests.cs).

#### Purchases across the modules

The purchases across the modules are scenarios in [PurchaseTests](./ECommerce.Tests/Purchase/PurchaseTests.cs). [ShopApps](./ECommerce.Tests/ShopApps.cs) starts the four applications on one broker, with a movable clock ([Time](./ECommerce.Tests/Time.cs)). The payment provider and the warehouse are the sandboxes: a scenario switches their faults with test steps of [PurchaseRequests](./ECommerce.Tests/Purchase/PurchaseRequests.cs), such as `ProviderRefusesTheFirstCaptureOf(paymentId)`, which post to the sandbox pages, and reads the calls that the sandboxes recorded. Next to the response and the messages, a scenario checks the trace with `ExpectTrace`: each expected span must be somewhere below its parent in a trace that the scenario's steps started. This one shows that the provider's confirmation confirms the order and requests the fulfillment in one trace:

```csharp
[Fact]
public async Task TheProvidersConfirmationConfirmsTheOrderAndRequestsFulfillmentInThePayNowTrace()
{
    await payments.Given(orderWithOpenCheckout)
        .When(ProviderConfirms(paymentId))
        .Then([
            ExpectPublished(
                new PaymentMessages.ConfirmPaymentAuthorization(paymentId.Value, now + AuthorizationValidity, null),
                new PaymentMessages.PaymentAuthorized(orderReference, paymentId.Value, now),
                new OrderMessages.RecordOrderPaymentAuthorization(orderId.Value, paymentId.Value, now),
                new OrderMessages.RequestFulfillment(shipmentId.Value, null)),
            ExpectTrace(Span("handle ConfirmPaymentAuthorization", Span("handle RequestFulfillment"))),
            ExpectCorrelatedTrace(),
            ExpectMetric("ecommerce.order.lead.time",
                new Dictionary<string, string> { ["ecommerce.order.stage"] = "paid" }, 1)
        ], ct);

    Warehouse.RequestsFor(shipmentId).ShouldContain(request => request.StartsWith("request:"));
}
```

`ExpectMetric` checks how much a metric grew during the `When` step: here, one more order that reached the paid stage. `ExpectCorrelatedTrace` is described in [Seeing what happens](#seeing-what-happens-traces-metrics-and-logs).

The same scenarios run on Kafka ([PurchaseOnKafkaTests](./ECommerce.Tests/Purchase/PurchaseOnKafkaTests.cs)) and on RabbitMQ ([PurchaseOnRabbitMQTests](./ECommerce.Tests/Purchase/PurchaseOnRabbitMQTests.cs)), both with PostgreSQL. Both also run [DurablePurchaseTests](./ECommerce.Tests/Purchase/DurablePurchaseTests.cs): scenarios where a subscription fails after its handler ran and handles the event again, switched on with `SubscriptionFaults`. [OrdersAcrossAppsTests](./ECommerce.Tests/Purchase/OrdersAcrossAppsTests.cs) checks the web API of the orders across the applications, such as "Pay now" when Payments.Api can't open the page. After each step, the test waits until every application has caught up, because the handlers run after the request answered. The workers aren't scheduled in the tests (`Workers:Scheduled=false`): `time.Passes(...)` moves the clock and runs them, as the scheduler would.

#### The format of the messages and the web API bodies

The tests above write and read each message with the same code, so they still pass after a property is renamed. What breaks is what holds the old JSON: an event stored before the rename, a message still waiting on the bus, or a client that reads the web API. The contract tests catch that change in the build. They use [Verify](https://github.com/VerifyTests/Verify): each test serializes an example with the bus's JSON options (`MessageSerializer.JsonOptions`) and compares the JSON with the approved snapshot, a `.verified.txt` file next to the test.

Each module has one test class, such as [PaymentContractTests](./Payments/Payments.Tests/PaymentContractTests.cs), with one theory for each kind of message: stored events, commands on the bus and published events, for the external events. Each theory has an example of each of its messages, and checks them one by one:

```csharp
public static TheoryData<string, object> StoredEvents() => Examples(
    new PaymentAuthorizationRequested(PaymentId, ReferenceId, 129.99, At, At.AddMinutes(30)),
    new CheckoutSessionCreated(PaymentId, new Uri("https://checkout.example.com/session/1"), At.AddMinutes(30)),
    new PaymentEvent.PaymentAuthorized(PaymentId, At, At.AddDays(7)),
    new PaymentCaptureRequested(PaymentId, 129.99, At),
    new PaymentEvent.PaymentCaptured(PaymentId, 129.99, At),
    new PaymentCaptureFailed(PaymentId, CaptureFailureReason.UnexpectedError, At),
    new PaymentCanceled(PaymentId, At),
    new PaymentTimedOut(PaymentId, At),
    new PaymentAuthorizationExpired(PaymentId, At)
);

[Theory]
[MemberData(nameof(StoredEvents))]
public Task StoredEvent_KeepsItsFormat(string name, object @event) =>
    Verify(Serialized(@event)).UseParameters(name);
```

Each test class uses fixed values for the dates and the ids, so that the JSON is the same on every run, and names each case after its class, so a failure names the message, for example `PaymentCanceled`. A message with optional properties has two shapes, so it gets two snapshots: the example with all properties, and one with only the required ones, in `CommandOnTheBus_KeepsItsFormatWithOnlyTheRequiredData`. Most commands have both: a sender leaves `Now` empty, and the facade that gets the command sets it.

The web API bodies have their tests next to their documents: [CustomerOrderContractTests](./Orders/Orders.Tests/CustomerOrders/CustomerOrderContractTests.cs) and [OrderStatusContractTests](./Orders/Orders.Tests/OrderStatuses/OrderStatusContractTests.cs). The commands that a facade gets directly are never serialized, so they have no contract: the cart's commands, `RetryOrderPayment`, `CancelOrder` and `RecordCheckoutSession`.

When the JSON differs, the test fails with the difference and writes the new JSON next to the approved file, as `.received.txt`. If the change is intended, replace the approved file with the received one and commit it with the code. The messages on the bus written before the change keep the old format, so the new code must still read them. A new message has no approved file yet: its first run writes one, which you review and commit with the test.

#### Browser tests

The browser tests use [Playwright](https://playwright.dev/dotnet/) and Chromium against the gateway. A step is what a person does on the pages, and [Customer](./ECommerce.Tests/Shop/Customer.cs) and [WarehouseKeeper](./ECommerce.Tests/Shop/WarehouseKeeper.cs) name those steps. Next to the page, a test fails when the browser reports a failed response. This test, from [ShopInBrowserTests](./ECommerce.Tests/Shop/ShopInBrowserTests.cs), goes through the whole purchase:

```csharp
[Fact]
public async Task ACustomerLogsInBuysTwoProductsAndPaysOnTheSandboxPage()
{
    await marty.TypesTheirName();
    await marty.PressesLogIn();
    await marty.AddsToCart(0);
    await marty.AddsToCart(1);
    await marty.ChecksOut();
    await marty.PaysNow();
    await marty.TypesTheTestCard();
    await marty.Pays();
    await warehouse.SendsThePackageOf(marty);
    await marty.WaitsUntilTheOrderIs("Completed");

    await marty.OpensOrders();

    await Expect(shop.Page).ToHaveURLAsync(new Regex($".*/shop/customers/{marty.CustomerId}/orders"));
    await shop.ExpectPageShowing("Marty McFly", "Completed");
    shop.ExpectNoFailedResponses();
}
```

[ShopTelemetryInBrowserTests](./ECommerce.Tests/Shop/ShopTelemetryInBrowserTests.cs) shops in the browser and checks that the order page updates in place (`ExpectUpdatedInPlace`), and that the purchase reaches Grafana as one trace, as metrics and as logs. [SandboxCheckoutInBrowserTests](./Payments/Payments.Api.Tests/Sandbox/SandboxCheckoutInBrowserTests.cs) checks the sandbox payment page. [GatewayTests](./ECommerce.Tests/Shop/GatewayTests.cs) checks that the gateway sends each page to its application.

#### Where the tests run

Run the tests from the repository root, a project at a time or the sample's whole solution:

```shell
dotnet test --project Sample/ECommerce/Orders/Orders.Api.Tests/Orders.Api.Tests.csproj
dotnet test --project Sample/ECommerce/ECommerce.Tests/ECommerce.Tests.csproj
dotnet test --solution Sample/ECommerce/PracticalEventSourcing.slnx
```

The browser tests in `ECommerce.Tests` and `Payments.Api.Tests` run Chromium through Playwright. Install it once after building, from the repository root: `pwsh Sample/ECommerce/ECommerce.Tests/bin/Debug/net10.0/playwright.ps1 install --with-deps chromium`.

The tests of the applications use real PostgreSQL, Kafka and RabbitMQ. The fixtures in [Core.Testing/Fixtures](../../Core.Testing/Fixtures/) use the servers of the `eventsourcing` Docker Compose project when they run, and start them with [Testcontainers](https://testcontainers.com/) when they don't. So running them needs only Docker. Each test application gets its own database schema, so its events, views and checkpoints don't mix with the ones of another test class.

In a dev container, stop the Docker Compose Kafka before you run the Kafka tests. In a dev container, Docker is the host's Docker, and the Compose Kafka advertises `localhost:9092`, which inside the container is the container itself. The tests find that Kafka and fail to reach it. Without it, they start their own Kafka.

[ECommerce.WorkshopKit.Tests](./ECommerce.WorkshopKit.Tests/) checks the workshop setup. [WorkshopComposeTests](./ECommerce.WorkshopKit.Tests/WorkshopComposeTests.cs) starts `docker compose --profile workshop up`, on Kafka and on RabbitMQ, buys through the shop, and checks that the shop and the browser tools answer. [McpTests](./ECommerce.WorkshopKit.Tests/McpTests.cs) connects an MCP client to each server through each agent's config file, and checks that a write is refused. [WorkshopDocsTests](./ECommerce.WorkshopKit.Tests/WorkshopDocsTests.cs) checks the kit's texts: every exercise has its sections and its solution, and every link points to a file. Each Compose run uses its own Compose project and free ports, so it doesn't touch the services you run.

### Seeing what happens: traces, metrics and logs

A purchase goes through four applications and a broker, so the log of one application tells only a small part of it. The applications report what happens with [OpenTelemetry](https://opentelemetry.io/), in three forms:

- a *trace* follows one request through every module. It is a tree of *spans*: one span for each step, such as handling a message or appending to a stream, each with the time it took and *attributes* that describe it;
- *metrics* count and time what happens, for example how many orders were completed in the last hour;
- *logs* are the applications' log lines, each with the id of the trace it belongs to.

The applications send all three over OTLP, OpenTelemetry's protocol, to the address in `Grafana:OtlpEndpoint`. The AppHost, and the Docker Compose `otel` profile, run Grafana LGTM, which receives them: Tempo keeps the traces, Prometheus the metrics and Loki the logs, and Grafana shows them. The AppHost also sends them to the Aspire dashboard. If Grafana doesn't run, the applications work the same, and the exporters stay quiet. Grafana keeps the plugin versions it comes with (`GF_PLUGINS_PREINSTALL_AUTO_UPDATE=false`). By default, about a minute after it starts, Grafana downloads a newer Prometheus plugin and swaps it in, and during the swap the Prometheus queries answer `404 Unable to find datasource plugin`. [HOWTO.md](./HOWTO.md#11-look-at-the-purchase-in-grafana) walks through a purchase in Grafana.

**What a trace shows.** The trace of a checkout starts with the HTTP request and goes through every module that the purchase reaches. Four kinds of spans come from this sample. Their names and attributes follow [Emmett](https://github.com/event-driven-io/emmett)'s, with the prefix `eventdriven.`:

- `handle <message type>`, for each message that a subscription or a queue handles. Its attributes say which message it was (`messaging.message.id`), which purchase it belongs to (`messaging.message.correlation_id`) and which message caused it (`messaging.message.causation_id`).
- `process <handler>`, below `handle <message type>`, for each handler that gets that message, such as `process OrderSaga`. `eventdriven.processor.type` and `eventdriven.processor.name` name it. When one handler fails, its own span shows the error.
- `command.handle`, for each command that [CommandHandler](../../Core.Marten/Commands/CommandHandler.cs) handles: the command type, the stream, the stream's version before and after, the events it appended, and whether it succeeded. A failed command also marks its span as an error, with the exception.
- `eventStore.readStream` and `eventStore.appendToStream`, for each read and append that `CommandHandler` makes: the stream, the events read or appended, and whether it succeeded or hit a version conflict.

**Correlation and causation ids.** These ids are for tracing and diagnostics only. No business decision reads them. Each message and event carries three ids in its metadata:

- its own *message id*;
- a *correlation id*, shared by every message and event that one HTTP request led to, so you can find all of them;
- a *causation id*: the id of the message that was being handled when this one was written, so you can see which message led to which.

An HTTP request gets a new correlation id. So does a message that arrives without ids, with one exception: the commands that come from outside the application, the payment provider's answers, the warehouse's answers and the workers' timeouts, take over the trace and the ids of the last event in the stream they change. So one purchase has two correlation ids. **Check out** starts the first one. **Pay now** is a new HTTP request and starts the second one, and the provider's confirmation and everything after it continue that second one.

While a message is handled, [MessageContext](../../Core/Messaging/MessageContext.cs) keeps its correlation and causation ids in the tracing *baggage*: values that travel with the trace context. Every event that the handler appends and every message that it publishes gets them from there. Marten saves them in each event's metadata, the brokers carry them in the message headers, and the next handler reads them back. Only the ids travel, not where an event is stored: the stream and its positions stay inside the module that owns them. A handler that runs again after a redelivery writes its messages with the same message ids, because each id is derived from the id of the message it handles.

**The customer id.** Each message and event also carries the id of the customer it is for, as `customerId` in its metadata, so you can find everything that one customer caused. It travels the same way as the correlation id. A request to a customer's path, such as `/customers/{customerId}/...` or `/shop/customers/{customerId}/...`, runs for that customer ([CustomerOfTheRequest](./ECommerce.ServiceDefaults/CustomerOfTheRequest.cs)), so the first command of a purchase takes the id from the request. The commands that come from outside the application, such as the provider's `ConfirmPaymentAuthorization` and `CloseUnpaidOrder` from the worker, carry no customer id, and take it over from the last event of the stream they change (`HandleForTheCustomerOfTheStream`). A message published with no customer has none. The id is random, so it carries no personal data.

**Metrics.** The same steps also count and time what happens:

- `eventdriven.command.handling.count` counts the commands by type and status, and the `eventdriven.command.handle` timer times them;
- `eventdriven.eventstore.read.count` and `eventdriven.eventstore.append.count` count the reads and appends by status (`success`, `conflict` or `failure`), and the timers of the same names without `.count` time them;
- `eventdriven.event.appending.count` counts the appended events of each type. The dashboards count orders, payments and shipments with it;
- `eventdriven.processor.handle` times each handler, by type and name;
- `eventdriven.subscription.lag` is the time from appending an event to a subscription handling it. `MartenEventPublisher` records it on every attempt, failed ones too, so a subscription stuck on one event shows a lag that keeps growing. `eventdriven.subscription.lag.max` keeps the longest lag of the last 2 minutes, and `eventdriven.subscription.failed` is 1 while the subscription is failed on an event it keeps retrying;
- `messaging.dead_lettered` counts the messages that a queue moved to its dead-letter destination, and the events that a store subscription set aside.

**Business metrics.** The orders module adds the numbers a shop owner asks about, in [OrderMetrics](./Orders/Orders/OrderMetrics.cs):

- `ecommerce.order.revenue`: the amount charged for each order;
- `ecommerce.order.lead.time`: how long an order took from being placed to being paid, to its package leaving, and to being completed;
- `ecommerce.orders.in.progress`: how many orders are still running;
- `ecommerce.orders.awaiting.payment`: how many orders wait for the customer to pay again.

The orders module records the revenue and the lead times when it appends the order's events. Its `CommandHandler` takes `OrderMetrics.Appended` and calls it once after each successful append, with the events it read before deciding and the events it appended. A store subscription isn't the place for these meters: when it fails after its handler ran, it gets the same event again, and the same order's revenue would count twice. A command that decides no events records nothing, and a command retried after a version conflict records once, for the append that succeeded. The two gauges read the orders' views.

**Why the counters start at 0.** Prometheus shows how much a counter grew between two of its readings. A counter that appears for the first time at 1 has no earlier reading, so that first 1 never shows as growth. For a failed command, that would hide the first failure from the dashboards and the alerts. So the command counters of each module are created at 0 when the application starts, for all the module's commands. The "since the start" totals, such as **Commands handled**, show the counter's value instead of its growth, as Emmett's dashboard does.

**Dashboards.** Three dashboards come with the sample, from [docker/observability/dashboards](./docker/observability/dashboards):

- **Purchases** counts what customers do and what goes wrong: orders, payments and shipments, and, under **Watch out**, the failed commands, version conflicts, timeouts, dead letters and failed message handlers. Under **Business**, it shows the business metrics: how many checkouts became orders and how many orders got paid, the payment failures counted once per payment, the reservations that found a product out of stock, the revenue and the average order value, the orders still running, and how long an order takes to be paid, sent and completed;
- **Commands and event store** shows the command handlers, the event store and how far each subscription lags behind the appends, in the same shape as Emmett's dashboard;
- **Purchase flow** shows the messages published, handled and failed in each channel.

**Alerts.** Grafana loads eight alert rules from [docker/observability/alerting/ecommerce.yaml](./docker/observability/alerting/ecommerce.yaml). The first four watch the purchases themselves, because the servers can look healthy while customers can't buy. The other four watch the applications: their views, their messages, their commands and their web API.

| Alert | Fires when | Fires |
|---|---|---|
| Payments failing | more than 20% of at least 5 payments failed in 15 minutes | after 5 minutes |
| Capture failed | a package left, but the provider refused to charge | at once |
| Money lost | an order closed unpaid, or a payment hold expired before the charge | at once |
| Checkout broken | customers checked out in 10 minutes, but no order was placed | after 2 minutes |
| Views falling behind | one subscription's highest lag is above 5 seconds; the alert names the subscription | after 1 minute |
| Dead letters | a message failed every retry, or a store subscription set an event aside | at once |
| Commands failing | more than 5% of the commands failed in 10 minutes | after 5 minutes |
| HTTP errors | more than 1% of the requests answered with a server error in 5 minutes | after 5 minutes |

A rule that fires at once watches something that needs a person every time it happens. A rule that waits watches a rate, and fires only when the rate stays bad, not on one slow moment. The thresholds are a starting point: set yours from your own traffic. The rules have no contact point, so they show only under **Alerting** in Grafana, as in [step 11 of the how-to](./HOWTO.md#see-the-alert-rules). Add a contact point, such as Slack or e-mail, to be told. Most rules count with `increase`, which needs a sample before the first increment: a counter that appears with its first dead letter or its first refused capture would otherwise count `0`. So Grafana LGTM's Prometheus runs with `--enable-feature=created-timestamp-zero-ingestion` (`PROMETHEUS_EXTRA_ARGS` in the AppHost), which stores a `0` at the counter's start time.

**Testing it.** [PurchaseTests](./ECommerce.Tests/Purchase/PurchaseTests.cs) checks the telemetry of the important purchases, on both brokers. `ExpectTrace` checks the spans and their attributes, and `ExpectMetric` checks how much a metric grew. `ExpectCorrelatedTrace()` reads the spans: it checks that all of them carry one correlation id, and that the span that handled each message sits below the span that handled the message that caused it. If a broker loses the trace context but keeps the id headers, the ids are still right, and only the trace check fails. [ShopTelemetryInBrowserTests](./ECommerce.Tests/Shop/ShopTelemetryInBrowserTests.cs) buys in Chromium, then finds the purchase in Grafana as one trace, as metrics and as logs.

**When something looks wrong.**

- *Grafana shows nothing.* Check that the Grafana resource runs in the Aspire dashboard, or the Docker Compose `otel` profile, and that the applications have `Grafana:OtlpEndpoint`.
- *A purchase forms two traces.* That is expected: **Pay now** is a new HTTP request, with its own trace and its own correlation id. To find both, search by the order's stream: `{ span.eventdriven.stream.name = "Order-<order id>" }`.
- *A panel shows no data after one purchase.* Prometheus needs two samples of a series to show an increase. The timers, such as the HTTP requests, start at 1, so their first request doesn't show. The next one does.
- *A message ends up in a dead-letter destination.* The **Dead letters** panel on **Purchases** names the queue and the message type, and the message's trace in Tempo has the exception of each attempt.

### Documenting the messages

#### What to document, and why

A team that wants to call another module's web API needs to know its endpoints. [OpenAPI](https://www.openapis.org/) is a standard format for that: a JSON file that lists each endpoint, what it takes and what it returns. Such a file is called an *OpenAPI document*. Tools read it: Scalar shows it as a page where you can call each endpoint, and code generators make clients from it.

Messages need the same, and more. They have no URLs to list. A team that wants to use a module's messages needs to know which channels exist, which messages travel on each channel, what each message contains and means, and which module sends or receives it. Without a written answer, they read the code or ask. [AsyncAPI](https://www.asyncapi.com/) is the standard format for that, and an *AsyncAPI document* is a JSON file in that format. This is a shortened part of the payments module's document, [asyncapi-payments.json](./eventcatalog/specs/asyncapi-payments.json):

```json
{
  "asyncapi": "3.1.0",
  "info": {
    "description": "Payments through a payment provider. The customer authorizes a payment on the provider's page. The shop charges the customer later, or cancels the payment. It answers on payments-responses."
  },
  "operations": {
    "payments-responses_send_onAuthorized": {
      "action": "send",
      "channel": { "$ref": "#/channels/payments-responses" },
      "description": "Tells the requester that the payment is authorized.",
      "messages": [{ "$ref": "#/channels/payments-responses/messages/paymentAuthorized" }]
    }
  },
  "components": {
    "messages": {
      "paymentAuthorized": {
        "title": "PaymentAuthorized",
        "description": "The payment is authorized: the payment provider keeps the amount for the requester. The customer is not charged yet.",
        "payload": { "$ref": "#/components/schemas/paymentAuthorized" }
      }
    }
  }
}
```

It says: the payments module *sends* `PaymentAuthorized` on the `payments-responses` channel, what that message means, and where to find its fields (`referenceId`, `paymentId`, `authorizedAt`). The full document has every channel, operation and message of the module. Scalar, from [step 8 of the how-to](./HOWTO.md#8-read-the-messages-in-scalar), shows such a document as a page.

One document describes one module. But some questions span all modules: "who reads `PaymentFailed`?", "what does the orders module depend on?", "which team owns the shipments?". [EventCatalog](https://www.eventcatalog.dev/) answers them. It is a tool that reads many OpenAPI and AsyncAPI documents and builds one website from them. The website shows each module as a *service*, every message with the services that send and receive it, diagrams of how the services connect, and the team that owns each service.

#### Writing the documents from the code

Each application writes its documents from the code while it runs, so they can't drift from it:

- **OpenAPI**, for the web API. [Microsoft.AspNetCore.OpenApi](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/overview) writes one document per module with endpoints: `/openapi/shopping_carts.json` on Carts.Api and `/openapi/orders.json` on Orders.Api. Payments.Api also has `/openapi/payments.json`, for the checkout-session endpoint that Orders.Api calls. The tag on each group of endpoints names its module, for example "Orders".
- **AsyncAPI**, for the messages. [Bielu.AspNetCore.AsyncApi](https://github.com/bielu/Bielu.AspNetCore.AsyncApi) reads attributes in the code and writes one document per module: `/asyncapi/{module}.json`, such as `/asyncapi/payments.json` on Payments.Api.

Each application also serves [Scalar](https://scalar.com/) at `/scalar/`, which shows its documents. [ApiDocumentation](./ECommerce.ServiceDefaults/ApiDocumentation.cs) in ECommerce.ServiceDefaults sets both up the same way in every application.

Each module describes its operations in one class per channel group, such as [PaymentsMessageHandlers](./Payments/Payments/Messaging/PaymentsMessageHandlers.cs): one method per operation, with the channel it uses, whether the module receives or sends the message, and what the message means:

```csharp
[AsyncApi("payments")]
public class PaymentsMessageHandlers
{
    [Channel("payments-requests")]
    [ReceiveOperation(typeof(AuthorizePayment), OperationId = "payments-requests_receive_authorizePayment",
        Description = "Records a payment that waits for the customer to authorize it on the payment provider's page.")]
    [Message(typeof(AuthorizePayment), Title = nameof(AuthorizePayment),
        Description =
            "Asks for a payment of the amount. The payment waits until the customer authorizes it on the payment provider's page.")]
    public void AuthorizePayment(AuthorizePayment command) => throw new NotImplementedException();

    // ...
}
```

These classes only describe the messages; the handlers are the facades, forwarders and the saga registered in each module's `Config`. The operation ids follow the JVM sample's names, such as `orders-payments-responses_receive_onPaymentAuthorized`, so the documents of both samples match. [JvmDocumentsComparisonTests](./ECommerce.Tests/Documents/JvmDocumentsComparisonTests.cs) compares each .NET document with the JVM one.

`ApiDocumentation` shapes the documents with a few conventions:

- it adds `x-eventcatalog-message-type` to each message: `event` for the external events, `command` for the rest. AsyncAPI has only messages, and EventCatalog reads this field to tell commands from events. In the web API, a `GET` is a query and every other method a command.
- AsyncAPI has no place for the channel that a queue reads and the pattern it binds with. So the orders document writes them into the description of each queue that reads another channel, such as "Bound to `payments-responses` with `ecommerce.order.*`." on `orders-payments-responses`.
- each document lists three servers: `kafka`, `rabbitmq` and `in-memory`. The channels are the same on all of them, so the document doesn't change with `Messaging:Bus`. AsyncAPI allows only its known protocols as binding names, and other names only with the `x-` prefix, so each operation and message gets an `x-in-memory` binding.

#### Building the catalog from the documents

The catalog lives in the [eventcatalog](./eventcatalog/) folder. EventCatalog is a Node.js application. Building it takes three steps:

1. **Save the documents.** `dotnet run --project Sample/ECommerce/ECommerce.EventCatalog` starts each application in memory, downloads the six documents (two OpenAPI, four AsyncAPI) and saves them to [eventcatalog/specs](./eventcatalog/specs/).
2. **Write the catalog's pages.** The same command then runs `npm run generate`: EventCatalog's two generators, `@eventcatalog/generator-openapi` and `@eventcatalog/generator-asyncapi`, read the saved documents and write one Markdown page for each service and each message to [eventcatalog/domains](./eventcatalog/domains/). [eventcatalog.config.js](./eventcatalog/eventcatalog.config.js) tells them which document belongs to which service, and which subdomain each service belongs to. Each module is a bounded context, so each one gets its own subdomain, named after the module. Its service is the module's id with `-service`, as in EventCatalog's examples, because a subdomain and a service can't share an id:

   ```js
   const modules = [
     { id: 'shopping-carts', name: 'Shopping carts', spec: 'shopping_carts', web: true, domain: { id: 'shopping-carts', name: 'Shopping carts', version: '1.0.0' } },
     { id: 'orders', name: 'Orders', spec: 'orders', web: true, domain: { id: 'orders', name: 'Orders', version: '1.0.0' } },
     // ...
   ];
   ```

3. **Build the website.** `npm run build` in the `eventcatalog` folder turns the pages into a static website in `eventcatalog/dist`, with Astro, the site builder under EventCatalog. `npm run preview` serves it on <http://localhost:3001>. The AppHost builds the same website into a container and links it from its dashboard.

The generators connect the documents like this:

- **A module becomes a service.** The shopping carts and orders modules have two documents each, OpenAPI and AsyncAPI. Both map to the same service id, so the service shows the module's endpoints and its messages together.
- **Operations become "sends" and "receives".** An operation with `"action": "send"` makes the message one that the service sends, and `"action": "receive"` one that it receives.
- **The same message name links the sender to the receiver.** The payments document has `paymentAuthorized` in a `send` operation, and the orders document has the same name in a `receive` operation (`orders-payments-responses_receive_onPaymentAuthorized`). So the catalog shows that payments sends `PaymentAuthorized` to orders. This is why each module's document also has the messages it receives from other modules.
- **`x-eventcatalog-message-type` sorts the messages** into commands, events and queries.
- Each message's page is stored under the service that sends it: `AuthorizePayment` is in `orders-service/commands`, because the saga sends it.
- **Each channel gets a page**, in [channels](./eventcatalog/channels/), with its address and the protocols that carry it: `parseChannels: true` in the configuration turns this on.

#### How the modules fit together

The generated pages describe each module on its own: its endpoints and its messages. They don't say how the modules depend on each other, how a purchase goes through them, or what their words mean. No document in the code holds that, so this sample writes those pages by hand, in the same `eventcatalog` folder.

**The context map.** Each module is a *bounded context*: a part of the shop with its own model and its own words. A *context map* shows how the contexts depend on each other. The sample uses the terms of [DDD-Crew's context mapping](https://github.com/ddd-crew/context-mapping):

- *upstream* and *downstream*: the upstream context's changes affect the downstream one, and not the other way round;
- *open host service* with a *published language* (OHS + PL): the upstream context offers a documented contract that anyone can use. Here that's each module's commands and external events, documented in its AsyncAPI document;
- *anti-corruption layer* (ACL): the downstream context translates the upstream model into its own, so the upstream model doesn't leak in. Here that's `OrderSaga` for the orders module, and `IPaymentGateway` and `IFulfillmentService` for the outside systems;
- *customer and supplier*: two teams where the downstream team's needs go into the upstream team's plans. Here the orders team is the customer of the payments and shipments teams.

EventCatalog has no context map view of its own, so the map is a [diagram page](./eventcatalog/diagrams/context-map/index.mdx) in Mermaid, which the [E-Commerce domain](./eventcatalog/domains/e-commerce/index.mdx) lists under its diagrams. It shows the four contexts and the two outside systems. Each arrow goes from the upstream context to the downstream one, and its label names the pattern on each side. The domain page explains each relationship.

EventCatalog's *system context diagram* is a different view: it draws the contexts as systems, with the customer who uses them, in the way of a C4 system context diagram. Each context has a system page for it, such as [orders-system](./eventcatalog/domains/orders/systems/orders-system/index.mdx), and so does each [outside system](./eventcatalog/systems/). A system page names its service, its `relationships` and the `actors` that use it.

**The purchase flow.** The [purchase flow](./eventcatalog/domains/orders/flows/purchase/index.mdx) shows the steps of a purchase across the contexts, with what the shop undoes when a step fails. Its page also has the sequence diagrams from this README.

**Each context's own pages.** Each subdomain's page starts with a short overview, which the generators keep. Next to it:

- `ubiquitous-language.mdx` is the context's dictionary: its words, such as *hold*, *capture* or *compensation*, and what each one means there;
- an *entity* page describes the context's aggregate, such as [order](./eventcatalog/domains/orders/entities/order/index.mdx): its state and its state diagram. The order's `paymentId` and `shipmentId` point to the other aggregates, so EventCatalog's entity map draws those links.

**The data stores.** EventCatalog calls data stores *containers*. The [two of them](./eventcatalog/containers/) are the event store and the projections database. Each module runs in its own application, with its own streams and views. Each service lists them in `writesTo` and `readsFrom`, and each system in `containers`.

#### Changing and checking the catalog

The catalog is documentation as code: the pages in `domains` are kept in the repository, next to the hand-written [teams](./eventcatalog/teams/) and [users](./eventcatalog/users/) that own the services. Each service's `owners` in `eventcatalog.config.js` names its team. When the generators run again, they update the pages from the documents, but keep what the pages already have: each service's owners, each message's badges, and messages that are no longer in the documents. So after you change a service's `owners` or an endpoint's tag, or rename or remove a message, delete that service's folder, such as `domains/payments/services/payments-service`, and generate it again. Then add its `writesTo` and `readsFrom` back, as the other services have them. Don't delete the whole `domains` folder: it holds the hand-written pages too.

`npm test` in the `eventcatalog` folder builds the catalog's preview and checks it in Chromium with [Playwright](https://playwright.dev/), with the tests in [eventcatalog/tests](./eventcatalog/tests/). It checks that:

- the context map and the domain diagram draw the four contexts, and each subdomain holds its module and has its dictionary;
- each entity page lists the aggregate's state and draws its states, and the entity map links the aggregates;
- the event store shows every module, a channel page shows its address, and the purchase flow has its steps and diagrams;
- each service lists what it sends and receives and shows its team, and the listings have every command, event and query;
- each document's page shows its endpoints or channels, and the browser reports no errors.

### Where the code lives

Each module has four projects: the module itself, such as [Payments/Payments](./Payments/Payments/), its application, such as [Payments/Payments.Api](./Payments/Payments.Api/), and their tests, `Payments.Tests` and `Payments.Api.Tests`. The module keeps its entity, its decider, its facade and its `Config` at the top of its folder. The orders module keeps `OrderSaga` there too. Its commands, its events, its external events, the copies of the other modules' messages it uses and the classes that describe its operations for AsyncAPI live in its `Messaging` folder. The small types that only make sense with their entity live inside it: the order's statuses in `Order`, the payment's status next to `Payment`. Everything else sits in a feature folder named after what it does in the business. A view that a query reads sits in a folder named after the query, with its document and its projection:

| Module | Feature folders |
|---|---|
| orders | `CustomerOrders` (`CustomerOrders`), `OrderStatuses` (`OrderStatuses`), `Pending` (`PendingOrders`, the orders still in progress), `Unpaid` (the orders waiting for the customer to pay again, and their worker) |
| payments | `Authorization` (the provider calls around the Checkout Session, the time-out and the expiry, and their workers), `Capture`, `External`, `Sandbox` (the payment provider when the shop runs) |
| shipments | `Fulfillment` (the fulfillment service), `External`, `Sandbox` (the warehouse when the shop runs) |
| shopping carts | `GettingCart` (`Cart`), `CurrentCart` (`CustomerShoppingCarts`, the customer's open cart), `CurrentShoppingCarts` (the cart's view and the demo products), `Pricing`, `Products`, `External` |

`External` holds the module's forwarder and the summary projection that the forwarder reads. Each application serves its web API, its pages and its sandbox pages: the `Shop` folders of Carts.Api and Orders.Api hold the pages, and the `Sandbox` folders of Payments.Api and Shipments.Api the sandbox pages. Shipments has no web API of its own, because no person sends it a command: the customer sees the carrier and the tracking number on the order status page. [ECommerce.ServiceDefaults](./ECommerce.ServiceDefaults/) holds what every application shares: OpenTelemetry, the health checks, `CustomerOfTheRequest` and the API documentation. [Shop.Pages](./Shop.Pages/) holds the layout and header of the shop's pages, [ECommerce.Gateway](./ECommerce.Gateway/) the gateway, [ECommerce.AppHost](./ECommerce.AppHost/) the Aspire start, [ECommerce.EventCatalog](./ECommerce.EventCatalog/) the program that saves the documents for the catalog, [ECommerce.Workshop](./ECommerce.Workshop/) the scenarios and the `/workshop` endpoints that switch their faults, and [ECommerce.Shopper](./ECommerce.Shopper/) the shopper. The Developer tools page and the named customers' login sit in Carts.Api's `Workshop` folder. The code that knows nothing about the shop lives in the repository's `Core` projects, and the applications plug it in: [Core](../../Core/) has the message bus contract, the in-memory bus, the serializer, the routes, the message context, the long-polling reads and the bus's faults in `Messaging/Faults`; [Core.Marten](../../Core.Marten/) the command handler, the Marten subscription and its faults in `Subscriptions/Faults`; [Core.Kafka](../../Core.Kafka/) and [Core.RabbitMQ](../../Core.RabbitMQ/) the buses; [Core.WebApi](../../Core.WebApi/) the conditional HTTP reads; and [Core.Testing](../../Core.Testing/) the test fixtures. The tests of a whole purchase, which cross the applications, sit in [ECommerce.Tests](./ECommerce.Tests/), and the tests of the workshop setup in [ECommerce.WorkshopKit.Tests](./ECommerce.WorkshopKit.Tests/).

### What this sample doesn't cover

- **There is no real sign-in.** The login asks only for a name, and the customer id is part of the URL. A real shop takes the customer from the signed-in account.
- **There is no delivery and payment form.** On Shopify, the customer chooses the delivery and the payment method after "Check out", and the order is placed only at "Pay now". Here `CheckOutShoppingCart` places the order at once, and the provider's page offers the payment methods.
- **There are no webhook endpoints.** The payment provider and the fulfillment service answer through the sandboxes, in the running shop and in the tests, sending the commands their webhooks would cause.
- **Carts are never anonymous.** The customer is logged in from the first product, as on Allegro. Shopify and WooCommerce also let a guest fill a cart and merge it into the account's cart at login.
- **A rejected fulfillment request cancels the order.** A real shop gives the order back to the merchant, who can try another warehouse.
- **The order does not wait for the delivery.** A delivery that never happens has no consequence for the order.
- **A sent package has no return path.** Returns and refunds are a process of their own.
- **Partial reservations do not exist.** A reservation covers every product or none.
- **Money is a `double`.** Prices and totals are rounded to whole cents. A real shop would use `decimal` and a currency.
- **The sandboxes forget on restart.** The sandbox payment provider and warehouse keep their sessions, packages and faults in memory, so a restart of Payments.Api or Shipments.Api loses the open checkout pages and the waiting packages.
