using System.Collections.Concurrent;
using System.Diagnostics;
using Core.Events;
using Core.Messaging;
using Core.Testing.Fixtures;
using Core.Testing.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Ogooreck.API;
using Xunit;
using static Ogooreck.API.ApiSpecification;

namespace Core.PostgreSQL.Tests;

public record OrderPlaced(string OrderId);

public record OrderShipped(string OrderId);

public record Received(object Message, MessageMetadata Metadata, string? TraceId);

public record StoredRow(
    string StreamId,
    long GlobalPosition,
    ulong TransactionId,
    Guid MessageId,
    string MessageType,
    string Data,
    string Metadata
);

public record DeadLetterRow(Guid MessageId, string MessageType, string Processor, string Reason, DateTime DeadLettered);

public sealed class OutboxTestApp: IAsyncDisposable
{
    private readonly ConcurrentQueue<Received> received = new();
    private readonly AppServices appServices = new();
    private ApiSpecification<OutboxTestApp> specification = null!;
    private bool disposed;

    private OutboxTestApp(string schema, NpgsqlDataSource dataSource, FakeTimeProvider clock, RecordedLogs logs)
    {
        Schema = schema;
        DataSource = dataSource;
        Clock = clock;
        Logs = logs;
    }

    public string Schema { get; }

    public NpgsqlDataSource DataSource { get; }

    public FakeTimeProvider Clock { get; }

    public RecordedLogs Logs { get; }

    public IServiceProvider Services => appServices.Services;

    public IReadOnlyList<Received> Received => received.ToList();

    public Func<object, Task> OnPublish { get; set; } = _ => Task.CompletedTask;

    public static async Task<OutboxTestApp> Start(
        PostgresContainerFixture postgres,
        Action<IServiceCollection, string> register,
        Action<IServiceCollection>? configure = null,
        string? schema = null,
        FakeTimeProvider? clock = null
    )
    {
        schema ??= NewSchema();
        var app = new OutboxTestApp(schema, postgres.DataSource, clock ?? NewClock(), new RecordedLogs());

        await using (var command = postgres.DataSource.CreateCommand(
                         $"create schema if not exists \"{schema}\"; create table if not exists \"{schema}\".orders(id text primary key)"))
            await command.ExecuteNonQueryAsync().ConfigureAwait(false);

        var services = new ServiceCollection();
        services
            .AddLogging(logging => logging.ClearProviders().AddProvider(app.Logs))
            .AddSingleton(postgres.DataSource)
            .AddSingleton(new MessageMapping().Trust(typeof(OrderPlaced).Namespace!))
            .AddSingleton(new InMemoryMessageBusOptions(false))
            .AddSingleton<IMessageBus, InMemoryMessageBus>()
            .AddSingleton(app.Recorder<OrderPlaced>())
            .AddSingleton(app.Recorder<OrderShipped>());
        register(services, schema);
        configure?.Invoke(services);

        app.specification = BusTestApp<OutboxTestApp>.Specification(services)
            .Use(app.appServices)
            .Use(new OutboxPlugin(app.Clock));
        await app.CaughtUp().ConfigureAwait(false);

        return app;
    }

    public static string NewSchema() => $"outbox_{Guid.NewGuid():N}";

    public static FakeTimeProvider NewClock() => new(DateTimeOffset.UtcNow);

    public Task Step(Func<CancellationToken, Task> action) =>
        specification.Given().When(Action(step => action(step.CancellationToken)))
            .Then([], TestContext.Current.CancellationToken);

    public Task CaughtUp() =>
        Step(_ => Task.CompletedTask);

    public Task Passes(TimeSpan duration) =>
        Step(_ =>
        {
            Clock.Advance(duration);
            return Task.CompletedTask;
        });

    private MessageHandler Recorder<TMessage>() =>
        new(typeof(TMessage), "recorder", async (_, envelope, _) =>
        {
            await OnPublish(envelope.Message).ConfigureAwait(false);
            received.Enqueue(new Received(envelope.Message, envelope.Metadata, Activity.Current?.TraceId.ToString()));
        });

    public static async Task InsertOrder(NpgsqlConnection connection, NpgsqlTransaction transaction, string schema,
        string orderId)
    {
        await using var command = new NpgsqlCommand($"insert into \"{schema}\".orders(id) values ($1)", connection,
            transaction);
        command.Parameters.Add(new NpgsqlParameter { Value = orderId });
        await command.ExecuteNonQueryAsync().ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<string>> Orders()
    {
        await using var command = DataSource.CreateCommand($"select id from \"{Schema}\".orders order by id");
        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
        var orders = new List<string>();
        while (await reader.ReadAsync().ConfigureAwait(false))
            orders.Add(reader.GetString(0));
        return orders;
    }

    public async Task<IReadOnlyList<StoredRow>> Rows()
    {
        await using var command = DataSource.CreateCommand(
            $"""
             select stream_id, global_position, transaction_id, message_id, message_type, message_data::text, message_metadata::text
             from "{Schema}".messages order by global_position
             """);
        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
        var rows = new List<StoredRow>();
        while (await reader.ReadAsync().ConfigureAwait(false))
            rows.Add(new StoredRow(
                reader.GetString(0),
                reader.GetInt64(1),
                await reader.GetFieldValueAsync<ulong>(2).ConfigureAwait(false),
                reader.GetGuid(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6)
            ));
        return rows;
    }

    public async Task<IReadOnlyList<DeadLetterRow>> DeadLetters()
    {
        await using var command = DataSource.CreateCommand(
            $"select message_id, message_type, processor, reason, dead_lettered from \"{Schema}\".dead_letters");
        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
        var rows = new List<DeadLetterRow>();
        while (await reader.ReadAsync().ConfigureAwait(false))
            rows.Add(new DeadLetterRow(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetDateTime(4)
            ));
        return rows;
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed)
            return;
        disposed = true;
        await specification.DisposeAsync().ConfigureAwait(false);
    }
}

public record RecordedLog(LogLevel Level, string Message, Exception? Exception);

public sealed class RecordedLogs: ILoggerProvider, ILogger
{
    private readonly ConcurrentQueue<RecordedLog> logs = new();

    public IReadOnlyList<RecordedLog> Errors => logs.Where(log => log.Level >= LogLevel.Error).ToList();

    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (IsEnabled(logLevel))
            logs.Enqueue(new RecordedLog(logLevel, formatter(state, exception), exception));
    }

    public void Dispose() { }
}
