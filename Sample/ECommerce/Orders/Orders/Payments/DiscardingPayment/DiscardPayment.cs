using Core.Commands;
using Core.Requests;

namespace Orders.Payments.DiscardingPayment;

public record DiscardPayment(
    Guid PaymentId,
    DiscardReason DiscardReason
)
{
    public static DiscardPayment Create(Guid paymentId)
    {
        if (paymentId == Guid.Empty)
            throw new ArgumentOutOfRangeException(nameof(paymentId));

        return new DiscardPayment(paymentId, DiscardReason.OrderCancelled);
    }
}

public class HandleDiscardPayment(ExternalServicesConfig externalServicesConfig, IExternalCommandBus externalCommandBus)
    : ICommandHandler<DiscardPayment>
{
    public Task Handle(DiscardPayment command, CancellationToken ct) =>
        externalCommandBus.Delete(externalServicesConfig.PaymentsUrl!, $"api/payments/{command.PaymentId}", command, ct);
}

public enum DiscardReason
{
    OrderCancelled = 1
}
