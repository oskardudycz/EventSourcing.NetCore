# Incident 03

## Start

```shell
WORKSHOP_SCENARIO=incident-03 docker compose -f docker/docker-compose.yml --profile workshop up
```

Or, with the .NET SDK, run the shop and the shopper from your local code with Aspire, next to the same services:

```shell
dotnet run --project ECommerce.AppHost --launch-profile workshop -- --Parameters:workshop-scenario=incident-03
```

## The ticket

> **Support:** "The warehouse says this customer's package left, but the order page doesn't show it, nor any tracking number. The customer is `6bc99d76-9846-45b1-8ed1-d133e64c4386`."

The customer shops 30 seconds after the shopper starts. Their first order is `Order-6bc99d76-9846-45b1-8ed1-d133e64c4386-1`.

## Find out

Start from the symptom, as [Working on an incident](../../README.md#working-on-an-incident) describes. In a group, split the work: some of you look in the browser tools while the others ask the agent. On your own, look in the browser tools first.

1. Find out in the browser tools what happened to this purchase. Note where you saw each thing.
2. Ask the agent the question below twice: first with only the `grafana` MCP server turned on, then with all of them. Ask each time in a new session, so the second answer doesn't build on the first. In Claude Code, turn servers on and off with `/mcp`. In Codex and OpenCode, do it in their config file.

   > Why doesn't this customer's order page show the package that left the warehouse? The customer is `6bc99d76-9846-45b1-8ed1-d133e64c4386`. Answer from evidence.

3. Put both answers next to what you found. Which claims were wrong, or had nothing behind them? Did it say when or for whom it happened, and what shows that? What could the agent answer only once it could read the stored events, the checkpoints or the broker?

## Wrap up

Agree on three things: what happened, whether anything needs to change, and what shows it. Then say what has to happen for this customer's order page to be right, and whether other customers are affected.

Then read the solution.

## Solution

[SOLUTION.md](./SOLUTION.md)
