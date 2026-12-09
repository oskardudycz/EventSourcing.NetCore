using Core.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Payments.Messaging;

namespace Payments;

public static class PaymentsMessaging
{
    public const string Requests = "payments-requests";
    public const string Responses = "payments-responses";
    public const string Internal = "payments-internal";

    internal static IServiceCollection AddPaymentsMessaging(this IServiceCollection services) =>
        services
            .AddSingleton(new MessageMapping()
                .Trust(typeof(PaymentsMessageHandlers).Namespace!)
                .Register<AuthorizePayment>("orders.authorize_payment:v1")
                .Register<CapturePayment>("orders.capture_payment:v1")
                .Register<CancelPayment>("orders.cancel_payment:v1")
                .Register<PaymentAuthorized>("payments.payment_authorized:v1")
                .Register<PaymentCaptured>("payments.payment_captured:v1")
                .Register<PaymentFailed>("payments.payment_failed:v1"))
            .AddSingleton(new MessageChannel(Requests))
            .AddSingleton(new MessageChannel(Responses))
            .AddSingleton(new MessageChannel(Internal))
            .AddSingleton(new MessageRoutes()
                .RouteTarget<AuthorizePayment>(_ => Requests)
                .RouteTarget<CapturePayment>(_ => Requests)
                .RouteTarget<CancelPayment>(_ => Requests)
                .Route<PaymentAuthorized>(@event => new RoutingTarget(Responses, RoutingKeyOf(@event.ReferenceId)))
                .Route<PaymentCaptured>(@event => new RoutingTarget(Responses, RoutingKeyOf(@event.ReferenceId)))
                .Route<PaymentFailed>(@event => new RoutingTarget(Responses, RoutingKeyOf(@event.ReferenceId)))
                .RouteTarget(MessageRoutes.InNamespace(typeof(PaymentsMessageHandlers).Namespace!), Internal)
                .RouteKey<AuthorizePayment>(command => RoutingKeyOf(command.PaymentId))
                .RouteKey<CapturePayment>(command => RoutingKeyOf(command.PaymentId))
                .RouteKey<CancelPayment>(command => RoutingKeyOf(command.PaymentId))
                .RouteKey<ConfirmPaymentAuthorization>(command => RoutingKeyOf(command.PaymentId))
                .RouteKey<ConfirmPaymentCapture>(command => RoutingKeyOf(command.PaymentId))
                .RouteKey<FailPaymentCapture>(command => RoutingKeyOf(command.PaymentId))
                .RouteKey<TimeOutPayment>(command => RoutingKeyOf(command.PaymentId))
                .RouteKey<ExpirePaymentAuthorization>(command => RoutingKeyOf(command.PaymentId)));

    private static string RoutingKeyOf(string urn) =>
        string.Join('.', urn.Split(':', 4)[1..]);
}
