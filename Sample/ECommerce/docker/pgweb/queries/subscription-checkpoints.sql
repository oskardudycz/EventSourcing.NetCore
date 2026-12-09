-- pgweb: host="postgres(-db)?" title="Subscription checkpoints" mode="readonly"
-- Each module's store subscriptions with their last processed event, next to the last event in that module's store.
select 'carts' as module, name as subscription, last_seq_id as last_processed_seq_id,
       (select max(seq_id) from carts_management_write.mt_events) as last_seq_id_in_store
from carts_management_write.mt_event_progression where name not like 'HighWater%'
union all
select 'orders', name, last_seq_id, (select max(seq_id) from orders_management_write.mt_events)
from orders_management_write.mt_event_progression where name not like 'HighWater%'
union all
select 'payments', name, last_seq_id, (select max(seq_id) from payments_management_write.mt_events)
from payments_management_write.mt_event_progression where name not like 'HighWater%'
union all
select 'shipments', name, last_seq_id, (select max(seq_id) from shipments_write.mt_events)
from shipments_write.mt_event_progression where name not like 'HighWater%'
order by module, subscription;
