namespace Orders.Api.Tests.CustomerOrders;

public record ShoppingCartId(string Value)
{
    public string Tail => Value.Split(':', 4)[3];

    public static ShoppingCartId Of(Guid customerId, int cartNumber) =>
        new($"urn:ecommerce:cart:{customerId}-{cartNumber}");

    public override string ToString() => Value;
}
