using Core.Marten;
using Core.Marten.Commands;
using Core.Messaging;
using Core.Testing.Fixtures;
using JasperFx;
using Marten.Integration.Tests.TestsInfrastructure;
using Shouldly;
using Xunit;

namespace Marten.Integration.Tests.Commands;

public class CommandHandlerTests: MartenTest
{
    private readonly CompetingWriter competingWriter = new();
    private readonly List<Counter> statesDecidedOn = [];
    private readonly Guid counterId = Guid.CreateVersion7();
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;
    private readonly IDocumentStore store;
    private readonly CommandHandler<Guid, Counter, CounterEvent> handler;

    public CommandHandlerTests(PostgresContainerFixture postgres) : base(postgres.ConnectionString, false)
    {
        store = DocumentStoreProvider.Get(ConnectionString, SchemaName,
            options =>
            {
                options.Listeners.Add(competingWriter);
                options.Events.MetadataConfig.EnableAll();
            });
        handler = new CommandHandler<Guid, Counter, CounterEvent>(new MessageContextSessionFactory(store), MapToStreamId, Counter.Initial,
            Counter.Evolve);
    }

    [Fact]
    public async Task HandlingACommandFoldsTheStreamAndAppendsWithTheVersionRead()
    {
        var afterOpen = await handler.Handle(counterId, new CounterCommand.Open("clicks"), Decide, ct);

        var afterIncrement = await handler.Handle(counterId, new CounterCommand.Increment(3), Decide, ct);

        afterOpen.ShouldBe(1);
        afterIncrement.ShouldBe(2);
        statesDecidedOn.ShouldBe([Counter.Initial(), new Counter("clicks", 0)]);
        (await EventsIn(counterId)).ShouldBe([new CounterEvent.Opened("clicks"), new CounterEvent.Incremented(3)]);
    }

    [Fact]
    public async Task EventsOfACommandCarryTheCorrelationCausationAndCustomerOfTheFlowThatHandledIt()
    {
        using (MessageContext.Publishing("correlation-1", "causation-1", "customer-1"))
            await handler.Handle(counterId, new CounterCommand.Open("clicks"), Decide, ct);

        await using var session = store.QuerySession();
        var opened = (await session.Events.FetchStreamAsync(MapToStreamId(counterId), token: ct)).ShouldHaveSingleItem();
        opened.CorrelationId.ShouldBe("correlation-1");
        opened.CausationId.ShouldBe("causation-1");
        opened.Headers.ShouldNotBeNull()[MessageContext.CustomerId].ToString().ShouldBe("customer-1");
    }

    [Fact]
    public async Task EventsOfACommandForTheCustomerOfTheStreamCarryTheCustomerOfItsEarlierEvents()
    {
        using (MessageContext.Publishing("correlation-1", "causation-1", "customer-1"))
            await handler.Handle(counterId, new CounterCommand.Open("clicks"), Decide, ct);

        await handler.HandleForTheCustomerOfTheStream(counterId, new CounterCommand.Increment(3), Decide, ct);

        await using var session = store.QuerySession();
        var incremented = (await session.Events.FetchStreamAsync(MapToStreamId(counterId), token: ct))[^1];
        incremented.Data.ShouldBe(new CounterEvent.Incremented(3));
        incremented.Headers.ShouldNotBeNull()[MessageContext.CustomerId].ToString().ShouldBe("customer-1");
    }

    [Fact]
    public async Task ACommandThatDecidesNothingAppendsNothing()
    {
        await handler.Handle(counterId, new CounterCommand.Open("clicks"), Decide, ct);

        var version = await handler.Handle(counterId, new CounterCommand.Open("clicks"), Decide, ct);

        version.ShouldBe(1);
        (await EventsIn(counterId)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task ACommandOnAnUnknownStreamThatDecidesNothingReportsNoStream()
    {
        var version = await handler.Handle(counterId, new CounterCommand.Increment(0), Decide, ct);

        version.ShouldBe(0);
        (await EventsIn(counterId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task AConflictWithoutAClientVersionIsRetriedUpToThreeAttempts()
    {
        await handler.Handle(counterId, new CounterCommand.Open("clicks"), Decide, ct);
        statesDecidedOn.Clear();
        competingWriter.CompeteBeforeTheNextAppends(2);

        var version = await handler.Handle(counterId, new CounterCommand.Increment(10), Decide, ct);

        statesDecidedOn.Count.ShouldBe(3);
        version.ShouldBe(4);
        (await handler.Get(counterId, ct)).Total.ShouldBe(12);
    }

    [Fact]
    public async Task AThirdConflictWithoutAClientVersionFailsTheCommand()
    {
        await handler.Handle(counterId, new CounterCommand.Open("clicks"), Decide, ct);
        statesDecidedOn.Clear();
        competingWriter.CompeteBeforeTheNextAppends(3);

        var exception = await Should.ThrowAsync<ConcurrencyException>(async () =>
            await handler.Handle(counterId, new CounterCommand.Increment(10), Decide, ct));

        exception.Message.ShouldContain(MapToStreamId(counterId));
        statesDecidedOn.Count.ShouldBe(3);
        (await handler.Get(counterId, ct)).Total.ShouldBe(3);
    }

    [Fact]
    public async Task AConflictWithAClientVersionIsNotRetried()
    {
        await handler.Handle(counterId, new CounterCommand.Open("clicks"), Decide, ct);
        await handler.Handle(counterId, new CounterCommand.Increment(1), Decide, ct);
        statesDecidedOn.Clear();

        await Should.ThrowAsync<ConcurrencyException>(async () =>
            await handler.Handle(counterId, 1, new CounterCommand.Increment(10), Decide, ct));

        statesDecidedOn.Count.ShouldBe(1);
        (await handler.Get(counterId, ct)).Total.ShouldBe(1);
    }

    [Fact]
    public async Task ACommandWithTheCurrentClientVersionIsAppendedAndReturnsTheNextVersion()
    {
        await handler.Handle(counterId, new CounterCommand.Open("clicks"), Decide, ct);

        var version = await handler.Handle(counterId, 1, new CounterCommand.Increment(10), Decide, ct);

        version.ShouldBe(2);
        (await handler.Get(counterId, ct)).Total.ShouldBe(10);
    }

    [Fact]
    public async Task ACommandWithAClientVersionThatDecidesNothingReturnsThatVersion()
    {
        await handler.Handle(counterId, new CounterCommand.Open("clicks"), Decide, ct);
        await handler.Handle(counterId, new CounterCommand.Increment(1), Decide, ct);

        var version = await handler.Handle(counterId, 2, new CounterCommand.Increment(0), Decide, ct);

        version.ShouldBe(2);
        (await EventsIn(counterId)).Count.ShouldBe(2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task ANegativeClientVersionIsAConflictAndDecidesNothing(long clientVersion)
    {
        await handler.Handle(counterId, new CounterCommand.Open("clicks"), Decide, ct);
        statesDecidedOn.Clear();

        await Should.ThrowAsync<ConcurrencyException>(async () =>
            await handler.Handle(counterId, clientVersion, new CounterCommand.Increment(10), Decide, ct));

        statesDecidedOn.ShouldBeEmpty();
        (await handler.Get(counterId, ct)).Total.ShouldBe(0);
    }

    [Fact]
    public async Task StartingAStreamThatSomebodyElseStartedFirstIsRetriedOnTheirStream()
    {
        competingWriter.CompeteBeforeTheNextAppends(1, new CounterEvent.Opened("views"));

        await handler.Handle(counterId, new CounterCommand.Open("clicks"), Decide, ct);

        (await handler.Get(counterId, ct)).Name.ShouldBe("views");
        (await EventsIn(counterId)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task ReadingAnEntityReturnsItsStateAfterAllEvents()
    {
        await handler.Handle(counterId, new CounterCommand.Open("clicks"), Decide, ct);
        await handler.Handle(counterId, new CounterCommand.Increment(1), Decide, ct);
        await handler.Handle(counterId, new CounterCommand.Increment(2), Decide, ct);

        (await handler.Get(counterId, ct)).ShouldBe(new Counter("clicks", 3));
    }

    [Fact]
    public async Task ReadingAnUnknownEntityReturnsItsInitialState() =>
        (await handler.Get(Guid.CreateVersion7(), ct)).ShouldBe(Counter.Initial());

    public override async ValueTask DisposeAsync()
    {
        await store.DisposeAsync();
        await base.DisposeAsync();
    }

    private CounterEvent[] Decide(CounterCommand command, Counter state)
    {
        statesDecidedOn.Add(state);

        return command switch
        {
            CounterCommand.Open open => state.Name != null ? [] : [new CounterEvent.Opened(open.Name)],
            CounterCommand.Increment increment =>
                increment.By == 0 ? [] : [new CounterEvent.Incremented(increment.By)],
            _ => throw new ArgumentOutOfRangeException(nameof(command))
        };
    }

    private async Task<IReadOnlyList<object>> EventsIn(Guid id)
    {
        await using var session = store.QuerySession();

        var events = await session.Events.FetchStreamAsync(MapToStreamId(id), token: ct);

        return events.Select(@event => @event.Data).ToList();
    }

    private static string MapToStreamId(Guid id) => $"Counter-{id}";

    public abstract record CounterCommand
    {
        public record Open(string Name): CounterCommand;

        public record Increment(int By): CounterCommand;
    }

    public abstract record CounterEvent
    {
        public record Opened(string Name): CounterEvent;

        public record Incremented(int By): CounterEvent;
    }

    public record Counter(string? Name, int Total)
    {
        public static Counter Initial() => new(null, 0);

        public static Counter Evolve(Counter state, CounterEvent @event) =>
            @event switch
            {
                CounterEvent.Opened opened => state with { Name = opened.Name },
                CounterEvent.Incremented incremented => state with { Total = state.Total + incremented.By },
                _ => state
            };
    }

    private class CompetingWriter: DocumentSessionListenerBase
    {
        private int competingAppends;
        private bool competing;
        private CounterEvent competingEvent = new CounterEvent.Incremented(1);

        public void CompeteBeforeTheNextAppends(int count, CounterEvent? @event = null)
        {
            competingAppends = count;
            competingEvent = @event ?? new CounterEvent.Incremented(1);
        }

        public override async Task BeforeSaveChangesAsync(IDocumentSession session, CancellationToken token)
        {
            var streams = session.PendingChanges.Streams();

            if (competingAppends == 0 || competing || streams.Count == 0)
                return;

            competingAppends--;
            competing = true;

            try
            {
                await using var competitor = session.DocumentStore.LightweightSession();
                competitor.Events.Append(streams[0].Key!, competingEvent);
                await competitor.SaveChangesAsync(token);
            }
            finally
            {
                competing = false;
            }
        }
    }
}
