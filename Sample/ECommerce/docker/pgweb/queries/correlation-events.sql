-- pgweb: host="postgres(-db)?" title="Events of one correlation id" mode="readonly"
-- Shows the events of the latest event's correlation id, from every module, in the order they were stored.
-- To follow another one, put it in place of the subquery, for example: where correlation_id = '...'
with events as (
    select 'carts' as module, * from carts_management_write.mt_events
    union all select 'orders', * from orders_management_write.mt_events
    union all select 'payments', * from payments_management_write.mt_events
    union all select 'shipments', * from shipments_write.mt_events
)
select timestamp, module, seq_id, stream_id, type, correlation_id, causation_id, id as event_id
from events
where correlation_id = (select correlation_id from events order by timestamp desc limit 1)
order by timestamp, seq_id;
