using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Payments.Authorization;
using Xunit;
using static Ogooreck.API.ApiSpecification;

namespace Payments.Api.Tests;

public class Time(PaymentsApi api)
{
    public DateTimeOffset Now => api.AppClock.GetUtcNow();

    public TestStep Passes(TimeSpan duration) =>
        Action(async _ =>
        {
            var ct = TestContext.Current.CancellationToken;
            api.AppClock.Advance(duration);
            await api.Services.GetRequiredService<ScheduledPaymentTimeoutWorker>().HandleAll(ct);
            await api.Services.GetRequiredService<ScheduledAuthorizationExpiryWorker>().HandleAll(ct);
        });
}
