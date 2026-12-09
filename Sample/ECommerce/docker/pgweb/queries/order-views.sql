-- pgweb: host="postgres(-db)?" title="Views of one order" mode="readonly"
-- Shows the views of the latest order. To see another order, put its stream id in place of the select in the first line,
-- for example: with picked(id) as (values ('Order-...'))
with picked(id) as (select id from orders_management_read.mt_doc_orderstatusdocument order by data->>'PlacedAt' desc limit 1)
select 'order status' as view, data as document from orders_management_read.mt_doc_orderstatusdocument join picked using (id)
union all
select 'customer order', data from orders_management_read.mt_doc_customerorderdocument join picked using (id)
union all
select 'pending order', data from orders_management_read.mt_doc_pendingorder join picked using (id)
union all
select 'order awaiting payment', data from orders_management_read.mt_doc_orderawaitingpayment join picked using (id);
