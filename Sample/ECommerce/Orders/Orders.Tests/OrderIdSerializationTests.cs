using System.Globalization;
using System.Text.Json;
using Core.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Orders.CustomerOrders;
using Orders.Messaging;
using Shouldly;
using static Orders.Messaging.OrderEvent;

namespace Orders.Tests;

public class OrderIdSerializationTests
{
    private readonly string cartId = $"urn:ecommerce:cart:{Guid.NewGuid()}";
    private readonly OrderId orderId;
    private readonly Guid customerId = Guid.NewGuid();
    private readonly DateTimeOffset now = DateTimeOffset.Parse("2026-09-16T10:00:00Z", CultureInfo.InvariantCulture);
    private readonly OrderPlaced @event;

    public OrderIdSerializationTests()
    {
        orderId = OrderId.DerivedFrom(cartId);
        @event = new OrderPlaced(orderId, cartId, customerId, [new PricedProductItem(Guid.NewGuid(), 2, 10)], 20, now);
    }

    [Fact]
    public void ATypedIdIsStoredAsABareUrnString()
    {
        var json = JsonSerializer.Serialize(@event, MessageSerializer.JsonOptions);

        json.ShouldContain($"\"orderId\":\"{orderId.Value}\"");
        json.ShouldNotContain("\"value\"");
    }

    [Fact]
    public void AStoredEventRoundTripsThroughTheEventStore()
    {
        using var services = new ServiceCollection().AddOrdersMessaging().BuildServiceProvider();
        var serializer = new MessageSerializer(new MessageTypeMapper(services.GetServices<MessageMapping>()));

        var read = (OrderPlaced)serializer.Read(serializer.TypeNameOf(typeof(OrderPlaced)), serializer.Write(@event));

        read.ShouldBeEquivalentTo(@event);
        read.OrderId.ShouldBe(orderId);
    }

    [Fact]
    public void AnIdOfTheWrongTypeIsRejectedWhileReading()
    {
        var json = JsonSerializer.Serialize(@event, MessageSerializer.JsonOptions)
            .Replace(orderId.Value, $"urn:ecommerce:payment:{orderId.Tail}");

        Should.Throw<ArgumentException>(() => JsonSerializer.Deserialize<OrderPlaced>(json, MessageSerializer.JsonOptions));
    }

    [Fact]
    public void AnIdCarryingAnotherEntitysTypeIsRejected() =>
        Should.Throw<ArgumentException>(() => new OrderId($"urn:ecommerce:payment:{Guid.NewGuid()}"))
            .Message.ShouldContain("order");

    [Fact]
    public void TheStreamNameUsesTheTailNotTheWholeUrn()
    {
        OrderFacade.MapToStreamId(orderId).ShouldBe($"Order-{orderId.Tail}");
        OrderFacade.MapToStreamId(orderId).ShouldNotContain("urn:");
    }
}
