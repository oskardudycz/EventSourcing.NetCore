using System.Text.Json;
using Shouldly;
using Tickets.Reservations;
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
                    Body(new { SeatId = seatId, Status = ReservationStatus.Tentative, Version = 1 }),
                    Satisfying(async response =>
                    {
                        using var body = JsonDocument.Parse(
                            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
                        body.RootElement.GetProperty("id").GetGuid().ShouldBe(reservationId);
                        body.RootElement.GetProperty("number").GetString().ShouldNotBeNullOrEmpty();
                    }))
            ], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ListingReservationsForASeat_ReturnsOnlyItsReservation() =>
        api.Given(ReserveSeat(otherSeatId), ReserveSeat(seatId, id => reservationId = id))
            .When(GetReservations(seatId))
            .Then([
                ExpectResponse(OK,
                    Body(new
                    {
                        Items = new[] { new { SeatId = seatId, Status = ReservationStatus.Tentative } },
                        TotalItemCount = 1,
                        HasNextPage = false
                    }),
                    Satisfying(async response =>
                    {
                        using var body = JsonDocument.Parse(
                            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
                        var reservation = body.RootElement.GetProperty("items")[0];
                        reservation.GetProperty("id").GetGuid().ShouldBe(reservationId);
                        reservation.GetProperty("number").GetString().ShouldNotBeNullOrEmpty();
                    }))
            ], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ListingReservationsForAChangedSeat_ReturnsTheMovedReservation() =>
        api.Given(ReserveSeat(otherSeatId, id => reservationId = id), ChangeSeat(seatId))
            .When(GetReservations(seatId))
            .Then([
                ExpectResponse(OK,
                    Body(new
                    {
                        Items = new[] { new { SeatId = seatId, Status = ReservationStatus.Tentative } },
                        TotalItemCount = 1,
                        HasNextPage = false
                    }),
                    Satisfying(async response =>
                    {
                        using var body = JsonDocument.Parse(
                            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
                        body.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid().ShouldBe(reservationId);
                    }))
            ], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingReservationHistory_ShowsItsCreation() =>
        api.Given(ReserveSeat(seatId, id => reservationId = id))
            .When(GetReservationHistory())
            .Then([
                ExpectResponse(OK,
                    Body(new { TotalItemCount = 1, HasNextPage = false }),
                    Satisfying(async response =>
                    {
                        using var body = JsonDocument.Parse(
                            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
                        var history = body.RootElement.GetProperty("items");
                        history.GetArrayLength().ShouldBe(1);
                        history[0].GetProperty("reservationId").GetGuid().ShouldBe(reservationId);
                        history[0].GetProperty("description").GetString()
                            .ShouldStartWith("Created tentative reservation with number");
                    }))
            ], TestContext.Current.CancellationToken);
}
