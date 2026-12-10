using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;
using Aspire.Hosting.Testing;
using ECommerce.Tests.Grafana;
using Ogooreck.API;
using Xunit;

namespace ECommerce.Tests.AppHost;

public abstract class ECommerceAppHost: IAsyncLifetime
{
    private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(5);
    private static readonly string[] Apps = ["carts", "orders", "payments", "shipments", "gateway"];

    private readonly string bus;
    private readonly bool devTools;
    private readonly bool grafana;
    private readonly OtlpReceiver otlp = OtlpReceiver.Start();
    private DistributedApplication? app;

    protected ECommerceAppHost(string bus, bool devTools, bool? grafana = null)
    {
        this.bus = bus;
        this.devTools = devTools;
        this.grafana = grafana ?? devTools;
        Carts = Api("carts");
        Orders = Api("orders");
        Payments = Api("payments");
        Shipments = Api("shipments");
        Gateway = Api("gateway");
        Grafana = new GrafanaApi(() => App.GetEndpoint("grafana", "http"));
    }

    public DistributedApplication App =>
        app ?? throw new InvalidOperationException("The AppHost has not started yet.");

    public AppHostApi Carts { get; }

    public AppHostApi Orders { get; }

    public AppHostApi Payments { get; }

    public AppHostApi Shipments { get; }

    public AppHostApi Gateway { get; }

    public GrafanaApi Grafana { get; }

    public async ValueTask InitializeAsync()
    {
        Environment.SetEnvironmentVariable("ASPIRE_ALLOW_UNSECURED_TRANSPORT", "true");
        var ct = TestContext.Current.CancellationToken;
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.ECommerce_AppHost>(
            [$"--Parameters:messaging-bus={bus}", "--UseVolumes=false", $"--UseDevTools={devTools}", $"--UseGrafana={grafana}", $"--DatabaseName=ecommerce_{bus}"], ct);

        foreach (var project in builder.Resources.OfType<DotnetProjectResource>().ToList())
            builder.CreateResourceBuilder<DotnetProjectResource>(project.Name)
                .WithEnvironment("OTEL_EXPORTER_OTLP_ENDPOINT", otlp.Endpoint.ToString())
                .WithEnvironment("OTEL_EXPORTER_OTLP_PROTOCOL", "http/protobuf")
                .WithEnvironment("OTEL_BSP_SCHEDULE_DELAY", "200")
                .WithEnvironment("OTEL_METRIC_EXPORT_INTERVAL", "500");

        app = await builder.BuildAsync(ct);
        await app.StartAsync(ct).WaitAsync(StartTimeout, ct);

        foreach (var api in Apps)
            await app.ResourceNotifications.WaitForResourceHealthyAsync(api, ct).WaitAsync(StartTimeout, ct);
        if (grafana)
            await app.ResourceNotifications.WaitForResourceHealthyAsync("grafana", ct).WaitAsync(StartTimeout, ct);
    }

    public async ValueTask DisposeAsync()
    {
        await Gateway.DisposeAsync();
        await Shipments.DisposeAsync();
        await Payments.DisposeAsync();
        await Orders.DisposeAsync();
        await Carts.DisposeAsync();
        if (app is not null)
            await app.DisposeAsync();
        await otlp.DisposeAsync();
    }

    private AppHostApi Api(string resource) =>
        new(() => Task.FromResult(App.GetEndpoint(resource, "http")), otlp, new ShopCatchUp(() => App, bus));
}

public sealed class AppHostApi(Func<Task<Uri>> host, OtlpReceiver otlp, ShopCatchUp shop)
    : ApiSpecification(host, () => new SocketsHttpHandler { AllowAutoRedirect = false },
        spec => spec.Telemetry(otlp).CatchUp(shop.Idle));

public sealed class AppHostOnKafka(): ECommerceAppHost("kafka", devTools: true);

public sealed class AppHostOnRabbitMQ(): ECommerceAppHost("rabbitmq", devTools: true);

public sealed class ShopOnKafka(): ECommerceAppHost("kafka", devTools: false);

public sealed class ShopOnRabbitMQ(): ECommerceAppHost("rabbitmq", devTools: false);

public sealed class ShopWithGrafanaOnKafka(): ECommerceAppHost("kafka", devTools: false, grafana: true);

public sealed class ShopWithGrafanaOnRabbitMQ(): ECommerceAppHost("rabbitmq", devTools: false, grafana: true);

[CollectionDefinition(Name)]
public class AppHostOnKafkaCollection: ICollectionFixture<AppHostOnKafka>
{
    public const string Name = "AppHost on Kafka";
}

[CollectionDefinition(Name)]
public class AppHostOnRabbitMQCollection: ICollectionFixture<AppHostOnRabbitMQ>
{
    public const string Name = "AppHost on RabbitMQ";
}

[CollectionDefinition(Name)]
public class ShopOnKafkaCollection: ICollectionFixture<ShopOnKafka>
{
    public const string Name = "Shop on Kafka";
}

[CollectionDefinition(Name)]
public class ShopOnRabbitMQCollection: ICollectionFixture<ShopOnRabbitMQ>
{
    public const string Name = "Shop on RabbitMQ";
}

[CollectionDefinition(Name)]
public class ShopWithGrafanaOnKafkaCollection: ICollectionFixture<ShopWithGrafanaOnKafka>
{
    public const string Name = "Shop with Grafana on Kafka";
}

[CollectionDefinition(Name)]
public class ShopWithGrafanaOnRabbitMQCollection: ICollectionFixture<ShopWithGrafanaOnRabbitMQ>
{
    public const string Name = "Shop with Grafana on RabbitMQ";
}
