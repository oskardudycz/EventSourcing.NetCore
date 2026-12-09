using System.Net;
using System.Net.Sockets;

namespace ECommerce.WorkshopKit.Tests;

public record WorkshopPorts(
    int Shop,
    int Grafana,
    int OtlpGrpc,
    int OtlpHttp,
    int Postgres,
    int Kafka,
    int RabbitMQ,
    int RabbitMQManagement,
    int KafbatUI,
    int Pgweb,
    int EventCatalog,
    int GrafanaMcp,
    int PostgresMcp,
    int PostgresMcpBridge,
    int KafbatMcpBridge,
    int RabbitMQMcp)
{
    public static WorkshopPorts Free() =>
        new(FreePort(), FreePort(), FreePort(), FreePort(), FreePort(), FreePort(), FreePort(), FreePort(),
            FreePort(), FreePort(), FreePort(), FreePort(), FreePort(), FreePort(), FreePort(), FreePort());

    public Dictionary<string, string> Environment() =>
        new()
        {
            ["SHOP_PORT"] = $"{Shop}",
            ["GRAFANA_PORT"] = $"{Grafana}",
            ["OTEL_GRPC_PORT"] = $"{OtlpGrpc}",
            ["OTEL_HTTP_PORT"] = $"{OtlpHttp}",
            ["POSTGRES_PORT"] = $"{Postgres}",
            ["KAFKA_PORT"] = $"{Kafka}",
            ["RABBITMQ_PORT"] = $"{RabbitMQ}",
            ["RABBITMQ_MANAGEMENT_PORT"] = $"{RabbitMQManagement}",
            ["KAFBAT_UI_PORT"] = $"{KafbatUI}",
            ["PGWEB_PORT"] = $"{Pgweb}",
            ["EVENTCATALOG_PORT"] = $"{EventCatalog}",
            ["GRAFANA_MCP_PORT"] = $"{GrafanaMcp}",
            ["POSTGRES_MCP_PORT"] = $"{PostgresMcp}",
            ["POSTGRES_MCP_BRIDGE_PORT"] = $"{PostgresMcpBridge}",
            ["KAFBAT_MCP_BRIDGE_PORT"] = $"{KafbatMcpBridge}",
            ["RABBITMQ_MCP_PORT"] = $"{RabbitMQMcp}"
        };

    public int ByShippedPort(int shippedPort) =>
        shippedPort switch
        {
            8091 => GrafanaMcp,
            8092 => PostgresMcp,
            8093 => PostgresMcpBridge,
            8090 => KafbatUI,
            8094 => KafbatMcpBridge,
            8095 => RabbitMQMcp,
            _ => throw new ArgumentOutOfRangeException(nameof(shippedPort), shippedPort, "No workshop port for it")
        };

    public Uri ShopUrl => Url(Shop);

    public Uri GrafanaUrl => Url(Grafana);

    public Uri KafbatUIUrl => Url(KafbatUI);

    public Uri RabbitMQManagementUrl => Url(RabbitMQManagement);

    public Uri PgwebUrl => Url(Pgweb);

    public Uri EventCatalogUrl => Url(EventCatalog);

    public static Uri Url(int port) => new($"http://localhost:{port}");

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
