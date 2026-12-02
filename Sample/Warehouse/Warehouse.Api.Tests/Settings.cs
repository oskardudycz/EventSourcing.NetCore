using Core.Testing.Fixtures;
using Xunit;

[assembly: AssemblyFixture(typeof(Warehouse.Api.Tests.TestPostgres))]
[assembly: AssemblyFixture(typeof(Warehouse.Api.Tests.WarehouseApi))]

namespace Warehouse.Api.Tests;

public class TestPostgres(): PostgresContainerFixture("ConnectionStrings__WarehouseDB");
