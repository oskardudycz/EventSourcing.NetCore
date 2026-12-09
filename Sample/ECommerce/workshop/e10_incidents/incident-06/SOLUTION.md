# Incident 06: the solution

Words from the kit's list used here: [store subscription and checkpoint](../../README.md#store-subscription-and-checkpoint).

The customer is Lea.

## What happened

The store subscription `order-statuses` read Lea's `OrderPaymentCaptured`, the event that says her money was taken. It is the only subscription that handles that event. It handled it and then tried to save her order status. PostgreSQL refused to commit that transaction once, with a serialization failure: `could not serialize access due to read/write dependencies among transactions`. So the transaction rolled back, the subscription stayed at its checkpoint and handled the event again, and the second time the commit worked.

## How you can see it

- **Loki:** one error from `order-statuses` under `{service_name="orders"}`, "Subscription 'order-statuses' failed; it continues from its checkpoint in … ms". Its exception is PostgreSQL's serialization failure, `40001`.
- **Grafana and pgweb:** the counter `ecommerce_order_revenue_dollars_sum` equals the sum of the stored captures, `select sum((data->>'Amount')::numeric) from orders_management_write.mt_events where type = 'order_payment_captured'`, and `ecommerce_order_revenue_dollars_count` equals their number. That comparison is exact; the **Revenue** panel on the **Purchases** dashboard uses `increase()`, which estimates, so one order's amount doesn't show in it as a clear step.
- **Tempo:** two `handle OrderPaymentCaptured` spans with Lea's message id, one to two seconds apart: the first with the error, the second without. The first failed at the commit, after the handling had built her order status.
- **pgweb:** every view of Lea's order is right, and every checkpoint has moved past her event. Her row in `orders_management_read.mt_doc_orderstatusdocument` has `Version` 7, the version of the last event in her order stream: each event was applied once.

## Does anything need to change?

**No.** A serialization failure is an error that PostgreSQL expects the client to retry, and the subscription did. Nothing was counted twice, for two reasons.

- The failed transaction undid the write to the view. The view also keeps the version of the last event it applied, and the subscription skips an event that the view already has. So the second try wrote it once, and a third would have changed nothing.
- The revenue isn't counted by a subscription at all. The shop counts it when the order's events are stored, and a subscription's retry doesn't store them again.

In the code: the subscription skips what the view already has in [OrderStatusesSubscription.cs:26](../../../Orders/Orders/OrderStatuses/OrderStatusesSubscription.cs#L26), and retries a failure that may go away in [MartenEventPublisher.cs:32](../../../../../Core.Marten/Subscriptions/MartenEventPublisher.cs#L32). The revenue is counted when events are stored, in [CommandHandler.cs:156](../../../../../Core.Marten/Commands/CommandHandler.cs#L156) and [OrderMetrics.cs](../../../Orders/Orders/OrderMetrics.cs). The sample's README explains it in [Seeing what happens: traces, metrics and logs](../../../README.md#seeing-what-happens-traces-metrics-and-logs).

## Asking the agent

With only the `grafana` server, the agent can read traces, metrics, logs and alerts. That shows the error, the failed `handle OrderPaymentCaptured` span and the one that handled the same message id again one to two seconds later, and the revenue going up once. It doesn't show whether the views are right: they are in the database, and the `grafana` server can't read it.

With all four servers, the agent can also read Lea's views and the checkpoints with the `postgres` server.

Check its answers against these facts:

- **Revenue** grew by Lea's amount once.
- Each view holds Lea's order once, and every checkpoint has moved past her event.
- PostgreSQL refused the commit after the handler ran, but the failed transaction undid the write to the view, so nothing was applied twice.
