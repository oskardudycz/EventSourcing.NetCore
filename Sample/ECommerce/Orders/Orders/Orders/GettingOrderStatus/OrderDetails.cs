using System.Text.Json.Serialization;
using JasperFx.Events;
using Marten.Events.Aggregation;
using Orders.Products;

using static Orders.Orders.OrderEvent;

namespace Orders.Orders.GettingOrderStatus;

public class OrderDetails
{
    [JsonInclude]
    public Guid Id { get; private set; }
    [JsonInclude]
    public Guid ClientId { get; private set; }

    [JsonInclude]
    public IReadOnlyList<PricedProductItem> ProductItems { get; private set; } = null!;

    [JsonInclude]
    public decimal TotalPrice { get; private set; } = 0;

    [JsonInclude]
    public OrderStatus Status { get; private set; }

    [JsonInclude]
    public Guid? PaymentId { get; private set; }

    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public List<EventsWrapper> Events { get; } = [];

    [JsonInclude]
    public DateTimeOffset InitiatedAt { get; private set; }

    [JsonInclude]
    public DateTimeOffset TimeoutAfter { get; private set; }

    public void Apply(IEvent<OrderInitiated> envelope)
    {
        var @event = envelope.Data;

        Id = @event.OrderId;
        ClientId = @event.ClientId;
        ProductItems = @event.ProductItems;
        TotalPrice = @event.TotalPrice;
        Status = OrderStatus.Opened;
        InitiatedAt = @event.InitiatedAt;
        TimeoutAfter = @event.TimeoutAfter;

        Events.Add(EventsWrapper.From(envelope));
    }

    public void Apply(IEvent<OrderPaymentRecorded> envelope)
    {
        PaymentId = envelope.Data.PaymentId;
        Status = OrderStatus.Paid;

        Events.Add(EventsWrapper.From(envelope));
    }

    public void Apply(IEvent<OrderCompleted> envelope)
    {
        Status = OrderStatus.Completed;

        Events.Add(EventsWrapper.From(envelope));
    }

    public void Apply(IEvent<OrderCancelled> envelope)
    {
        Status = OrderStatus.Cancelled;

        Events.Add(EventsWrapper.From(envelope));
    }
}

public record EventsWrapper(int Version, string Type, object Event, DateTimeOffset Timestamp)
{
    public static EventsWrapper From(IEvent @event) =>
        new((int)@event.Version, @event.EventTypeName, @event.Data, @event.Timestamp);
}

public class OrderDetailsProjection: SingleStreamProjection<OrderDetails, Guid>
{
    public void Apply(IEvent<OrderInitiated> envelope, OrderDetails details) =>
        details.Apply(envelope);

    public void Apply(IEvent<OrderPaymentRecorded> envelope, OrderDetails details) =>
        details.Apply(envelope);

    public void Apply(IEvent<OrderCompleted> envelope, OrderDetails details) =>
        details.Apply(envelope);

    public void Apply(IEvent<OrderCancelled> envelope, OrderDetails details) =>
        details.Apply(envelope);
}
