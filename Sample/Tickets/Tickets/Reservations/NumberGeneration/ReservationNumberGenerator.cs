namespace Tickets.Reservations.NumberGeneration;

public interface IReservationNumberGenerator
{
    public string Next();
}

internal class ReservationNumberGenerator: IReservationNumberGenerator
{
    public string Next() => Guid.CreateVersion7().ToString();
}
