using Microsoft.Extensions.Configuration;

var builder = DistributedApplication.CreateBuilder(args);

var useVolumes = builder.Configuration.GetValue("UseVolumes", true);
var useDevTools = builder.Configuration.GetValue("UseDevTools", true);
var useGrafana = builder.Configuration.GetValue("UseGrafana", useDevTools);

var sqlPassword = builder.AddParameter(
    "sqlpassword",
    new GenerateParameterDefault
    {
        MinLength = 22,
        Lower = true,
        Upper = true,
        Numeric = true,
        Special = false,
        MinLower = 1,
        MinUpper = 1,
        MinNumeric = 1,
        MinSpecial = 0
    },
    persist: true,
    secret: true);

var postgres = builder.AddPostgres("postgres-db", password: sqlPassword)
    .WithImageTag("18.7-alpine")
    .WithLifetime(ContainerLifetime.Persistent)
    .WithBindMount(
        "../docker/mcp/postgres",
        "/docker-entrypoint-initdb.d");

if (useVolumes)
    postgres.WithDataVolume();

var ecommerceDb = postgres.AddDatabase("postgres", builder.Configuration["DatabaseName"] ?? "postgres");

var kafka = builder.AddKafka("kafka", port: 9094)
    .WithImageTag("8.4.1")
    .WithLifetime(ContainerLifetime.Persistent)
    .WithEndpoint("internal", endpoint => endpoint.Port = 9095)
    .WithEndpointProxySupport(false)
    .WithHealthCheck()
    .WithEnvironment("KAFKA_AUTO_CREATE_TOPICS_ENABLE", "false");

if (useVolumes)
    kafka.WithDataVolume();

var rabbitmq = builder.AddRabbitMQ("rabbitmq", password: builder.AddParameter("rabbitmq-password", "guest", secret: true))
    .WithManagementPlugin(port: 15672)
    .WithImageTag("4.4.0-management")
    .WithLifetime(ContainerLifetime.Persistent);

var messagingBus = builder.AddParameter("messaging-bus", "kafka");

var workshopScenario = builder.Configuration["Parameters:workshop-scenario"] ?? "";

IResourceBuilder<ContainerResource>? grafana = null;
IResourceBuilder<ContainerResource>? eventCatalog = null;

if (useGrafana)
{
    grafana = builder.AddContainer("grafana", "grafana/otel-lgtm", "0.41.0")
        .WithEnvironment("GF_PLUGINS_PREINSTALL_AUTO_UPDATE", "false")
        .WithEnvironment("PROMETHEUS_EXTRA_ARGS", "--enable-feature=created-timestamp-zero-ingestion")
        .WithBindMount("../docker/observability/tempo-config.yaml", "/otel-lgtm/tempo-config.yaml", isReadOnly: true)
        .WithBindMount("../docker/observability/dashboards", "/otel-lgtm/dashboards", isReadOnly: true)
        .WithBindMount("../docker/observability/dashboards.yaml",
            "/otel-lgtm/grafana/conf/provisioning/dashboards/e-commerce.yaml", isReadOnly: true)
        .WithBindMount("../docker/observability/alerting/ecommerce.yaml",
            "/otel-lgtm/grafana/conf/provisioning/alerting/e-commerce.yaml", isReadOnly: true)
        .WithHttpEndpoint(port: 3000, targetPort: 3000, name: "http")
        .WithEndpoint(targetPort: 4317, name: "otlp-grpc", scheme: "http")
        .WithHttpEndpoint(targetPort: 4318, name: "otlp-http")
        .WithHttpHealthCheck("/api/health", endpointName: "http")
        .WithUrlForEndpoint("http", url => url.DisplayText = "Grafana")
        .WithUrlForEndpoint("otlp-grpc", url => url.DisplayLocation = UrlDisplayLocation.DetailsOnly)
        .WithUrlForEndpoint("otlp-http", url => url.DisplayLocation = UrlDisplayLocation.DetailsOnly);
}

if (useDevTools)
{
    eventCatalog = builder.AddContainer("eventcatalog", "oskardudycz/eventsourcing.netcore/e-commerce-eventcatalog",
            builder.Configuration["ECOMMERCE_IMAGE_TAG"] ?? "latest")
        .WithImageRegistry("ghcr.io")
        .WithHttpEndpoint(port: 3001, targetPort: 80, name: "http")
        .WithHttpHealthCheck("/")
        .WithUrlForEndpoint("http", url => url.DisplayText = "EventCatalog");

    builder.AddContainer("pgweb", "sosedoff/pgweb", "0.17.0")
        .WithArgs("--readonly", "--queries-dir=/queries")
        .WithEnvironment("PGWEB_DATABASE_URL", ReferenceExpression.Create($"{ecommerceDb.Resource.UriExpression}?sslmode=disable"))
        .WithBindMount("../docker/pgweb/queries", "/queries", isReadOnly: true)
        .WithHttpEndpoint(port: 8081, targetPort: 8081, name: "http")
        .WithUrlForEndpoint("http", url => url.DisplayText = "pgweb")
        .WithParentRelationship(postgres)
        .WaitFor(ecommerceDb);

    var kafbat = builder.AddContainer("kafbat-ui", "kafbat/kafka-ui", "v1.5.1")
        .WithImageRegistry("ghcr.io")
        .WithEnvironment("KAFKA_CLUSTERS_0_NAME", "e-commerce")
        .WithEnvironment("KAFKA_CLUSTERS_0_BOOTSTRAPSERVERS",
            ReferenceExpression.Create($"{kafka.Resource.Name}:{kafka.Resource.InternalEndpoint.Property(EndpointProperty.TargetPort)}"))
        .WithEnvironment("KAFKA_CLUSTERS_0_READONLY", "true")
        .WithEnvironment("MCP_ENABLED", "true")
        .WithHttpEndpoint(port: 8090, targetPort: 8080, name: "http")
        .WithUrlForEndpoint("http", url => url.DisplayText = "Kafbat UI")
        .WithParentRelationship(kafka)
        .WaitFor(kafka);

    if (grafana is not null)
        builder.AddContainer("grafana-mcp", "grafana/mcp-grafana", "2.4.0")
            .WithArgs("-t", "streamable-http", "--address=0.0.0.0:8000", "--allowed-hosts=localhost:8091,127.0.0.1:8091",
                "--disable-write")
            .WithEnvironment("GRAFANA_URL", grafana.GetEndpoint("http"))
            .WithHttpEndpoint(port: 8091, targetPort: 8000, name: "mcp")
            .WithUrlForEndpoint("mcp", url => url.DisplayLocation = UrlDisplayLocation.DetailsOnly)
            .WithParentRelationship(grafana)
            .WaitFor(grafana);

    var postgresMcp = builder.AddContainer("postgres-mcp", "crystaldba/postgres-mcp", "0.3.0")
        .WithArgs("--access-mode=restricted", "--transport=sse", "--sse-host=0.0.0.0", "--sse-port=8000")
        .WithEnvironment("DATABASE_URI",
            ReferenceExpression.Create($"postgresql://agent:agent@{postgres.Resource.PrimaryEndpoint.Property(EndpointProperty.HostAndPort)}/{ecommerceDb.Resource.DatabaseName}"))
        .WithHttpEndpoint(port: 8092, targetPort: 8000, name: "mcp")
        .WithUrlForEndpoint("mcp", url => url.DisplayLocation = UrlDisplayLocation.DetailsOnly)
        .WithParentRelationship(postgres)
        .WaitFor(ecommerceDb);

    builder.AddContainer("postgres-mcp-bridge", "supercorp/supergateway", "4.2.4")
        .WithArgs("--sse", ReferenceExpression.Create($"{postgresMcp.GetEndpoint("mcp")}/sse"),
            "--outputTransport", "streamableHttp", "--stateful", "--port", "8000")
        .WithHttpEndpoint(port: 8093, targetPort: 8000, name: "mcp")
        .WithUrlForEndpoint("mcp", url => url.DisplayLocation = UrlDisplayLocation.DetailsOnly)
        .WithParentRelationship(postgresMcp)
        .WaitFor(postgresMcp);

    builder.AddContainer("kafbat-mcp-bridge", "supercorp/supergateway", "4.2.4")
        .WithArgs("--sse", ReferenceExpression.Create($"{kafbat.GetEndpoint("http")}/mcp/sse"),
            "--outputTransport", "streamableHttp", "--stateful", "--port", "8000")
        .WithHttpEndpoint(port: 8094, targetPort: 8000, name: "mcp")
        .WithUrlForEndpoint("mcp", url => url.DisplayLocation = UrlDisplayLocation.DetailsOnly)
        .WithParentRelationship(kafbat)
        .WaitFor(kafbat);

    builder.AddContainer("rabbitmq-mcp", "supercorp/supergateway", "4.2.4-uvx")
        .WithArgs("--stdio", "uvx --exclude-newer 2026-11-28 amq-mcp-server-rabbitmq==4.0.0",
            "--outputTransport", "streamableHttp", "--stateful", "--port", "8000")
        .WithHttpEndpoint(port: 8095, targetPort: 8000, name: "mcp")
        .WithUrlForEndpoint("mcp", url => url.DisplayLocation = UrlDisplayLocation.DetailsOnly)
        .WithParentRelationship(rabbitmq)
        .WaitFor(rabbitmq);
}

var shoppingCarts = builder.AddDotnetProject("carts", "../Carts/Carts.Api/Carts.Api.csproj")
    .WithHttpHealthCheck("/healthz/ready")
    .WithReference(ecommerceDb, "carts")
    .WithReference(kafka)
    .WithReference(rabbitmq)
    .WithEnvironment("Messaging__Bus", messagingBus)
    .WithEnvironment("Workshop__Scenario", workshopScenario)
    .WithUrlForEndpoint("http", _ => new() { Url = "/scalar", DisplayText = "Scalar" })
    .WaitFor(ecommerceDb)
    .WaitFor(kafka)
    .WaitFor(rabbitmq);

var payments = builder.AddDotnetProject("payments", "../Payments/Payments.Api/Payments.Api.csproj")
    .WithHttpHealthCheck("/healthz/ready")
    .WithReference(ecommerceDb, "payments")
    .WithReference(kafka)
    .WithReference(rabbitmq)
    .WithEnvironment("Messaging__Bus", messagingBus)
    .WithEnvironment("Workshop__Scenario", workshopScenario)
    .WithUrlForEndpoint("http", _ => new() { Url = "/scalar", DisplayText = "Scalar" })
    .WaitFor(ecommerceDb)
    .WaitFor(kafka)
    .WaitFor(rabbitmq);

var shipments = builder.AddDotnetProject("shipments", "../Shipments/Shipments.Api/Shipments.Api.csproj")
    .WithHttpHealthCheck("/healthz/ready")
    .WithReference(ecommerceDb, "shipments")
    .WithReference(kafka)
    .WithReference(rabbitmq)
    .WithEnvironment("Messaging__Bus", messagingBus)
    .WithEnvironment("Workshop__Scenario", workshopScenario)
    .WithUrlForEndpoint("http", _ => new() { Url = "/scalar", DisplayText = "Scalar" })
    .WaitFor(ecommerceDb)
    .WaitFor(kafka)
    .WaitFor(rabbitmq);

var orders = builder.AddDotnetProject("orders", "../Orders/Orders.Api/Orders.Api.csproj")
    .WithHttpHealthCheck("/healthz/ready")
    .WithReference(ecommerceDb, "orders")
    .WithReference(kafka)
    .WithReference(rabbitmq)
    .WithReference(payments)
    .WithEnvironment("Payments__BaseAddress", payments.GetEndpoint("http"))
    .WithReference(shipments)
    .WithEnvironment("Messaging__Bus", messagingBus)
    .WithEnvironment("Workshop__Scenario", workshopScenario)
    .WithUrlForEndpoint("http", _ => new() { Url = "/scalar", DisplayText = "Scalar" })
    .WaitFor(ecommerceDb)
    .WaitFor(kafka)
    .WaitFor(rabbitmq);

shoppingCarts
    .WithEnvironment("Workshop__Apps__carts", shoppingCarts.GetEndpoint("http"))
    .WithEnvironment("Workshop__Apps__orders", orders.GetEndpoint("http"))
    .WithEnvironment("Workshop__Apps__payments", payments.GetEndpoint("http"))
    .WithEnvironment("Workshop__Apps__shipments", shipments.GetEndpoint("http"));

var gateway = builder.AddDotnetProject("gateway", "../ECommerce.Gateway/ECommerce.Gateway.csproj")
    .WithEndpoint("http", endpoint => endpoint.Port = 8080)
    .WithReference(shoppingCarts)
    .WithReference(orders)
    .WithReference(payments)
    .WithReference(shipments)
    .WithEnvironment("ReverseProxy__Clusters__carts__Destinations__carts__Address", shoppingCarts.GetEndpoint("http"))
    .WithEnvironment("ReverseProxy__Clusters__orders__Destinations__orders__Address", orders.GetEndpoint("http"))
    .WithEnvironment("ReverseProxy__Clusters__payments__Destinations__payments__Address", payments.GetEndpoint("http"))
    .WithEnvironment("ReverseProxy__Clusters__shipments__Destinations__shipments__Address", shipments.GetEndpoint("http"))
    .WithUrlForEndpoint("http", url =>
    {
        url.Url = "/shop";
        url.DisplayText = "Shop";
    })
    .WithUrlForEndpoint("http", _ => new() { Url = "/sandbox/warehouse", DisplayText = "Sandbox warehouse" })
    .WithUrlForEndpoint("http", _ => new() { Url = "/sandbox/payments", DisplayText = "Sandbox payments" })
    .WithUrlForEndpoint("http", _ => new() { Url = "/developer-tools", DisplayText = "Developer tools" });

if (grafana is not null)
{
    foreach (var app in (IResourceBuilder<IResourceWithEnvironment>[])[shoppingCarts, payments, shipments, orders, gateway])
        app.WithEnvironment("Grafana__OtlpEndpoint", grafana.GetEndpoint("otlp-http"));

    foreach (var app in (IResourceBuilder<IResourceWithEnvironment>[])[shoppingCarts, orders])
        app.WithEnvironment("Shop__GrafanaUrl", grafana.GetEndpoint("http"));
}

if (eventCatalog is not null)
    foreach (var app in (IResourceBuilder<IResourceWithEnvironment>[])[shoppingCarts, orders])
        app.WithEnvironment("Shop__EventCatalogUrl", eventCatalog.GetEndpoint("http"));

if (useDevTools)
    builder.AddDotnetProject("shopper", "../ECommerce.Shopper/ECommerce.Shopper.csproj")
        .WithEnvironment("Shop__Url", gateway.GetEndpoint("http"))
        .WithEnvironment("Workshop__Scenario", workshopScenario)
        .WaitFor(gateway)
        .WaitFor(shoppingCarts)
        .WaitFor(orders)
        .WaitFor(payments)
        .WaitFor(shipments);

if (builder.Configuration["APPS_ENVIRONMENT"] is { Length: > 0 } appsEnvironment)
    foreach (var app in (IResourceBuilder<IResourceWithEnvironment>[])[shoppingCarts, payments, shipments, orders])
        app.WithEnvironment("ASPNETCORE_ENVIRONMENT", appsEnvironment);

builder.Build().Run();
