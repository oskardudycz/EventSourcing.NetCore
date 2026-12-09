using System.Diagnostics;
using Core.Events;
using Core.Messaging;
using JasperFx.OpenTelemetry;
using Marten;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Open.ChannelExtensions;
using Polly;
using Shouldly;

namespace Core.Testing;

public class TestWebApplicationFactory<TProject>(string bus = "in-memory"): WebApplicationFactory<TProject>
    where TProject : class
{
    private readonly EventListener eventListener = new();

    private readonly string schemaName = $"test{Guid.CreateVersion7().ToString("N").ToLower()}";

    protected override IHost CreateHost(IHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            services
                .AddSingleton<IEventBus>(sp =>
                    new EventCatcher(eventListener, (IEventBus)sp.GetRequiredService<IMessageBus>()))
                .AddSingleton(eventListener)
                .ConfigureMarten(options =>
                {
                    options.Events.DatabaseSchemaName = schemaName;
                    options.DatabaseSchemaName = schemaName;
                    options.OpenTelemetry.TrackConnections = TrackLevel.None;
                });
        });

        Environment.SetEnvironmentVariable("Messaging__Bus", bus);
        Environment.SetEnvironmentVariable("SchemaName", schemaName);

        var step = Activity.Current;
        Activity.Current = null;
        try
        {
            return Policy.Handle<Exception>()
                .WaitAndRetry(5, _ => TimeSpan.FromMilliseconds(500))
                .Execute(() => base.CreateHost(builder));
        }
        finally
        {
            Activity.Current = step;
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", "")
            .UseSetting("Logging:LogLevel:Default", "Warning")
            .UseSetting("Logging:LogLevel:Microsoft.Hosting.Lifetime", "Warning");

    public Task PublishInternalEvent<TEvent>(TEvent @event, CancellationToken ct = default) where TEvent : notnull =>
        PublishInternalEvent(
            new MessageEnvelope<TEvent>(
                @event, MessageMetadata.Of(MessageContext.Inherit())), ct);

    public async Task PublishInternalEvent<TEvent>(MessageEnvelope<TEvent> eventEnvelope, CancellationToken ct = default)
        where TEvent : notnull
    {
        using var scope = Services.CreateScope();
        var eventBus = scope.ServiceProvider.GetRequiredService<IEventBus>();

        await eventBus.Publish(eventEnvelope, ct).ConfigureAwait(false);
    }


    public IAsyncEnumerable<TEvent> PublishedInternalEventsOfType<TEvent>(
        CancellationToken ct = default
    ) =>
        PublishedInternalEventsOfType((TEvent _) => true, ct);

    public IAsyncEnumerable<TEvent> PublishedInternalEventsOfType<TEvent>(
        Func<TEvent, bool> predicate,
        CancellationToken ct = default
    ) =>
        eventListener.Reader
            .Filter(x => x is TEvent)
            .Transform(x => (TEvent)x)
            .Filter(predicate)
            .ReadAllAsync(ct);


    public async Task ShouldPublishInternalEventOfType<TEvent>(
        Func<TEvent, bool> predicate,
        long timeout = 5000
    )
    {
        try
        {
            var cts = new CancellationTokenSource();
            cts.CancelAfter(TimeSpan.FromMilliseconds(timeout));

            await foreach (var _ in PublishedInternalEventsOfType(predicate, cts.Token).ConfigureAwait(false))
                return;
        }
        catch (OperationCanceledException)
        {
            0.ShouldBe(1, "No events matching criteria were published");
        }
    }
}
