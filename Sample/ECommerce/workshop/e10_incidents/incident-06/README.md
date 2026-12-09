# Incident 06

## Start

```shell
WORKSHOP_SCENARIO=incident-06 docker compose -f docker/docker-compose.yml --profile workshop up
```

Or, with the .NET SDK, run the shop and the shopper from your local code with Aspire, next to the same services:

```shell
dotnet run --project ECommerce.AppHost --launch-profile workshop -- --Parameters:workshop-scenario=incident-06
```

## The ticket

> **Finance:** "We had database errors this morning. Did they make us count some revenue twice? One of the customers who bought then is `f098c4f2-63e1-4f74-b214-bc8075a635b9`."

The customer shops 30 seconds after the shopper starts. Their first order is `Order-f098c4f2-63e1-4f74-b214-bc8075a635b9-1`.

## Find out

Start from the symptom, as [Working on an incident](../../README.md#working-on-an-incident) describes. In a group, split the work: some of you look in the browser tools while the others ask the agent. On your own, look in the browser tools first.

1. Find out in the browser tools what happened to this purchase. Note where you saw each thing.
2. Ask the agent the question below twice: first with only the `grafana` MCP server turned on, then with all of them. Ask each time in a new session, so the second answer doesn't build on the first. In Claude Code, turn servers on and off with `/mcp`. In Codex and OpenCode, do it in their config file.

   > Did the database errors this morning make us count some revenue twice? One of the customers who bought then is `f098c4f2-63e1-4f74-b214-bc8075a635b9`. Answer from evidence.

3. Put both answers next to what you found. Which claims were wrong, or had nothing behind them? Did it say when or for whom it happened, and what shows that? Which of its claims came from the documentation rather than from a span, row, record or log line? What could the agent answer only once it could read the stored events, the checkpoints or the broker?

## Wrap up

Agree on three things: what happened, whether anything needs to change, and what shows it. Then say how you would prove the answer to Finance, with one query or one panel.

Then read the solution.

## Solution

[SOLUTION.md](./SOLUTION.md)
