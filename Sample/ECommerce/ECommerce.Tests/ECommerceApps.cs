using ECommerce.Tests.Grafana;
using ECommerce.Tests.Shop;
using Ogooreck.Kafka;
using Ogooreck.RabbitMQ;
using Xunit;

namespace ECommerce.Tests;

public sealed class ECommerceApps: IAsyncLifetime
{
    private readonly TestPostgres postgres = new();
    private readonly TestKafka kafka = new();
    private readonly TestRabbitMQ rabbitMQ = new();
    private readonly TestGrafana grafana = new();

    public ECommerceApps()
    {
        Gateway = new GatewayApi(this);
        Grafana = new GrafanaApi(() => grafana.Url);
    }

    public ShopApps OnKafka { get; } = new("kafka", shop => KafkaPlugin.Decorating<string, byte[]>().Read(shop.Observe));

    public ShopApps OnRabbitMQ { get; } = new("rabbitmq", _ => RabbitMQPlugin.Decorating());

    public CartsApi Carts => OnKafka.Carts;

    public PaymentsApi Payments => OnKafka.Payments;

    public ShipmentsApi Shipments => OnKafka.Shipments;

    public OrdersApi Orders => OnKafka.Orders;

    public GatewayApi Gateway { get; }

    public GrafanaApi Grafana { get; }

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await postgres.InitializeAsync();
        await kafka.InitializeAsync();
        await rabbitMQ.InitializeAsync();
        await grafana.InitializeAsync();
        await OnKafka.Start(ct);
        await OnRabbitMQ.Start(ct);
        await Gateway.Given().When(Ogooreck.API.ApiSpecification.Action(_ => Task.CompletedTask)).Then([], ct);
    }

    public async ValueTask DisposeAsync()
    {
        await Gateway.DisposeAsync();
        await OnRabbitMQ.DisposeAsync();
        await OnKafka.DisposeAsync();
        await grafana.DisposeAsync();
        await rabbitMQ.DisposeAsync();
        await kafka.DisposeAsync();
        await postgres.DisposeAsync();
    }
}
