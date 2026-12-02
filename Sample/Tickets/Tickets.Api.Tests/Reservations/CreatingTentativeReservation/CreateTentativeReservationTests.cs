using Shouldly;
using Tickets.Reservations;
using Tickets.Reservations.GettingReservationById;
using Tickets.Reservations.GettingReservationHistory;
using Tickets.Reservations.GettingReservations;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
using static Tickets.Api.Tests.Reservations.ReservationRequests;

namespace Tickets.Api.Tests.Reservations.CreatingTentativeReservation;

public class CreateTentativeReservationTests(TicketsApi api)
{
    private readonly Guid seatId = Guid.CreateVersion7();
    private readonly Guid otherSeatId = Guid.CreateVersion7();
    private Guid reservationId;

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReservingASeat_ReturnsTheReservationLocation() =>
        api.Given()
            .When(ReserveSeat(seatId))
            .Then([
                ExpectResponse(Created,
                    Location(location => location.StartsWith("/api/Reservations/", StringComparison.Ordinal)),
                    ETag(WeakETag(1)))
            ], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingAReservation_ShowsItsSeatAndNumber() =>
        api.Given(ReserveSeat(seatId, id => reservationId = id))
            .When(GetReservation())
            .Then([
                ExpectResponse(OK,
                    Body(_ => new { Id = reservationId, SeatId = seatId, Status = ReservationStatus.Tentative, Version = 1 }),
                    Body<ReservationDetails>(reservation => reservation.Number.ShouldNotBeNullOrEmpty()))
            ], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ListingReservationsForASeat_ReturnsOnlyItsReservation() =>
        api.Given(ReserveSeat(otherSeatId), ReserveSeat(seatId, id => reservationId = id))
            .When(GetReservations(seatId))
            .Then([
                ExpectResponse(OK,
                    Body(_ => new
                    {
                        Items = new[] { new { Id = reservationId, SeatId = seatId, Status = ReservationStatus.Tentative } },
                        TotalItemCount = 1,
                        HasNextPage = false
                    }),
                    Body<Page<ReservationShortInfo>>(reservations =>
                        reservations.Items[0].Number.ShouldNotBeNullOrEmpty()))
            ], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ListingReservationsForAChangedSeat_ReturnsTheMovedReservation() =>
        api.Given(ReserveSeat(otherSeatId, id => reservationId = id), ChangeSeat(seatId))
            .When(GetReservations(seatId))
            .Then([
                ExpectResponse(OK,
                    Body(_ => new
                    {
                        Items = new[] { new { Id = reservationId, SeatId = seatId, Status = ReservationStatus.Tentative } },
                        TotalItemCount = 1,
                        HasNextPage = false
                    }))
            ], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingReservationHistory_ShowsItsCreation() =>
        api.Given(ReserveSeat(seatId, id => reservationId = id))
            .When(GetReservationHistory())
            .Then([
                ExpectResponse(OK,
                    Body(_ => new
                    {
                        Items = new[] { new { ReservationId = reservationId } },
                        TotalItemCount = 1,
                        HasNextPage = false
                    }),
                    Body<Page<ReservationHistory>>(history =>
                        history.Items[0].Description.ShouldStartWith("Created tentative reservation with number")))
            ], TestContext.Current.CancellationToken);

    private record Page<T>(T[] Items);
}
