using Core.Testing.Fixtures;
using Xunit;
using Xunit.Sdk;
using Xunit.v3;

[assembly: Parallelization(Mode = ParallelMode.None)]
[assembly: AssemblyFixture(typeof(ECommerce.Tests.ECommerceApps))]

namespace ECommerce.Tests;

public class TestPostgres(): PostgresContainerFixture(
    "ConnectionStrings__carts",
    "ConnectionStrings__orders",
    "ConnectionStrings__payments",
    "EventStore__ConnectionString",
    "ConnectionStrings__ShipmentsDatabase"
);

public class TestKafka(): KafkaContainerFixture("ConnectionStrings__kafka");
