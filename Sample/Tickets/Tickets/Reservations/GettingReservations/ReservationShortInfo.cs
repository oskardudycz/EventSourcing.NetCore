using Marten.Events.Aggregation;
using Tickets.Reservations.CancellingReservation;
using Tickets.Reservations.ChangingReservationSeat;
using Tickets.Reservations.ConfirmingReservation;
using Tickets.Reservations.CreatingTentativeReservation;

namespace Tickets.Reservations.GettingReservations;

public class ReservationShortInfo
{
    public Guid Id { get; set; }

    public Guid SeatId { get; set; }

    public string Number { get; set; } = null!;

    public ReservationStatus Status { get; set; }

    public void Apply(TentativeReservationCreated @event)
    {
        Id = @event.ReservationId;
        SeatId = @event.SeatId;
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
}

public class ReservationShortInfoProjection: SingleStreamProjection<ReservationShortInfo, Guid>
{
    public ReservationShortInfoProjection()
    {



        DeleteEvent<ReservationCancelled>();
    }
}
