# Incident 06: the solution

Words from the kit's list used here: [store subscription and checkpoint](../../README.md#store-subscription-and-checkpoint).

The customer is Lea.

## What happened

The store subscription `order-statuses` read Lea's `OrderPaymentCaptured`, the event that says her money was taken. It is the only subscription that handles that event. It handled it and then tried to save its work and its checkpoint in one database transaction. PostgreSQL refused to commit that transaction once, with a serialization failure: `could not serialize access due to read/write dependencies among transactions`. So the transaction rolled back, the subscription handled the event again, and the second time the commit worked.

## How you can see it

- **Loki:** one error from `order-statuses`, with the line that says it continues from its checkpoint. Its stack trace starts with `CannotAcquireLockException: Hibernate transaction: Unable to commit against JDBC Connection` and is caused by PostgreSQL's serialization failure.
- **Grafana and pgweb:** the counter `ecommerce_order_revenue_dollars_sum` equals the sum of the stored captures, `select sum((message_data->>'amount')::numeric) from messages where message_type like '%OrderPaymentCaptured'`, and `ecommerce_order_revenue_dollars_count` equals their number. That comparison is exact; the **Revenue** panel on the **Purchases** dashboard uses `increase()`, which estimates, so one order's amount doesn't show in it as a clear step.
- **Tempo:** two `handle OrderPaymentCaptured` spans with Lea's message id, one to two seconds apart: the first with the error, the second without. Under each, `project OrderStatuses` ends without an error: the handling worked, and the commit after it failed.
- **pgweb:** every view of Lea's order is right, and every checkpoint has moved past her event. Her `order_status` row has `version` 7, the position of the last event in her order stream: each event was applied once.

## Does anything need to change?

**No.** A serialization failure is an error that PostgreSQL expects the client to retry, and the subscription did. Nothing was counted twice, for two reasons.

- The subscription writes to its view in the same transaction as its checkpoint. When the transaction failed, the write to the view was undone too. The second try wrote it once.
- The revenue isn't counted by a subscription at all. The shop counts it when the order's events are stored, and a subscription's retry doesn't store them again.

In the code: the view and the checkpoint share one transaction in [SubscriptionCheckpoints.java:48-65](../../../src/main/java/io/eventdriven/core/subscriptions/SubscriptionCheckpoints.java#L48-L65), and the revenue is counted when events are stored, in [CommandHandler.java:142](../../../src/main/java/io/eventdriven/core/commands/CommandHandler.java#L142) and [OrderMetrics.java](../../../src/main/java/io/eventdriven/ecommerce/orders/OrderMetrics.java#L25). The sample's README explains it in [Seeing what happens: traces, metrics and logs](../../../README.md#seeing-what-happens-traces-metrics-and-logs).

## Asking the agent

With only the `grafana` server, the agent can read traces, metrics, logs and alerts. That shows the error, the failed `handle OrderPaymentCaptured` span and the one that handled the same message id again one to two seconds later, and the revenue going up once. It doesn't show whether the views are right: they are in the database, and the `grafana` server can't read it.

With all four servers, the agent can also read Lea's views and the checkpoints with the `postgres` server.

Check its answers against these facts:

- **Revenue** grew by Lea's amount once.
- Each view holds Lea's order once, and every checkpoint has moved past her event.
- PostgreSQL refused the commit after the handler ran, but the failed transaction undid the write to the view, so nothing was applied twice.
