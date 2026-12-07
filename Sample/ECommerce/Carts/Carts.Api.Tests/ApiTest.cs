using System.Text;
using Carts.Api.CurrentShoppingCarts;
using Carts.Api.Tests.CurrentShoppingCarts;
using Carts.Messaging;
using Carts.Pricing;
using Core.Events;
using Core.Kafka.Events;
using Core.Kafka.Producers;
using Core.OpenTelemetry.Serialization;
using Core.Serialization.SystemTextJson;
using Core.Testing;
using Core.Testing.Fixtures;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Ogooreck.Kafka;
using Ogooreck.Marten;
using Xunit;

namespace Carts.Api.Tests;

public class ShoppingCartsApplicationFactory(string kafkaBootstrapServers): TestWebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("ConnectionStrings:kafka", kafkaBootstrapServers);
        builder.ConfigureTestServices(services =>
            services
                .AddSingleton<IProductPriceCalculator, ChangeablePrices>()
                .AddSingleton(Time.Clock)
                .AddSingleton(new LongPollingDeadline(TimeSpan.FromMilliseconds(50))));
    }
}

public static class EventStore
{
    public static readonly MartenPlugin Marten = new();
}

public static class Messaging
{
    private static readonly Type[] MessageTypes = [typeof(ShoppingCartCheckedOut)];

    public static readonly KafkaPlugin<string, string> Kafka = KafkaPlugin.Decorating().Read(Read);

    private static Observed Read(KafkaMessage<string, string> recorded)
    {
        var typeName = Encoding.UTF8.GetString(recorded.Message.Headers.GetLastBytes(KafkaProducer.TypeId));
        var type = MessageTypes.Single(type => type.Name == typeName);
        var envelope = (IMessageEnvelope)recorded.Message.Value.FromJson(
            typeof(MessageEnvelope<>).MakeGenericType(type), new PropagationContextJsonConverter(),
            new NoMessageSourceJsonConverter())!;
        var context = envelope.Metadata.PropagationContext?.ActivityContext;

        return new Observed(envelope.Message, context is { } trace ? $"00-{trace.TraceId}-{trace.SpanId}-01" : null);
    }
}

public class ApiFixture: IDisposable
{
    public ApiFixture(KafkaContainerFixture kafka) =>
        API = ApiSpecification.For<Program>(_ => new ShoppingCartsApplicationFactory(kafka.BootstrapServers))
            .Use(EventStore.Marten)
            .Use(Messaging.Kafka)
            .PublishingWith<MessageBus>((bus, request, ct) => bus.Publish(request.Messages, ct));

    public ApiSpecification<Program> API { get; }

    public void Dispose() => API.Dispose();
}

[CollectionDefinition("ApiTests")]
public class DatabaseCollection: ICollectionFixture<ApiFixture>;

[Collection("ApiTests")]
public abstract class ApiTest(ApiFixture fixture)
{
    protected readonly ApiSpecification<Program> API = fixture.API;
}
