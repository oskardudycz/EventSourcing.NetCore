# Incident 05: the solution

The customer is Quinn. The case is the refused charge of [exercise 8](../../e08_compensation-and-deadlines/SOLUTION.md#2-the-provider-refuses-the-charge).

## What happened

The shop charges the customer only after the package has left. For Quinn, the payment provider refused that charge. So the package is on its way, and the shop has no money for it. The order doesn't cancel, because the goods are gone. Instead, it asks Quinn to pay again, and gives a deadline.

## How you can see it

- **pgweb:** Quinn's payment stream ends with `PaymentCaptureFailed`, with the provider's reason, `UnexpectedError`. The order stream then has `OrderPaymentFailed`, and its `DueAt`, 10 minutes later, is the deadline to pay again.
- **Kafbat UI:** on `payments-responses`, the payments module told the orders module with `PaymentFailed`. That message carries no reason: the reason stays in the payment stream.
- **Loki:** the only place the provider's refusal shows: "Capturing payment … failed", with "The sandbox payment gateway refused the call for payment …". The spans stay green: the shop turned the refusal into the event `PaymentCaptureFailed`, not into an error.
- **The shop:** Quinn's order page offers **Retry payment** until the deadline.
- **Grafana:** the alert **Capture failed** fired when the charge was refused, and cleared by itself 5 minutes later: someone who looks later sees no alert firing.
- **After the deadline:** within 15 seconds, the order stream gets `OrderClosedUnpaid`, the page offers nothing more, and **Money lost** fires.

## Does anything need to change?

**Not while Quinn can still pay.** The shop asks again and waits until the deadline. If Quinn pays, the order completes. If the deadline passes, the shop closes the order as unpaid, and the alert **Money lost** fires. Then a person has to follow it up, outside the shop: getting money for a package that already left is not something the code can do.

## Asking the agent

With only the `grafana` server, the agent can read traces, metrics, logs and alerts. That shows the order of the commands, the package sent before `CapturePayment`, the provider's refusal in Loki ("The sandbox payment gateway refused the call for payment …") and the **Capture failed** alert. It doesn't show the reason the shop stored, `UnexpectedError`, or the deadline: both are in the stored events, and the `grafana` server can't read them.

With all four servers, the agent can also read Quinn's payment and order streams with the `postgres` server.

Check its answers against these facts:

- The provider's reason is in `PaymentCaptureFailed`, and the deadline is `DueAt` in `OrderPaymentFailed`.
- The order isn't canceled: the package has left, so there is nothing to give back.
