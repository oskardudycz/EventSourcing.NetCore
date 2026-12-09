using Core.Messaging;
using Core.Testing.Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Payments.External;
using Payments.Messaging;
using Shouldly;
using Xunit;
using static Payments.Messaging.PaymentEvent;

namespace Payments.Api.Tests.External;

public class PaymentExternalEventForwarderTests(TestPostgres postgres): IAsyncDisposable
{
    private static readonly TimeSpan PaymentTimeout = TimeSpan.FromMinutes(5);
    private const double Amount = 62.5;

    private readonly PaymentsStore store = new(postgres);
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly string referenceId = $"urn:ecommerce:order:{Guid.NewGuid()}";
    private PaymentId PaymentId => PaymentId.DerivedFrom(referenceId);
    private readonly DateTimeOffset now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());

    [Fact]
    public async Task ForwarderRefusesAPaymentWithoutSummarySoTheStoreDeliversItAgain()
    {
        var published = new MessageCatcher();
        await using var bus = new ServiceCollection()
            .AddSingleton(new MessageChannel("published"))
            .AddSingleton(new MessageRoutes().RouteTarget(MessageRoutes.InNamespace("Payments"), "published"))
            .AddMessageHandler<PaymentFailed>(published.Catch)
            .AddMessageBus(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Messaging:Bus"] = "in-memory" })
                .Build())
            .BuildServiceProvider();
        var forwarder = new PaymentExternalEventForwarder(
            new PaymentSummaries(store.Store), bus.GetRequiredService<IMessageBus>());
        var timedOut = new PaymentTimedOut(PaymentId.Value, now);

        await Should.ThrowAsync<InvalidOperationException>(() => forwarder.Handle(timedOut, ct));
        published.ShouldNotReceiveAnyMessage();

        await store.Append(PaymentId.Value,
            new PaymentAuthorizationRequested(PaymentId.Value, referenceId, Amount, now, now.Add(PaymentTimeout)));
        await forwarder.Handle(timedOut, ct);

        published.ShouldReceiveMessages(new PaymentFailed(referenceId, PaymentId.Value, now));
    }

    public ValueTask DisposeAsync() => store.DisposeAsync();
}
