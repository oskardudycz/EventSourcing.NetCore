using ECommerce.Workshop;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;
using ScheduledAuthorizationExpiryWorker = Payments.Authorization.ScheduledAuthorizationExpiryWorker;
using ScheduledPaymentTimeoutWorker = Payments.Authorization.ScheduledPaymentTimeoutWorker;
using ScheduledUnpaidOrdersWorker = Orders.Unpaid.ScheduledUnpaidOrdersWorker;

namespace ECommerce.Tests;

public class Time(ShopApps shop)
{
    private readonly FakeTimeProvider clock = new();

    public TimeProvider Clock => clock;

    public DateTimeOffset Now => clock.GetUtcNow();

    public TestStep Passes(TimeSpan duration) =>
        Action(async step =>
        {
            clock.Advance(duration);
            await shop.Payments.Services.GetRequiredService<ScheduledPaymentTimeoutWorker>()
                .HandleAll(step.CancellationToken);
            await shop.Payments.Services.GetRequiredService<ScheduledAuthorizationExpiryWorker>()
                .HandleAll(step.CancellationToken);
            await shop.Orders.Services.GetRequiredService<ScheduledUnpaidOrdersWorker>()
                .HandleAll(step.CancellationToken);
            foreach (var services in new[]
                     {
                         shop.Carts.Services, shop.Orders.Services, shop.Payments.Services, shop.Shipments.Services
                     })
                await services.GetRequiredService<SequenceGaps>().HandleAll(step.CancellationToken);
        });
}
