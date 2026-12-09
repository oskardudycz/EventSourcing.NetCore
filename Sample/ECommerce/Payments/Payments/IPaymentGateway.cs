using Payments.Messaging;

namespace Payments;

public interface IPaymentGateway
{
    Task<CheckoutSession> CreateCheckoutSession(
        PaymentId paymentId,
        double amount,
        Uri successUrl,
        Uri cancelUrl,
        DateTimeOffset expiresAt,
        CancellationToken ct
    );

    Task ExpireCheckoutSession(PaymentId paymentId, CancellationToken ct);

    Task Capture(PaymentId paymentId, double amount, CancellationToken ct);

    Task Cancel(PaymentId paymentId, CancellationToken ct);
}

public record CheckoutSession(Uri Url, DateTimeOffset ExpiresAt);

public class GatewayException(string message, Exception innerException): Exception(message, innerException);
