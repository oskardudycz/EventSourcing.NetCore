var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres-db", password: builder.CreateStablePassword("sqlpassword", minLower: 1, minUpper: 1, minNumeric: 1, minSpecial: 0))
    .WithEnvironment("POSTGRES_MULTIPLE_DATABASES", "carts,payments,orders,shipments")
    .WithPgAdmin()
    .WithBindMount(
        "./Containers/Postgres/Init",
        "/docker-entrypoint-initdb.d")
    .WithDataVolume();

var cartsDb = postgres
    .AddDatabase("carts");

var ordersDb = postgres.AddDatabase("orders");

var paymentsDB = postgres.AddDatabase("payments");

var shipmentsDb = postgres.AddDatabase("shipments");

var kafka = builder.AddKafka("kafka")
    .WithDataVolume()
    .WithHealthCheck()
    .WithEnvironment("KAFKA_AUTO_CREATE_TOPICS_ENABLE", "true")
    .WithEnvironment("AUTO_CREATE_TOPICS_ENABLE", "true")
    .WithEnvironment("KAFKA_TOPIC_CREATE_BACKOFF_MS", "10000")
    .WithEnvironment("TOPIC_CREATE_BACKOFF_MS", "10000");

var shoppingCarts = builder.AddProject<Projects.Carts_Api>("api-shopping-carts")
    .WithHttpHealthCheck("/healthz/ready")
    .WithReference(cartsDb)
    .WithReference(kafka)
    .WaitFor(cartsDb)
    .WaitFor(kafka);

var payments = builder.AddProject<Projects.Payments_Api>("paymentsapi")
    .WithHttpHealthCheck("/healthz/ready")
    .WithReference(paymentsDB)
    .WithReference(kafka)
    .WaitFor(paymentsDB)
    .WaitFor(kafka);

var shipments = builder.AddProject<Projects.Shipments_Api>("api-shipments")
    .WithHttpHealthCheck("/healthz/ready")
    .WithReference(shipmentsDb)
    .WithReference(kafka)
    .WaitFor(shipmentsDb)
    .WaitFor(kafka);

var orders = builder.AddProject<Projects.Orders_Api>("api-orders")
    .WithReference(ordersDb)
    .WithReference(kafka)
    .WithReference(payments)
    .WithEnvironment("Payments__BaseAddress", payments.GetEndpoint("http"))
    .WithReference(shipments)
    .WaitFor(ordersDb)
    .WaitFor(kafka);

builder.AddProject<Projects.ECommerce_Gateway>("gateway")
    .WithReference(shoppingCarts)
    .WithReference(orders)
    .WithReference(payments)
    .WithReference(shipments)
    .WithEnvironment("ReverseProxy__Clusters__carts__Destinations__carts__Address", shoppingCarts.GetEndpoint("http"))
    .WithEnvironment("ReverseProxy__Clusters__orders__Destinations__orders__Address", orders.GetEndpoint("http"))
    .WithEnvironment("ReverseProxy__Clusters__payments__Destinations__payments__Address", payments.GetEndpoint("http"))
    .WithEnvironment("ReverseProxy__Clusters__shipments__Destinations__shipments__Address", shipments.GetEndpoint("http"));

builder.Build().Run();
