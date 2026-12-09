# Incident 03: the solution

Words from the kit's list used here: [store subscription and checkpoint](../../README.md#store-subscription-and-checkpoint), [dead letter](../../README.md#dead-letter), [our facts and their rumours](../../README.md#our-facts-and-their-rumours).

The customer is Olga. Her case is the same as Finn's in [exercise 5](../../e05_delivery-guarantees/SOLUTION.md#4-finns-package-and-the-order-statuses).

## What happened

The warehouse sent Olga's package with a tracking number of 313 characters. The shipments module recorded it, and the orders module stored `OrderPackageSent` with it. The order page reads a view, the order statuses, and its column for the tracking number holds 255 characters. So PostgreSQL refused to write Olga's package to the view, the same way on every attempt.

The store subscription `order-statuses` tried three times, then set the event aside as a dead letter, with the reason, and went on with the next event. So Olga's order page misses her package, while every other customer's page keeps updating.

## How you can see it

- **The shop and Scalar:** Olga's order status has no package and no tracking number. Her later events, such as `OrderCompleted`, do reach it.
- **pgweb:** Olga's order stream has `OrderPackageSent` with the long tracking number. `orders_management_write.mt_doc_deadletterevent` has that event for `order-statuses`, with its sequence and the exception in `data`: the type `MartenCommandException` and the message "Failure to apply event #<sequence> …". The `order-statuses:All` checkpoint in `orders_management_write.mt_event_progression` is past it.
- **Loki:** "Subscription 'order-statuses' failed; it continues from its checkpoint in … ms" twice, with the same PostgreSQL error, then "Subscription 'order-statuses' dead-lettered the event at <sequence> after 3 attempts; it goes on with the next one", all under `{service_name="orders"}`.
- **Tempo:** in the trace of Olga's package, three `handle OrderPackageSent` spans with that error, the attempts of `order-statuses`. A fourth, without an error, is another subscription handling the same event.
- **Grafana:** the alert **Dead letters** fires. **Views falling behind** doesn't: the subscription went on, so its lag stays short.

## Does anything need to change?

**Yes.** The view has to hold what the warehouse sends, or the shipments module has to check the warehouse's data before it records it: what an outside system sends is a rumour until the module makes it its own fact. Then Olga's dead-lettered event has to be handled again. The shop can't do that yet: the dead letter only says which event and why.

Why the subscription set the event aside instead of retrying it: the database refuses this write the same way every time. Retrying it forever would stop the order pages of every customer after Olga, for good. A failure that may go away, such as a lost connection or an unreachable broker, it keeps retrying. Setting an event aside works only with a record of it and someone who watches: the dead letter, the log and the alert are that record.

## Asking the agent

With only the `grafana` server, the agent can read traces, metrics, logs and alerts. That shows the three failed attempts on Olga's `OrderPackageSent`, the PostgreSQL error, the dead-letter line and the **Dead letters** alert. It doesn't show the dead letter's row, Olga's events or her order status: they are in the database, and the `grafana` server can't read it.

With all four servers, the agent can also read `orders_management_write.mt_doc_deadletterevent`, Olga's order stream and her row in `orders_management_read.mt_doc_orderstatusdocument` with the `postgres` server.

Check its answers against these facts:

- The order statuses didn't stop: only Olga's package is missing from hers, because her `OrderPackageSent` was set aside.
- The cause is the warehouse's tracking number, longer than the view's column, not the database being down: the other writes to the same database work.
- Her page is right only after the view can hold the tracking number and her event is handled again.
