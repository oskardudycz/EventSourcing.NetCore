-- pgweb: host="postgres(-db)?" title="Events of one purchase" mode="readonly"
-- Shows the events of the latest order's purchase: its cart, order, payments and shipment, in the order they were stored.
-- To see another purchase, put the end of its order id, after the last ':', in place of the select in the line that starts with 'picked'.
-- The order page shows the order id, for example: picked(tail) as (values ('<customer id>-1'))
with events as (
    select 'carts' as module, * from carts_management_write.mt_events
    union all select 'orders', * from orders_management_write.mt_events
    union all select 'payments', * from payments_management_write.mt_events
    union all select 'shipments', * from shipments_write.mt_events
),
picked(tail) as (select split_part(data->>'OrderId', ':', 4)
                 from orders_management_read.mt_doc_orderstatusdocument order by data->>'PlacedAt' desc limit 1)
select timestamp, module, stream_id, version, seq_id, type, id as event_id, correlation_id, causation_id,
       data, headers
from events, picked
where stream_id in ('urn:ecommerce:cart:' || tail, 'Order-' || tail, 'urn:ecommerce:payment:' || tail,
                    'urn:ecommerce:shipment:' || tail)
   or stream_id like 'urn:ecommerce:payment:' || tail || '-%'
order by timestamp, seq_id;
