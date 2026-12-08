using Core.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Payments.Payments.DiscardingPayment;
using Payments.Payments.FailingPayment;
using Payments.Payments.FinalizingPayment;
using Payments.Payments.RequestingPayment;

namespace Payments;

public static class PaymentsMessaging
{
    public const string Requests = "payments-requests";
    public const string Responses = "payments-responses";
    public const string OrdersPaymentsResponses = "orders-payments-responses";

    internal static IServiceCollection AddPaymentsMessaging(this IServiceCollection services) =>
        services
            .AddSingleton(new MessageMapping()
                .Register<PaymentRequest>("orders.request_payment:v1")
                .Register<DiscardPayment>("orders.discard_payment:v1")
                .Register<PaymentFinalized>("payments.payment_finalized:v1")
                .Register<PaymentFailed>("payments.payment_failed:v1"))
            .AddSingleton(new MessageChannel(Requests))
            .AddSingleton(new MessageChannel(Responses))
            .AddSingleton(new MessageQueue(Requests, Requests, "#"))
            .AddSingleton(new MessageQueue(OrdersPaymentsResponses, Responses, "#"))
            .AddSingleton(new MessageRoutes()
                .RouteTarget<PaymentFinalized>(_ => Responses)
                .RouteKey<PaymentFinalized>(finalized => finalized.OrderId)
                .RouteTarget<PaymentFailed>(_ => Responses)
                .RouteKey<PaymentFailed>(failed => failed.OrderId))
            .Subscribe<PaymentRequest, HandlePaymentRequest>(Requests)
            .Subscribe<DiscardPayment, HandleDiscardPayment>(Requests);
}
