using System.Text.Json.Serialization;
using Core.Testing.Fixtures;
using JasperFx;
using JasperFx.Events.Projections;
using Marten.Events.Projections;
using Marten.Integration.Tests.TestsInfrastructure;
using Marten.Schema;
using Shouldly;
using Weasel.Core;
using Xunit;

namespace Marten.Integration.Tests.CompositeIds;

public class StronglyTypedValue<T>(T value): IEquatable<StronglyTypedValue<T>>
    where T : IComparable<T>
{
    public T Value { get; } = value;

    public bool Equals(StronglyTypedValue<T>? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return EqualityComparer<T>.Default.Equals(Value, other.Value);
    }

    public override bool Equals(object? obj)
    {
        if (obj is null)
        {
            return false;
        }

        if (ReferenceEquals(this, obj))
        {
            return true;
        }

        if (obj.GetType() != GetType())
        {
            return false;
        }

        return Equals((StronglyTypedValue<T>)obj);
    }

    public override int GetHashCode() =>
        EqualityComparer<T>.Default.GetHashCode(Value);

    public static bool operator ==(StronglyTypedValue<T>? left, StronglyTypedValue<T>? right) =>
        Equals(left, right);

    public static bool operator !=(StronglyTypedValue<T>? left, StronglyTypedValue<T>? right) =>
        !Equals(left, right);
}

public class ReservationId(Guid value): StronglyTypedValue<Guid>(value);

public class CustomerId(Guid value): StronglyTypedValue<Guid>(value);

public class SeatId(Guid value): StronglyTypedValue<Guid>(value);

public class ReservationNumber: StronglyTypedValue<string>
{
    public ReservationNumber(string value) : base(value)
    {
        if (string.IsNullOrEmpty(value) || value.StartsWith("RES/") || value.Length <= 4)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }
    }
}

public record TentativeReservationCreated(
    ReservationId ReservationId,
    SeatId SeatId,
    CustomerId CustomerId,
    ReservationNumber Number
);

public record ReservationSeatChanged(
    ReservationId ReservationId,
    SeatId SeatId
);

public record ReservationConfirmed(
    ReservationId ReservationId
);

public record ReservationCancelled(
    ReservationId ReservationId
);

public abstract class Aggregate<TKey, T>
    where TKey : StronglyTypedValue<T>
    where T : IComparable<T>
{
    public TKey Id { get; set; } = null!;

    [Identity]
    public T AggregateId
    {
        get => Id.Value;
        set { }
    }

    [JsonInclude]
    public int Version { get; protected set; }

    [JsonIgnore] private readonly Queue<object> uncommittedEvents = new();

    public object[] DequeueUncommittedEvents()
    {
        var dequeuedEvents = uncommittedEvents.ToArray();

        uncommittedEvents.Clear();

        return dequeuedEvents;
    }

    protected void Enqueue(object @event)
    {
        uncommittedEvents.Enqueue(@event);
    }
}

public enum ReservationStatus
{
    Tentative,
    Confirmed,
    Cancelled
}

public class Reservation: Aggregate<ReservationId, Guid>
{
    [JsonInclude]
    public CustomerId CustomerId { get; private set; } = null!;

    [JsonInclude]
    public SeatId SeatId { get; private set; } = null!;

    [JsonInclude]
    public ReservationNumber Number { get; private set; } = null!;

    [JsonInclude]
    public ReservationStatus Status { get; private set; }


    public static Reservation CreateTentative(
        SeatId seatId,
        CustomerId customerId) =>
        new(
            new ReservationId(Guid.CreateVersion7()),
            seatId,
            customerId,
            new ReservationNumber(Guid.CreateVersion7().ToString())
        );

    [JsonConstructor]
    private Reservation() { }

    private Reservation(
        ReservationId id,
        SeatId seatId,
        CustomerId customerId,
        ReservationNumber reservationNumber
    )
    {
        var @event = new TentativeReservationCreated(
            id,
            seatId,
            customerId,
            reservationNumber
        );

        Enqueue(@event);
        Apply(@event);
    }


    public void ChangeSeat(SeatId newSeatId)
    {
        if (Status != ReservationStatus.Tentative)
        {
            throw new InvalidOperationException(
                $"Changing seat for the reservation in '{Status}' status is not allowed.");
        }

        var @event = new ReservationSeatChanged(Id, newSeatId);

        Enqueue(@event);
        Apply(@event);
    }

    public void Confirm()
    {
        if (Status != ReservationStatus.Tentative)
        {
            throw new InvalidOperationException(
                $"Only tentative reservation can be confirmed (current status: {Status}.");
        }

        var @event = new ReservationConfirmed(Id);

        Enqueue(@event);
        Apply(@event);
    }

    public void Cancel()
    {
        if (Status != ReservationStatus.Tentative)
        {
            throw new InvalidOperationException(
                $"Only tentative reservation can be cancelled (current status: {Status}).");
        }

        var @event = new ReservationCancelled(Id);

        Enqueue(@event);
        Apply(@event);
    }

    public void Apply(TentativeReservationCreated @event)
    {
        Id = @event.ReservationId;
        SeatId = @event.SeatId;
        CustomerId = @event.CustomerId;
        Number = @event.Number;
        Status = ReservationStatus.Tentative;
    }

    public void Apply(ReservationSeatChanged @event)
    {
        SeatId = @event.SeatId;
    }

    public void Apply(ReservationConfirmed @event)
    {
        Status = ReservationStatus.Confirmed;
    }

    public void Apply(ReservationCancelled @event)
    {
        Status = ReservationStatus.Cancelled;
    }
}

public class CompositeIdsTests(PostgresContainerFixture postgres): MartenTest(postgres.ConnectionString)
{
    private const string FirstTenant = "Tenant1";
    private const string SecondTenant = "Tenant2";

    protected override IDocumentSession CreateSession(Action<StoreOptions>? setStoreOptions = null)
    {
        var store = DocumentStore.For(options =>
        {
            options.Connection(ConnectionString);
            options.AutoCreateSchemaObjects = AutoCreate.All;
            options.DatabaseSchemaName = SchemaName;
            options.Events.DatabaseSchemaName = SchemaName;
            options.UseSystemTextJsonForSerialization();

            options.Projections.Snapshot<Reservation>(SnapshotLifecycle.Inline);
        });

        return store.LightweightSession();
    }

    [Fact]
    public async Task GivenAggregateWithCompositeId_WhenAppendedEvent_LiveAndInlineAggregationWorks()
    {
        var seatId = new SeatId(Guid.CreateVersion7());
        var customerId = new CustomerId(Guid.CreateVersion7());

        var reservation = Reservation.CreateTentative(seatId, customerId);
        var @event = reservation.DequeueUncommittedEvents().Single();

        //1. Create events
        EventStore.Append(reservation.AggregateId, @event);

        await Session.SaveChangesAsync(TestContext.Current.CancellationToken);

        //2. Get live aggregation
        var issuesListFromLiveAggregation = await EventStore.AggregateStreamAsync<Reservation>(reservation.AggregateId, token: TestContext.Current.CancellationToken);

        //3. Get inline aggregation
        var issuesListFromInlineAggregation = await Session.LoadAsync<Reservation>(reservation.AggregateId, TestContext.Current.CancellationToken);

        //4. Get inline aggregation through linq
        var reservationId = reservation.Id;

        var issuesListFromInlineAggregationFromLinq =
            await Session.Query<Reservation>().SingleOrDefaultAsync(r => r.Id.Value == reservationId.Value, token: TestContext.Current.CancellationToken);
        var issuesListFromInlineAggregationFromLinqWithAggregateId = await Session.Query<Reservation>()
            .SingleOrDefaultAsync(r => r.AggregateId == reservationId.Value, token: TestContext.Current.CancellationToken);

        issuesListFromLiveAggregation.ShouldNotBeNull();
        issuesListFromInlineAggregation.ShouldNotBeNull();
        issuesListFromInlineAggregationFromLinq.ShouldNotBeNull();
        issuesListFromInlineAggregationFromLinqWithAggregateId.ShouldNotBeNull();

        issuesListFromLiveAggregation!.AggregateId.ShouldBe(reservationId.Value);
        issuesListFromLiveAggregation.AggregateId.ShouldBe(reservationId.Value);
        issuesListFromInlineAggregationFromLinq!.AggregateId.ShouldBe(reservationId.Value);
        issuesListFromInlineAggregationFromLinqWithAggregateId!.AggregateId.ShouldBe(reservationId.Value);
    }
}
