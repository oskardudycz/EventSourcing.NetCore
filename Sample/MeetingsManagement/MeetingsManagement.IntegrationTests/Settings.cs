using Core.Testing.Fixtures;
using Xunit;
using Xunit.Sdk;
using Xunit.v3;

[assembly: Parallelization(Mode = ParallelMode.None)]
[assembly: AssemblyFixture(typeof(MeetingsManagement.IntegrationTests.TestPostgres))]
[assembly: AssemblyFixture(typeof(MeetingsManagement.IntegrationTests.Meetings.MeetingsApi))]

namespace MeetingsManagement.IntegrationTests;

public class TestPostgres(): PostgresContainerFixture("EventStore__ConnectionString");
