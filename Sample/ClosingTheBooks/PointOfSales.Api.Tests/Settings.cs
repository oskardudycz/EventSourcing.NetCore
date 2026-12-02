using Core.Testing.Fixtures;
using JasperFx.CommandLine;
using Xunit.Sdk;
using Xunit.v3;

[assembly: Parallelization(Mode = ParallelMode.None)]

[assembly: TestFramework(typeof(PointOfSales.Api.Tests.AssemblyFixture))]
[assembly: AssemblyFixture(typeof(PointOfSales.Api.Tests.TestPostgres))]
[assembly: AssemblyFixture(typeof(PointOfSales.Api.Tests.PointOfSalesApi))]

namespace PointOfSales.Api.Tests;

public sealed class AssemblyFixture: XunitTestFramework
{
    public AssemblyFixture()
    {
        JasperFxEnvironment.AutoStartHost = true;
    }
}

public class TestPostgres(): PostgresContainerFixture("ConnectionStrings__PointOfSales");
