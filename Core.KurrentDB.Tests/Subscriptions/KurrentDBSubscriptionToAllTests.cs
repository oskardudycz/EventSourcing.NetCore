using System.Diagnostics;
using Core.Events;
using Core.KurrentDB.Events;
using Core.KurrentDB.Serialization;
using Core.KurrentDB.Subscriptions;
using Core.KurrentDB.Subscriptions.Checkpoints;
using Core.KurrentDB.Subscriptions.Filtering;
using Core.Messaging;
using Core.OpenTelemetry;
using Core.Testing.Fixtures;
using Core.Testing.Messaging;
using KurrentDB.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shouldly;
using Xunit;

namespace Core.KurrentDB.Tests.Subscriptions;

public class KurrentDBSubscriptionToAllTests(KurrentDBContainerFixture kurrentDB): IAsyncLifetime
{
    public record ProductAdded(string CartId, string ProductId);

    public record ProductRemoved(string CartId, string ProductId);

    private class CartProjection(MessageCatcher messages): IMessageProcessor
    {
        public string Kind => "projection";

        public bool CanHandle(Type messageType) => messageType == typeof(ProductAdded);

        public async Task Handle(IMessageEnvelope[] batch, CancellationToken ct)
        {
            foreach (var envelope in batch)
                await messages.Catch(envelope, ct);
        }
    }

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly string cartId = Guid.CreateVersion7().ToString("N");
    private readonly MessageCatcher messages = new();
    private readonly FinishedSpans finishedSpans = new();
    private IHost? app;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ASavedEventReachesAHandlerWithItsStreamAndPositions()
    {
        await StartApp(services => services.AddEventHandler<MessageEnvelope<ProductAdded>>(messages.Catch));

        var streamId = $"cart-{cartId}";
        await Append(streamId, new ProductAdded(cartId, "product-1"));

        var envelope = await Received();
        envelope.Message.ShouldBe(new ProductAdded(cartId, "product-1"));
        envelope.Metadata.StreamId.ShouldBe(streamId);
        envelope.Metadata.StreamPosition.ShouldBe(0UL);
        envelope.Metadata.LogPosition.ShouldNotBeNull();
    }

    [Fact]
    public async Task ASavedEventCarriesTheCorrelationCausationAndCustomerOfTheFlowThatSavedIt()
    {
        await StartApp(services => services.AddEventHandler<MessageEnvelope<ProductAdded>>(messages.Catch));

        using (MessageContext.Publishing("correlation-1", "causation-1", "customer-1"))
            await Append($"cart-{cartId}", new ProductAdded(cartId, "product-1"));

        var metadata = (await Received()).Metadata;
        metadata.CorrelationId.ShouldBe("correlation-1");
        metadata.CausationId.ShouldBe("causation-1");
        metadata.CustomerId.ShouldBe("customer-1");
    }

    [Fact]
    public async Task EachHandlerOfASavedEventGetsItsOwnSpanBelowTheHandlingSpan()
    {
        await StartApp(services => services
            .AddEventHandler<MessageEnvelope<ProductAdded>>(messages.Catch)
            .AddEventHandler<ProductAdded>((_, _) => Task.CompletedTask));

        await Append($"cart-{cartId}", new ProductAdded(cartId, "product-1"));
        var messageId = (await Received()).Metadata.MessageId;

        (await ChildrenOfHandling(messageId)).ShouldBe([
            "process EventHandler<MessageEnvelope<ProductAdded>>",
            "process EventHandler<ProductAdded>"
        ]);
    }

    [Fact]
    public async Task AProcessorGetsOnlyTheMessagesItHandles()
    {
        await StartApp(services => services.AddScoped<IMessageProcessor>(_ => new CartProjection(messages)));

        await Append($"cart-{cartId}", new ProductRemoved(cartId, "product-1"));
        await Append($"cart-{cartId}", new ProductAdded(cartId, "product-2"));

        await Received();
        messages.Published.OfType<IMessageEnvelope>().Select(envelope => envelope.Message)
            .Where(message => message is ProductAdded { CartId: var id } && id == cartId
                              || message is ProductRemoved { CartId: var removedId } && removedId == cartId)
            .ShouldBe([new ProductAdded(cartId, "product-2")]);
    }

    [Fact]
    public async Task ABatchSpanLinksToTheTraceOfEachMessage()
    {
        await StartApp(services => services.AddScoped<IMessageProcessor>(_ => new CartProjection(messages)));

        using (ActivitySourceProvider.Instance.StartActivity("request"))
            await Append($"cart-{cartId}", new ProductAdded(cartId, "product-1"));

        var created = (await Received()).Metadata.PropagationContext!.Value.ActivityContext;
        var batch = await SpanLinkedTo(created, "project CartProjection");
        batch.Links.Select(link => (link.Context.TraceId, link.Context.SpanId))
            .ShouldBe([(created.TraceId, created.SpanId)]);
    }

    [Fact]
    public async Task ASubscriptionWithAStreamPrefixGetsOnlyTheEventsOfStreamsWithThatPrefix()
    {
        var prefix = $"run{cartId}_";
        await StartApp(services => services
            .AddSingleton(new KurrentDBStreams(prefix))
            .AddEventHandler<MessageEnvelope<ProductAdded>>(messages.Catch));

        await Append($"cart-{cartId}", new ProductAdded(cartId, "product-1"));
        await Append($"{prefix}cart-{cartId}", new ProductAdded(cartId, "product-2"));

        (await Received()).Message.ShouldBe(new ProductAdded(cartId, "product-2"));
    }

    [Fact]
    public async Task ASubscriptionWithAStreamPrefixKeepsItsCheckpointUnderItsOwnId()
    {
        var prefix = $"run{cartId}_";
        await StartApp(services => services
            .AddSingleton(new KurrentDBStreams(prefix))
            .AddEventHandler<MessageEnvelope<ProductAdded>>(messages.Catch));

        await Append($"{prefix}cart-{cartId}", new ProductAdded(cartId, "product-1"));
        await Received();

        (await StoredCheckpointOf($"{prefix}subscription-{cartId}")).ShouldNotBe(Checkpoint.None);
        (await CheckpointOf($"subscription-{cartId}")).ShouldBe(Checkpoint.None);
    }

    private async Task<Checkpoint> StoredCheckpointOf(string subscriptionId)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (true)
        {
            var checkpoint = await CheckpointOf(subscriptionId);
            if (checkpoint != Checkpoint.None || DateTime.UtcNow > deadline)
                return checkpoint;

            await Task.Delay(10, Ct);
        }
    }

    private async Task<Checkpoint> CheckpointOf(string subscriptionId)
    {
        using var scope = app!.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ISubscriptionCheckpointRepository>()
            .Load(subscriptionId, Ct);
    }

    private async Task StartApp(Action<IServiceCollection> configure)
    {
        var builder = new HostApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Services
            .AddLogging()
            .AddSingleton(new MessageMapping().Trust(typeof(KurrentDBSubscriptionToAllTests).Namespace!))
            .AddKurrentDB(new KurrentDBConfig { ConnectionString = kurrentDB.ConnectionString })
            .AddKurrentDBSubscriptionToAll(new KurrentDBSubscriptionToAllOptions
            {
                SubscriptionId = $"subscription-{cartId}",
                FilterOptions = new SubscriptionFilterOptions(
                    EventFilters.OneOfEventTypes(typeof(ProductAdded).FullName!, typeof(ProductRemoved).FullName!))
            });
        configure(builder.Services);

        var built = builder.Build();
        try
        {
            await built.StartAsync(Ct);
        }
        catch
        {
            built.Dispose();
            throw;
        }

        app = built;
    }

    private async Task Append(string streamId, object @event)
    {
        var eventStore = app!.Services.GetRequiredService<KurrentDBClient>();
        var serializer = app.Services.GetRequiredService<KurrentDBSerializer>();

        await eventStore.Append(serializer, streamId, @event, Ct);
    }

    private async Task<MessageEnvelope<ProductAdded>> Received()
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (true)
        {
            var received = messages.Published.OfType<MessageEnvelope<ProductAdded>>()
                .SingleOrDefault(envelope => envelope.Message.CartId == cartId);
            if (received != null)
                return received;

            if (DateTime.UtcNow > deadline)
                throw new TimeoutException($"The handler got no ProductAdded for cart {cartId}");

            await Task.Delay(10, Ct);
        }
    }

    private async Task<IReadOnlyList<string>> ChildrenOfHandling(string messageId)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (true)
        {
            var spans = finishedSpans.All;
            var handling = spans.FirstOrDefault(span =>
                span.DisplayName == "handle ProductAdded" && Equals(span.GetTagItem("messaging.message.id"), messageId));
            if (handling != null)
                return spans.Where(span => span.ParentSpanId == handling.SpanId)
                    .OrderBy(span => span.StartTimeUtc)
                    .Select(span => span.DisplayName)
                    .ToList();

            if (DateTime.UtcNow > deadline)
                throw new TimeoutException($"No handling span for message {messageId}");

            await Task.Delay(10, Ct);
        }
    }

    private async Task<Activity> SpanLinkedTo(ActivityContext created, string name)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (true)
        {
            var span = finishedSpans.All.FirstOrDefault(span =>
                span.DisplayName == name && span.Links.Any(link => link.Context.SpanId == created.SpanId));
            if (span != null)
                return span;

            if (DateTime.UtcNow > deadline)
                throw new TimeoutException($"No span {name} linked to {created.SpanId}");

            await Task.Delay(10, Ct);
        }
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        if (app != null)
        {
            await app.StopAsync();
            app.Dispose();
        }

        finishedSpans.Dispose();
    }
}
