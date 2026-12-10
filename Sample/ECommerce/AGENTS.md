# E-commerce sample: instructions for agents

This folder is the e-commerce sample: an online shop built with Event Sourcing in .NET and Marten, split into four modules (shopping carts, orders, payments, shipments) that run as separate apps behind one gateway and talk through a message bus. People open it in the workshop "Light and dark side of event-driven architecture" and ask you to find, explain and diagnose what the running shop does. The exercises are in `workshop/`.

These instructions are for helping workshop attendees diagnose the running shop. When you are asked to change the sample's code, tests or documentation, follow the repository's root `AGENTS.md` instead, and ignore the rule about `Scenarios.cs` and the solutions below.

## How to answer

- Answer from evidence. For each claim, say which tool call or file shows it: the TraceQL query and the span, the SQL query and the rows, the topic and the record's headers, the catalog page.
- If no tool shows it, say so, and say what would show it. Don't fill the gap with what the code usually does.
- An HTTP request starts a new trace and a new correlation id. A command from outside the shop, such as the sandbox provider's or warehouse's answer or a worker's timeout, takes over the trace and the correlation id of the last event in the stream it changes. So the events it causes join that stream's flow, and its own trace holds only the request.
- Commands aren't stored. Their ids are on the spans (`messaging.message.id`, `messaging.message.correlation_id`, `messaging.message.causation_id`), not in the database.
- Every server below is read-only. Don't try to change data. When a message has to be sent again, tell the person to send it with `POST /messages` in the module's Scalar API reference (for example <http://localhost:8080/orders/scalar/>), with the message's `correlationId`, `causationId` and `customerId` in its headers, so it joins the flow it belongs to.
- While you diagnose, don't read `ECommerce.Workshop/Scenarios.cs` or the exercises' `SOLUTION.md` files in `workshop/`. They name the faults and the answers, so reading them spoils the exercises. When you search the repository, leave them out. Diagnose from what the running shop shows. Claude Code (`.claude/settings.json`), Codex (`.codex/config.toml`), OpenCode (`opencode.json`) and Antigravity (`.agents/plugins/ecommerce-workshop/hooks.json`) deny reading them in a session started in this folder; to change them, start the session at the repository root.

## Where the documentation is

- `README.md`: what the sample does and why, the purchase flow, the order's states, the channels and queues, the alerts.
- `eventcatalog/domains/`: the modules, their messages, who sends and who receives each one, the teams and the ubiquitous language of each module.
- `eventcatalog/specs/`: the OpenAPI documents of the web API and the AsyncAPI documents of the channels. Each running module serves the same through the gateway at `/<module>/openapi/...` and `/<module>/asyncapi/...`, with the Scalar API reference at `/<module>/scalar`, where `<module>` is `carts`, `orders`, `payments` or `shipments`.

## The MCP servers

The workshop's Docker Compose profiles and the Aspire AppHost start the first four; nothing else needs installing. The fifth, `aspire`, needs the Aspire CLI.

### `grafana`: traces, metrics, logs and alerts

Grafana MCP (read-only). Use `search_tempo_traces` and `get_tempo_trace` for traces, `query_prometheus` for metrics, `query_loki_logs` for logs and `alerting_rules_read` for the alerts. The data sources' UIDs are `tempo`, `prometheus` and `loki`.

- A purchase's spans: `{ span.eventdriven.stream.name = "Order-<order id>" }`. The orders module names its streams `Order-<id>`, where `<id>` is the part after the last `:` of the URN, for example `Order-1f0c…-1` for `urn:ecommerce:order:1f0c…-1`. The other modules use the whole URN as the stream name: `urn:ecommerce:cart:<id>`, `urn:ecommerce:payment:<id>` and `urn:ecommerce:shipment:<id>`.
- One flow: `{ span.messaging.message.correlation_id = "<id>" }`. One message: `{ span.messaging.message.id = "<id>" }`. These match the `handle` spans; the correlation id also matches the `command.handle` spans under them. The broker's `send` spans carry only `correlationId`, `causationId` and `customerId`, so open the trace to see the hops.
- Other span attributes: `eventdriven.processor.name` (the class, such as `PaymentExternalEventForwarder`; the logs and the metrics use the subscription's name, such as `MartenEventPublisher`, and `mt_event_progression` adds its shard, `MartenEventPublisher:All`), `eventdriven.command.type`, `eventdriven.stream.version.before` and `.after` (equal when a command appended nothing), `messaging.destination.name`, `customerId`.
- Metrics: `eventdriven_subscription_lag_max_milliseconds` and `eventdriven_subscription_failed` (1 while a subscription is failed on an event it keeps retrying; both by `eventdriven_subscription_name`), `eventdriven_event_appending_count_total` (by `eventdriven_event_type`), `messaging_dead_lettered_total` (by `messaging_destination_name`: a queue, or a store subscription that set an event aside), `ecommerce_order_revenue`.
- Logs: each app logs under its own service name, the same under Docker Compose and Aspire: `carts`, `orders`, `payments`, `shipments` and `gateway`, for example `{service_name="orders"}`. A store subscription that fails three times on the same event in a row logs either "Subscription '<name>' dead-lettered the event at <sequence> after 3 attempts; it goes on with the next one", when the failure happens the same way every time, or "Subscription '<name>' is failed after 3 attempts; it keeps retrying the event".

### `postgres`: stored events, views and checkpoints

Postgres MCP Pro in restricted mode, logged in as a read-only user. Use `execute_sql`. There is one database, `postgres`, with a write schema and a read schema per module: `carts_management_write` and `carts_management_read`, `orders_management_write` and `orders_management_read`, `payments_management_write` and `payments_management_read`, `shipments_write` and `shipments_read`.

- `<write schema>.mt_events`: one row per event, with `seq_id` (the position in that module's store), `stream_id`, `version`, `type` (the event's name, for example `order_placed`), `id` (the event id), `data`, `correlation_id`, `causation_id`, `headers` (with `customerId`, `traceparent` and `baggage`) and `timestamp`. Each module has its own sequence, so to put events of several modules in order, use `timestamp`.
- `<write schema>.mt_doc_deadletterevent`: the events a store subscription set aside, with the event's sequence and the exception in `data`.
- `<write schema>.mt_event_progression`: each store subscription's `name` and `last_seq_id`. A subscription reads events in `seq_id` order, so the event it waits on is the first one in `mt_events` after `last_seq_id`.
- The views are Marten documents in the read schemas, one table per view with the document in `data`: for orders `mt_doc_orderstatusdocument`, `mt_doc_customerorderdocument`, `mt_doc_pendingorder` and `mt_doc_orderawaitingpayment`, with the id `Order-<id>`. `list_objects` with `object_type` `table` lists them.

### `kafbat`: Kafka topics, messages and consumer groups

Kafbat UI's MCP (read-only cluster). The cluster is `e-commerce`.

- `getTopicMessagesV2` reads a topic's records with their headers, for example with `mode` `EARLIEST` and a `stringFilter` with an order or payment id: `messageId`, `__TypeId__` (the message's name, for example `payments:payment_authorized:v1`), `correlationId`, `causationId`, `customerId` and `traceparent`.
- A channel is a topic, for example `payments-responses`. A queue is a consumer group, for example `orders-payments-responses`, which reads the channel's topic and skips the records whose key it doesn't listen to. A message that failed three times is in `<queue>-dlt`, for example `orders-shipments-responses-dlt`, with the reason in the `kafka_dlt-exception-message` header.
- `getConsumerGroupsPage`, with a `search` for the queue name, shows how far each queue is behind (`consumerLag`).

### `rabbitmq`: RabbitMQ queues

The RabbitMQ MCP server, without the tools that change anything. Connect first with `rabbitmq_broker_initialize_connection`: `broker_hostname` `rabbitmq`, `port` `5672`, `use_tls` `false`, `username` `guest`, `password` `guest`.

- `rabbitmq_broker_list_queues` and `rabbitmq_broker_get_queue_info` show the queues and their depths. A queue is named after its module and channel, for example `orders-payments-responses`.
- `rabbitmq_broker_get_messages` reads messages of a queue. Always use `ackmode` `ack_requeue_true`, so the messages stay in the queue. A message's headers are `__TypeId__`, `correlationId`, `causationId`, `customerId` and `traceparent`; its `message_id` property is the message id. A dead letter is in `<queue>-dlq`; only its `x-death` header says why, without the exception text.
- RabbitMQ keeps no consumed messages. What a queue already delivered is only on the spans.

### `aspire`: the Aspire AppHost's resources, logs and traces

The Aspire CLI's MCP server, started with `aspire agent mcp`. It works only when the shop runs under the Aspire AppHost; under Docker Compose it is absent, so use the four servers above.

- `list_resources` shows the AppHost's resources, such as the apps `carts`, `orders`, `payments`, `shipments`, `gateway` and `shopper`, and their state.
- `list_console_logs` and `list_structured_logs` read a resource's logs; `list_traces` and `list_trace_structured_logs` read the traces and the logs of one trace.
- Use only these reading tools. `execute_resource_command` changes a resource, and the configs deny it.
