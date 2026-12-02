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
        Request((client, ctx) => client.GetAsync(
            $"/api/Reservations/{ctx.CreatedId<Guid>()}", ctx.CancellationToken));

    public static TestStep ChangeSeat(Guid seatId) =>
        Request((client, ctx) => client.PostAsJsonAsync($"/api/Reservations/{ctx.CreatedId<Guid>()}/seat",
            new ChangeSeatRequest { SeatId = seatId }, ctx.CancellationToken));

    public static TestStep GetReservations(Guid seatId) =>
        Request((client, ctx) => client.GetAsync($"/api/Reservations/?seatId={seatId}", ctx.CancellationToken));

    public static TestStep GetReservationHistory() =>
        Request((client, ctx) => client.GetAsync(
            $"/api/Reservations/{ctx.CreatedId<Guid>()}/history", ctx.CancellationToken));
}
