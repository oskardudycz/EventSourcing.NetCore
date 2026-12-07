using Core.Events;
using Core.Ids;
using Core.OpenTelemetry;
using Core.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;

namespace Orders.Api.Tests;

public sealed class OrdersApi(): ApiSpecification<Program>(
    _ => new TestWebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        builder.ConfigureTestServices(services =>
            services.AddSingleton<IIdGenerator, OrderIds>().AddSingleton(Time.Clock))),
    spec => spec.Use(EventStore.Marten).PublishingWith<IEventBus>(PublishToEventBus))
{
    private static async Task PublishToEventBus(IEventBus eventBus, PublishRequest request, CancellationToken ct)
    {
        foreach (var message in request.Messages)
            await eventBus.Publish(
                MessageEnvelope.From(
                    message,
                    new MessageMetadata(Guid.CreateVersion7().ToString(), 0, 0, TelemetryPropagator.GetPropagationContext())
                ),
                ct
            );
    }
}
