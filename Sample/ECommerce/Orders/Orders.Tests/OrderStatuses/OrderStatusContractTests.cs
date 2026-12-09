using System.Globalization;
using System.Text.Json;
using Core.Messaging;
using Orders.CustomerOrders;
using Orders.Messaging;
using Orders.OrderStatuses;

namespace Orders.Tests.OrderStatuses;

public class OrderStatusContractTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.Parse("2026-01-01T12:00:00Z", CultureInfo.InvariantCulture);

    [Fact]
    public Task TheOrderStatusResponseBodyKeepsItsFormat() =>
        Verify(Serialized(PlacedOrder().Sent("DHL", "TRACK-1")));

    [Fact]
    public Task TheOrderStatusResponseBodyKeepsItsFormatWithOnlyTheRequiredData() =>
        Verify(Serialized(PlacedOrder()));

    private static OrderStatusDocument PlacedOrder() =>
        OrderStatusDocument.Placed(
            OrderFacade.MapToStreamId(OrderId.Of(Uuid(2))),
            OrderId.Of(Uuid(2)).Value,
            Uuid(1),
            [new PricedProductItem(Uuid(5), 2, 64.995)],
            129.99,
            At,
            $"urn:ecommerce:payment:{Uuid(3)}");

    private static string Serialized(OrderStatusDocument status) =>
        JsonSerializer.Serialize(status.ToResponse(), MessageSerializer.JsonOptions);

    private static Guid Uuid(int number) => new($"00000000-0000-0000-0000-{number:D12}");
}
