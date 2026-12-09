using Core.Events;
using Core.Marten;
using Core.Marten.Subscriptions;
using Core.Messaging;
using Core.Testing.Fixtures;
using JasperFx.Events.Daemon;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace Marten.Integration.Tests.Subscriptions;

public class MartenEventPublisherTests(PostgresContainerFixture postgres): StoreSubscriptionTest(postgres)
{
    public record ProductAdded(string CartId, string ProductId);

    public record CartConfirmed(string CartId);

    [Fact]
    public async Task ASavedEventReachesAHandlerWithItsStreamAndPositions()
    {
        await StartApp(services => services.AddEventHandler<MessageEnvelope<ProductAdded>>(Messages.Catch));

        var streamId = await Append(new ProductAdded("cart-1", "product-1"));
        await CaughtUp();

        await using var session = Store.QuerySession();
        var saved = (await session.Events.FetchStreamAsync(streamId, token: Ct)).ShouldHaveSingleItem();
        var envelope = Messages.Published.ShouldHaveSingleItem().ShouldBeOfType<MessageEnvelope<ProductAdded>>();
        envelope.Message.ShouldBe(new ProductAdded("cart-1", "product-1"));
        envelope.Metadata.MessageId.ShouldBe(saved.Id.ToString());
        envelope.Metadata.StreamId.ShouldBe(streamId);
        envelope.Metadata.StreamPosition.ShouldBe(1UL);
        envelope.Metadata.LogPosition.ShouldBe((ulong)saved.Sequence);
    }

    [Fact]
    public async Task ASavedEventCarriesTheCorrelationCausationAndCustomerOfTheFlowThatSavedIt()
    {
        await StartApp(services => services.AddEventHandler<MessageEnvelope<ProductAdded>>(Messages.Catch));

        using (MessageContext.Publishing("correlation-1", "causation-1", "customer-1"))
            await Append(new ProductAdded("cart-1", "product-1"));
        await CaughtUp();

        var metadata = Messages.Published.ShouldHaveSingleItem().ShouldBeOfType<MessageEnvelope<ProductAdded>>().Metadata;
        metadata.CorrelationId.ShouldBe("correlation-1");
        metadata.CausationId.ShouldBe("causation-1");
        metadata.CustomerId.ShouldBe("customer-1");
    }

    [Fact]
    public async Task ASavedEventKeepsTheCorrelationAndCausationSetOnItsSession()
    {
        await StartApp(services => services.AddEventHandler<MessageEnvelope<ProductAdded>>(Messages.Catch));

        using (MessageContext.Publishing("correlation-1", "causation-1", "customer-1"))
        {
            await using var session = OpenSession();
            session.CorrelationId = "order-flow-42";
            session.CausationId = "order-placed-7";
            session.Events.StartStream(GenerateRandomId(), new ProductAdded("cart-1", "product-1"));
            await session.SaveChangesAsync(Ct);
        }
        await CaughtUp();

        var metadata = Messages.Published.ShouldHaveSingleItem().ShouldBeOfType<MessageEnvelope<ProductAdded>>().Metadata;
        metadata.CorrelationId.ShouldBe("order-flow-42");
        metadata.CausationId.ShouldBe("order-placed-7");
        metadata.CustomerId.ShouldBe("customer-1");
    }

    [Fact]
    public async Task ASavedEventReachesItsHandlerWithoutARoute()
    {
        await StartApp(services => services
            .AddMessageBus(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Messaging:Bus"] = "in-memory" })
                .Build())
            .AddEventHandler<ProductAdded>(Messages.Catch));

        await Append(new ProductAdded("cart-1", "product-1"));
        await CaughtUp();

        Messages.ShouldReceiveSingleMessage(new ProductAdded("cart-1", "product-1"));
    }

    [Fact]
    public async Task AFailingHandlerIsRetriedPastTheThirdAttemptUntilItSucceeds()
    {
        var attempts = 0;
        await StartApp(services => services.AddEventHandler<ProductAdded>((added, ct) =>
            ++attempts <= 4
                ? throw new InvalidOperationException("The outside service is unreachable")
                : Messages.Catch(added, ct)));

        await Append(new ProductAdded("cart-1", "product-1"));
        await CaughtUp();

        attempts.ShouldBe(5);
        Messages.ShouldReceiveSingleMessage(new ProductAdded("cart-1", "product-1"));
    }

    [Fact]
    public async Task ASubscriptionRetryingAnEventPastTheThirdAttemptIsFailedUntilTheEventIsHandled()
    {
        const string subscription = "FailedStatePublisher";
        await StartApp(services => services
            .AddEventHandler<ProductAdded>((added, ct) =>
                FailedStateOf(subscription).Count == 0
                    ? throw new InvalidOperationException("The outside service is unreachable")
                    : Messages.Catch(added, ct))
            .ConfigureMarten((sp, options) =>
                options.Events.Subscribe(new MartenEventPublisher(
                    sp,
                    sp.GetRequiredService<MartenConfig>(),
                    sp.GetRequiredService<ILogger<MartenEventPublisher>>()
                )
                { Name = subscription })));

        await Append(new ProductAdded("cart-1", "product-1"));
        await CaughtUp();

        FailedStateOf(subscription).ShouldBe([1, -1]);
    }

    private List<double> FailedStateOf(string subscription) =>
        Measurements.Of("eventdriven.subscription.failed")
            .Where(measurement => Equals(measurement.Tags["eventdriven.subscription.name"], subscription))
            .Select(measurement => measurement.Value)
            .ToList();

    [Fact]
    public async Task AnUnreadableEventIsDeadLetteredAfterTheThirdAttemptAndTheNextEventIsHandled()
    {
        var attempts = 0;
        await StartApp(services => services
            .AddEventHandler<ProductAdded>((_, _) =>
            {
                attempts++;
                throw new UnreadableMessageException(nameof(ProductAdded), "the product is missing");
            })
            .AddEventHandler<CartConfirmed>(Messages.Catch));

        var streamId = await Append(new ProductAdded("cart-1", "product-1"), new CartConfirmed("cart-1"));
        await CaughtUp();

        attempts.ShouldBe(3);
        Messages.ShouldReceiveSingleMessage(new CartConfirmed("cart-1"));
        await ShouldBeDeadLettered(streamId, typeof(UnreadableMessageException));
        Measurements.Of("messaging.dead_lettered")
            .ShouldContain(measurement =>
                Equals(measurement.Tags["messaging.destination.name"], nameof(MartenEventPublisher))
                && Equals(measurement.Tags["message.type"], "product_added"));
    }

    [Fact]
    public async Task AnEventTheDatabaseRejectsIsDeadLetteredAfterTheThirdAttemptAndTheNextEventIsHandled()
    {
        var attempts = 0;
        await StartApp(services => services
            .AddEventHandler<ProductAdded>(async (_, ct) =>
            {
                attempts++;
                await using var command = DataSource.CreateCommand("SELECT 1 / 0");
                await command.ExecuteScalarAsync(ct);
            })
            .AddEventHandler<CartConfirmed>(Messages.Catch));

        var streamId = await Append(new ProductAdded("cart-1", "product-1"), new CartConfirmed("cart-1"));
        await CaughtUp();

        attempts.ShouldBe(3);
        Messages.ShouldReceiveSingleMessage(new CartConfirmed("cart-1"));
        await ShouldBeDeadLettered(streamId, typeof(Npgsql.PostgresException));
    }

    private async Task ShouldBeDeadLettered(string streamId, Type exceptionType)
    {
        await using var session = Store.QuerySession();
        var productAdded = (await session.Events.FetchStreamAsync(streamId, token: Ct)).First();
        var deadLetter = (await session.Query<DeadLetterEvent>().ToListAsync(Ct)).ShouldHaveSingleItem();
        deadLetter.EventSequence.ShouldBe(productAdded.Sequence);
        deadLetter.ExceptionType.ShouldBe(exceptionType.Name);
    }
}
