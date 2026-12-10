# Exercise 8: Compensation and deadlines

## From your own work

In a system you work on, a step of a process fails after other steps already succeeded: what undoes them, and who decides? Is there a process that can wait forever for an answer that never comes?

## Why

A purchase takes several steps in several modules: hold the money, reserve the products, send the package, charge. Any of them can fail after the others succeeded. The warehouse is out of stock after the money was held. The provider refuses the charge after the package left. The warehouse never answers at all. There is no distributed transaction to roll it all back, so each failure needs its own answer, and a process that waits for an answer that never comes holds money and products for nobody.

"No, it can never happen!" is what we say about these cases until they do. "We should expect and prepare for many unexpected things in the real world" ([No, it can never happen!](https://event-driven.io/en/no_it_can_never_happen/)). The article tells how it happened in a hotel system: the financial module started a guest's checkout and blocked the guest's account, the accommodation module hit an error, "no event was sent back to the financial module", and "the check out process was stuck". A published event can't be taken back either; what's done can only be followed by a "compensating operation" ([What texting your Ex has to do with Event-Driven Design?](https://event-driven.io/en/what_texting_ex_has_to_do_with_event_driven_design/)).

This exercise asks, for each failure, what the shop undoes, who decides it, and what makes sure nothing waits forever.

Background reading: [Saga and Process Manager - distributed processes in practice](https://event-driven.io/en/saga_process_manager_distributed_transactions/), [No, it can never happen!](https://event-driven.io/en/no_it_can_never_happen/), [What texting your Ex has to do with Event-Driven Design?](https://event-driven.io/en/what_texting_ex_has_to_do_with_event_driven_design/) and the [Distributed processes guide](https://event-driven.io/en/guides/distributed-processes/).

## What you'll learn

- What the shop undoes when a step fails, and which part of it decides.
- What happens when the money can't be taken after the package left.
- What makes sure a purchase never waits forever, and what happens when that wake-up comes twice.

## Start

Start the workshop with the scenario `compensation-and-deadlines`:

```shell
WORKSHOP_SCENARIO=compensation-and-deadlines docker compose -f docker/docker-compose.yml --profile workshop up
```

Or, with the .NET SDK, run the shop and the shopper from your local code with Aspire, next to the same services:

```shell
dotnet run --project ECommerce.AppHost --launch-profile workshop -- --Parameters:workshop-scenario=compensation-and-deadlines
```

| Customer | Id | Shops |
| --- | --- | --- |
| Jan | `010a7697-6b41-40a7-a9e3-068fc7493659` | 30 seconds after the shopper starts: buys, pays, the shopper sends his package, and he pays again when asked |
| Jo | `61e49aa7-8973-4246-b423-213ff5fd54f0` | 1 minute after the shopper starts: buys, pays, and the shopper sends the package; never pays again |
| Kim | `9029ded1-e860-4ddc-8282-8781e931659e` | 90 seconds after the shopper starts: buys and pays; nobody decides on her package |

The deadlines are short in the workshop: a payment times out after 5 minutes, the provider holds the money for 10 minutes, and a customer whose payment failed has 10 minutes to pay again.

## Tasks

### 1. Out of stock, and a rejected package

This task is about a step that fails after another one succeeded.

1. Buy **Limited edition trail shoes**, which are out of stock from the start. What does the order page offer? Read the order stream, with the [saved query](../README.md#stored-events-views-and-checkpoints-pgweb) "Events of one stream, with their metadata" in [pgweb](http://localhost:8081) and `'Order-<customer id>-<n>'`.
2. Pay for that order through the checkout-session endpoint in the orders module's Scalar API reference (<http://localhost:8080/orders/scalar/>), `CreateCheckoutSession`. What happens to the order and the payment?
3. Buy it again and don't pay. What happens when the payment times out?
4. Buy and pay for something else, then click **Reject** for it on the sandbox warehouse page. What happens, and what does `OrderCanceled` say?
5. Which part of the shop decided what to undo in each case?

<details>
<summary>Hint</summary>

Read `OrderCanceled`'s `data`, and the commands the spans show right after it.

</details>

### 2. The provider refuses the charge

This task is about a failure after the package has left.

1. Follow Jan's and Jo's orders. What happens after their packages are sent? What does the order page offer?
2. Which alert fired, and when?
3. Jan pays again. What happens to his order?
4. Jo never pays again. What happens when the time to pay has passed? Which alert fires then?
5. Why does the shop keep the order open after the package left, instead of canceling it?

<details>
<summary>Hint</summary>

Read the reason in the payment stream's last events, and the `DueAt` in the order's.

</details>

### 3. A warehouse that never answers

This task is about a purchase whose next step never comes.

1. Follow Kim's order. Nobody decides on her package. What happens when the provider's hold on her money runs out?
2. Find the span that started it. Which trace does it continue?
3. What does `OrderCanceled` say about why? What does Kim's payment stream say?

<details>
<summary>Hint</summary>

Read `CaptureBefore` in Kim's payment stream, and search [Tempo][tempo] for spans around that time with her payment's stream name, `urn:ecommerce:payment:9029ded1-e860-4ddc-8282-8781e931659e-1`.

</details>

### 4. A wake-up that comes twice

This task is about what happens when the thing that wakes a process up comes twice, or too early.

1. Publish `ExpirePaymentAuthorization` (`Payments.Messaging.ExpirePaymentAuthorization`) for Kim's payment again with `POST /messages` in the payments module's Scalar API reference (<http://localhost:8080/payments/scalar/>), with the current time in `expiredAt`, the way the shop sends it itself when the provider's hold has passed. What is appended?
2. Publish it for an authorized payment whose `CaptureBefore` hasn't passed yet, again with the current time in `expiredAt`. What is appended? What would a command with a later `expiredAt` do?

<details>
<summary>Hint</summary>

Compare the payment stream's last `version` before and after each publish.

</details>

## The ticket

> **Finance:** "Two packages left the warehouse this morning without us getting paid. And one customer's money was held for ten minutes and then released, with no package sent. What is going on?"

Answer it from tasks 2 and 3, with the evidence, and say for each case whether anything needs to change.

## Ask the agent

Ask it each of these, and check its claims:

- "Why was each of my canceled orders canceled, and what was released?"
- "Why aren't Jan's and Jo's orders completed?"
- "Why was Kim's order canceled?"

Compare its answers with what you found: for each claim, did it name the span, row, message or log line behind it?

## Wrap up

Agree in your group:

- for each failure: what the shop undid, which part of it decided that, and what shows it;
- what makes sure no purchase waits forever, and what happens when that wake-up comes twice;
- in a system you work on: a process that could wait forever for an answer, and what would end the wait.

## Solution

[SOLUTION.md](./SOLUTION.md)

[tempo]: http://localhost:3000/explore?schemaVersion=1&orgId=1&panes=%7B%22a%22%3A%7B%22datasource%22%3A%22tempo%22%2C%22queries%22%3A%5B%7B%22refId%22%3A%22A%22%2C%22datasource%22%3A%7B%22type%22%3A%22tempo%22%2C%22uid%22%3A%22tempo%22%7D%2C%22query%22%3A%22%22%2C%22queryType%22%3A%22traceql%22%2C%22limit%22%3A20%2C%22tableType%22%3A%22traces%22%7D%5D%2C%22range%22%3A%7B%22from%22%3A%22now-6h%22%2C%22to%22%3A%22now%22%7D%7D%7D
