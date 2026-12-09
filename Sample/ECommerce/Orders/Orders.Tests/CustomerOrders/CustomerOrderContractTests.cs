using System.Globalization;
using System.Text.Json;
using Core.Messaging;
using Orders.CustomerOrders;
using Orders.Messaging;

namespace Orders.Tests.CustomerOrders;

public class CustomerOrderContractTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.Parse("2026-01-01T12:00:00Z", CultureInfo.InvariantCulture);

    [Fact]
    public Task TheCustomerOrderResponseBodyKeepsItsFormat() =>
        Verify(JsonSerializer.Serialize(
            new CustomerOrderDocument(
                OrderFacade.MapToStreamId(OrderId.Of(Uuid(2))),
                OrderId.Of(Uuid(2)).Value,
                Uuid(1),
                At,
                129.99,
                Progress.AwaitingPayment,
                false,
                0).ToResponse(),
            MessageSerializer.JsonOptions));

    private static Guid Uuid(int number) => new($"00000000-0000-0000-0000-{number:D12}");
}
