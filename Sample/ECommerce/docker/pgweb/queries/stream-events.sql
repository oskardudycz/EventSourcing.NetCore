-- pgweb: host="postgres(-db)?" title="Events of one stream, with their metadata" mode="readonly"
-- Shows the stream of the latest event. To see another stream, put its id in place of the subquery,
-- for example: where stream_id = 'Order-...'
with events as (
    select 'carts' as module, * from carts_management_write.mt_events
    union all select 'orders', * from orders_management_write.mt_events
    union all select 'payments', * from payments_management_write.mt_events
    union all select 'shipments', * from shipments_write.mt_events
)
select module, stream_id, version, seq_id, type, id as event_id, correlation_id, causation_id,
       data, headers, timestamp
from events
where stream_id = (select stream_id from events order by timestamp desc limit 1)
order by version;
