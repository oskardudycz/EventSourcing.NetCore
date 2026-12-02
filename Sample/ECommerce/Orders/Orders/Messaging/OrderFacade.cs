namespace Orders.Messaging;

public static class OrderFacade
{
    public static string MapToStreamId(OrderId orderId) => $"Order-{orderId.Tail}";
}
