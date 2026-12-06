using Core.Testing.Fixtures;
using Xunit;
using Xunit.Sdk;
using Xunit.v3;

[assembly: Parallelization(Mode = ParallelMode.None)]
[assembly: AssemblyFixture(typeof(ECommerce.Tests.TestPostgres))]
[assembly: AssemblyFixture(typeof(ECommerce.Tests.TestKafka))]
[assembly: AssemblyFixture(typeof(ECommerce.Tests.CartsApi))]
[assembly: AssemblyFixture(typeof(ECommerce.Tests.OrdersApi))]
[assembly: AssemblyFixture(typeof(ECommerce.Tests.PaymentsApi))]
[assembly: AssemblyFixture(typeof(ECommerce.Tests.ShipmentsApi))]

namespace ECommerce.Tests;

public class TestPostgres(): PostgresContainerFixture(
    "ConnectionStrings__carts",
    "ConnectionStrings__orders",
    "ConnectionStrings__payments",
    "EventStore__ConnectionString",
    "ConnectionStrings__ShipmentsDatabase"
);

public class TestKafka(): KafkaContainerFixture("ConnectionStrings__kafka");
