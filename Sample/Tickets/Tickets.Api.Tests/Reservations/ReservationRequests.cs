using System.Net.Http.Json;
using Ogooreck.API;
using Tickets.Api.Requests;
using static Ogooreck.API.ApiSpecification;

namespace Tickets.Api.Tests.Reservations;

public static class ReservationRequests
{
    public static TestStep ReserveSeat(Guid seatId, Action<Guid>? created = null) =>
        Request(async (client, ctx) =>
        {
            var response = await client.PostAsJsonAsync("/api/Reservations/",
                new CreateTentativeReservationRequest { SeatId = seatId }, ctx.CancellationToken);
            if (response.IsSuccessStatusCode)
                created?.Invoke(response.GetCreatedId<Guid>());

            return response;
        });

    public static TestStep GetReservation() =>
        Get(ctx => $"/api/Reservations/{ctx.CreatedId<Guid>()}");

    public static TestStep ChangeSeat(Guid seatId) =>
        Post(ctx => $"/api/Reservations/{ctx.CreatedId<Guid>()}/seat", new ChangeSeatRequest { SeatId = seatId });

    public static TestStep GetReservations(Guid seatId) =>
        Get("/api/Reservations/", new() { Query = new { seatId } });

    public static TestStep GetReservationHistory() =>
        Get(ctx => $"/api/Reservations/{ctx.CreatedId<Guid>()}/history");
}
