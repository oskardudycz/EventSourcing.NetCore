using Dapper;
using Npgsql;
using Shouldly;
using Tools.Tools;
using Xunit;

namespace EventStoreBasics.Tests;

public class Exercise03CreateAppendEventFunction: IAsyncLifetime
{
    public record User(
        string Name
    );

    public record UserCreated(
        string Name
    );

    private readonly NpgsqlConnection databaseConnection;
    private readonly PostgresSchemaProvider schemaProvider;
    private readonly EventStore eventStore;


    private const string AppendEventFunctionName = "append_event";

    /// <summary>
    /// Inits Event Store
    /// </summary>
    public Exercise03CreateAppendEventFunction()
    {
        databaseConnection = PostgresDbConnectionProvider.GetFreshDbConnection();
        schemaProvider = new PostgresSchemaProvider(databaseConnection);

        // Create Event Store
        eventStore = new EventStore(databaseConnection);
    }

    [Fact]
    public void AppendEventFunction_ShouldBeCreated()
    {
        var appendFunctionExists = schemaProvider
            .FunctionExists(AppendEventFunctionName);

        appendFunctionExists.ShouldBeTrue();
    }

    [Fact]
    public async Task AppendEventFunction_WhenStreamDoesNotExist_CreateNewStream_And_AppendNewEvent()
    {
        var streamId = Guid.CreateVersion7();
        var @event = new UserCreated("John Doe");

        var result = await eventStore.AppendEvent<User>(streamId, @event, ct: TestContext.Current.CancellationToken);

        result.ShouldBeTrue();

        var wasStreamCreated = await databaseConnection.QuerySingleAsync<bool>(
            "select exists (select 1 from streams where id = @streamId)", new { streamId }
        );
        wasStreamCreated.ShouldBeTrue();

        var wasEventAppended = await databaseConnection.QuerySingleAsync<bool>(
            "select exists (select 1 from events where stream_id = @streamId)", new { streamId }
        );
        wasEventAppended.ShouldBeTrue();
    }

    public ValueTask InitializeAsync() =>
        new(eventStore.Init());

    public async ValueTask DisposeAsync() =>
        await eventStore.DisposeAsync();
}
