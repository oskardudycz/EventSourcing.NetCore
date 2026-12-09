using System.Diagnostics;
using Core.Marten.OpenTelemetry;
using Core.Messaging;
using JasperFx;
using JasperFx.Events;
using Marten;
using Polly;
using Polly.Retry;

namespace Core.Marten.Commands;

public class CommandHandler<TId, TState, TEvent>(
    ISessionFactory sessionFactory,
    Func<TId, string> mapToStreamId,
    Func<TState> initial,
    Func<TState, TEvent, TState> evolve,
    Action<string, IReadOnlyList<TEvent>, IReadOnlyList<TEvent>>? appended = null
) where TEvent : notnull
{
    private static readonly ResiliencePipeline RetryOnConflict = new ResiliencePipelineBuilder()
        .AddRetry(new RetryStrategyOptions
        {
            ShouldHandle = new PredicateBuilder().Handle<ConcurrencyException>(),
            MaxRetryAttempts = 2,
            Delay = TimeSpan.Zero
        })
        .Build();

    public async Task<TState> Get(TId id, CancellationToken ct)
    {
        await using var session = sessionFactory.QuerySession();

        return Fold(await EventsOf(session, mapToStreamId(id), ct).ConfigureAwait(false));
    }

    public async Task<long> Handle<TCommand>(
        TId id,
        TCommand command,
        Func<TCommand, TState, TEvent[]> decide,
        CancellationToken ct
    ) =>
        await RetryOnConflict.ExecuteAsync(
            async token => await HandleOnce(id, command, decide, null, token).ConfigureAwait(false),
            ct
        ).ConfigureAwait(false);

    public async Task<long> HandleForTheCustomerOfTheStream<TCommand>(
        TId id,
        TCommand command,
        Func<TCommand, TState, TEvent[]> decide,
        CancellationToken ct
    ) =>
        await RetryOnConflict.ExecuteAsync(
            async token => await HandleOnceForTheCustomerOfTheStream(id, command, decide, token).ConfigureAwait(false),
            ct
        ).ConfigureAwait(false);

    public Task<long> Handle<TCommand>(
        TId id,
        long expectedVersion,
        TCommand command,
        Func<TCommand, TState, TEvent[]> decide,
        CancellationToken ct
    )
    {
        if (expectedVersion < 1)
            throw new ConcurrencyException(
                $"Cannot handle a command on stream {mapToStreamId(id)}: expected version {expectedVersion} is not a stream version",
                null!
            );

        return HandleOnce(id, command, decide, expectedVersion, ct);
    }

    private async Task<long> HandleOnce<TCommand>(
        TId id,
        TCommand command,
        Func<TCommand, TState, TEvent[]> decide,
        long? clientVersion,
        CancellationToken ct
    )
    {
        var streamId = mapToStreamId(id);
        await using var session = sessionFactory.OpenSession();
        var events = await EventsOf(session, streamId, ct).ConfigureAwait(false);

        return await Append(session, streamId, events, command, decide, clientVersion, ct).ConfigureAwait(false);
    }

    private async Task<long> HandleOnceForTheCustomerOfTheStream<TCommand>(
        TId id,
        TCommand command,
        Func<TCommand, TState, TEvent[]> decide,
        CancellationToken ct
    )
    {
        var streamId = mapToStreamId(id);
        await using var session = sessionFactory.OpenSession();
        var events = await EventsOf(session, streamId, ct).ConfigureAwait(false);

        var customerId = CustomerOf(events);
        if (customerId != null)
            session.SetHeader(MessageContext.CustomerId, customerId);
        using var customer = customerId != null ? MessageContext.ForCustomer(customerId) : null;

        return await Append(session, streamId, events, command, decide, null, ct).ConfigureAwait(false);
    }

    private async Task<long> Append<TCommand>(
        IDocumentSession session,
        string streamId,
        IReadOnlyList<IEvent> events,
        TCommand command,
        Func<TCommand, TState, TEvent[]> decide,
        long? clientVersion,
        CancellationToken ct
    )
    {
        var version = events.Count == 0 ? 0 : events[^1].Version;

        var pastEvents = events.Select(@event => (TEvent)@event.Data).ToList();
        var newEvents = decide(command, pastEvents.Aggregate(initial(), evolve));

        if (newEvents.Length == 0)
            return clientVersion ?? version;

        var expectedVersion = clientVersion ?? version;

        session.PropagateTelemetry(Activity.Current);

        if (expectedVersion == 0)
            session.Events.StartStream(streamId, newEvents.Cast<object>().ToArray());
        else
            session.Events.Append(streamId, expectedVersion + newEvents.Length, newEvents.Cast<object>().ToArray());

        try
        {
            await session.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is global::Marten.Exceptions.ExistingStreamIdCollisionException
                                              or ExistingStreamIdCollisionException
                                              or EventStreamUnexpectedMaxEventIdException)
        {
            throw new ConcurrencyException(
                $"Cannot append to stream {streamId}: expected {Describe(expectedVersion)}, but it has changed",
                exception
            );
        }

        appended?.Invoke(streamId, pastEvents, newEvents);

        return expectedVersion + newEvents.Length;
    }

    private static async Task<IReadOnlyList<IEvent>> EventsOf(IQuerySession session, string streamId,
        CancellationToken ct) =>
        await session.Events.FetchStreamAsync(streamId, token: ct).ConfigureAwait(false);

    private static string? CustomerOf(IReadOnlyList<IEvent> events) =>
        events.Select(@event => @event.GetHeader(MessageContext.CustomerId)?.ToString()).LastOrDefault(id => id != null);

    private TState Fold(IReadOnlyList<IEvent> events) =>
        events.Select(@event => (TEvent)@event.Data).Aggregate(initial(), evolve);

    private static string Describe(long version) =>
        version == 0 ? "no stream" : $"version {version}";
}
