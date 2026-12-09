using Core.Commands;
using Core.Marten.Commands;
using Core.Projections;
using Payments.Messaging;

namespace Payments;

public class PaymentFacade(
    CommandHandler<string, Payment, PaymentEvent> commandHandler,
    PaymentValidity paymentValidity,
    IPaymentGateway paymentGateway,
    TimeProvider timeProvider
):
    ICommandHandler<AuthorizePayment>,
    ICommandHandler<ConfirmPaymentAuthorization>,
    ICommandHandler<CapturePayment>,
    ICommandHandler<ConfirmPaymentCapture>,
    ICommandHandler<FailPaymentCapture>,
    ICommandHandler<CancelPayment>,
    ICommandHandler<TimeOutPayment>,
    ICommandHandler<ExpirePaymentAuthorization>
{
    private static readonly TimeSpan CheckoutSessionLifetime = TimeSpan.FromMinutes(30);

    public Task Handle(AuthorizePayment command, CancellationToken ct)
    {
        var requestedAt = timeProvider.GetUtcNow();
        var decided = command with { Now = requestedAt, TimesOutAt = paymentValidity.TimesOutAt(requestedAt) };

        return commandHandler.Handle(command.PaymentId, decided, PaymentDecider.RequestAuthorization, ct);
    }

    public async Task<CheckoutSession> CreateCheckoutSession(
        CreateCheckoutSession command,
        TimeSpan waitingForThePayment,
        CancellationToken ct
    )
    {
        var payment = await LongPolling.RetryIfNotFound(
            async token =>
            {
                var found = await commandHandler.Get(command.PaymentId.Value, token);
                return found.Exists ? found : null;
            },
            waitingForThePayment,
            ct);
        var createdAt = timeProvider.GetUtcNow();

        if (payment == null || payment.ReferenceId != command.ReferenceId)
            throw new KeyNotFoundException(
                $"Payment '{command.PaymentId.Value}' for '{command.ReferenceId}' was not found");

        if (!payment.IsPending)
            throw new InvalidOperationException($"Payment '{command.PaymentId.Value}' is not pending");

        var openSession = payment.OpenCheckoutSession(createdAt);
        if (openSession != null)
            return openSession;

        CheckoutSession session;
        try
        {
            session = await paymentGateway.CreateCheckoutSession(
                command.PaymentId,
                payment.Amount,
                command.SuccessUrl,
                command.CancelUrl,
                createdAt + CheckoutSessionLifetime,
                ct);
        }
        catch (Exception failedCall) when (failedCall is not OperationCanceledException)
        {
            throw new GatewayException(
                $"Opening a checkout session for payment '{command.PaymentId.Value}' failed", failedCall);
        }

        await commandHandler.Handle(
            command.PaymentId.Value,
            new RecordCheckoutSession(command.PaymentId.Value, session, createdAt),
            PaymentDecider.RecordCheckoutSession,
            ct);

        return session;
    }

    public Task Handle(ConfirmPaymentAuthorization command, CancellationToken ct) =>
        commandHandler.HandleForTheCustomerOfTheStream(command.PaymentId, command with { Now = timeProvider.GetUtcNow() },
            PaymentDecider.ConfirmAuthorization, ct);

    public Task Handle(CapturePayment command, CancellationToken ct) =>
        commandHandler.Handle(command.PaymentId, command with { Now = timeProvider.GetUtcNow() },
            PaymentDecider.RequestCapture, ct);

    public Task Handle(ConfirmPaymentCapture command, CancellationToken ct) =>
        commandHandler.HandleForTheCustomerOfTheStream(command.PaymentId, command with { Now = timeProvider.GetUtcNow() },
            PaymentDecider.ConfirmCapture, ct);

    public Task Handle(FailPaymentCapture command, CancellationToken ct) =>
        commandHandler.HandleForTheCustomerOfTheStream(command.PaymentId, command with { Now = timeProvider.GetUtcNow() },
            PaymentDecider.FailCapture, ct);

    public Task Handle(CancelPayment command, CancellationToken ct) =>
        commandHandler.Handle(command.PaymentId, command with { Now = timeProvider.GetUtcNow() },
            PaymentDecider.Cancel, ct);

    public Task Handle(TimeOutPayment command, CancellationToken ct) =>
        commandHandler.HandleForTheCustomerOfTheStream(command.PaymentId, command,
            PaymentDecider.TimeOut, ct);

    public Task Handle(ExpirePaymentAuthorization command, CancellationToken ct) =>
        commandHandler.HandleForTheCustomerOfTheStream(command.PaymentId, command,
            PaymentDecider.ExpireAuthorization, ct);
}

public record CreateCheckoutSession(PaymentId PaymentId, string ReferenceId, Uri SuccessUrl, Uri CancelUrl);
