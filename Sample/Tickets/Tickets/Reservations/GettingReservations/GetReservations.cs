using Core.Queries;
using Marten;
using Marten.Pagination;

namespace Tickets.Reservations.GettingReservations;

public record GetReservations(
    Guid? SeatId,
    int PageNumber,
    int PageSize
)
{
    public static GetReservations Create(Guid? seatId = null, int pageNumber = 1, int pageSize = 20)
    {
        if (pageNumber <= 0)
            throw new ArgumentOutOfRangeException(nameof(pageNumber));

        if (pageSize is <= 0 or > 100)
            throw new ArgumentOutOfRangeException(nameof(pageSize));

        return new GetReservations(seatId, pageNumber, pageSize);
    }
}

internal class HandleGetReservations(IDocumentSession querySession):
    IQueryHandler<GetReservations, IPagedList<ReservationShortInfo>>
{
    public Task<IPagedList<ReservationShortInfo>> Handle(
        GetReservations query,
        CancellationToken cancellationToken
    )
    {
        var (seatId, pageNumber, pageSize) = query;

        var reservations = seatId.HasValue
            ? querySession.Query<ReservationShortInfo>().Where(r => r.SeatId == seatId.Value)
            : querySession.Query<ReservationShortInfo>();

        return reservations.ToPagedListAsync(pageNumber, pageSize, cancellationToken);
    }
}
