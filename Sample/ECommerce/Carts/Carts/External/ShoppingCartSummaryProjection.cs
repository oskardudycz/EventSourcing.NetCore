using Carts.Products;
using Marten.Events.Aggregation;
using static Carts.Messaging.ShoppingCartEvent;

namespace Carts.External;

public class ShoppingCartSummaryProjection: SingleStreamProjection<ShoppingCartSummary, string>
{
    public ShoppingCartSummary Create(ProductItemAddedToShoppingCart @event) =>
        SummaryWith(@event.ShoppingCartId, @event.CustomerId, ProductItems.Empty().Add(@event.ProductItem));

    public ShoppingCartSummary Apply(ProductItemAddedToShoppingCart @event, ShoppingCartSummary current) =>
        SummaryWith(current, ProductItemsOf(current).Add(@event.ProductItem));

    public ShoppingCartSummary Apply(ProductItemRemovedFromShoppingCart @event, ShoppingCartSummary current) =>
        SummaryWith(current, ProductItemsOf(current).Remove(@event.ProductItem));

    public ShoppingCartSummary Apply(ProductItemPriceChanged @event, ShoppingCartSummary current) =>
        SummaryWith(current, ProductItemsOf(current).ChangeUnitPrice(@event.ProductId, @event.NewUnitPrice));

    private static ShoppingCartSummary SummaryWith(ShoppingCartSummary current, ProductItems productItems) =>
        SummaryWith(current.ShoppingCartId, current.CustomerId, productItems);

    private static ShoppingCartSummary SummaryWith(string shoppingCartId, Guid customerId, ProductItems productItems) =>
        new(shoppingCartId, customerId, productItems.Items.ToArray(), productItems.TotalPrice());

    private static ProductItems ProductItemsOf(ShoppingCartSummary summary) =>
        new(summary.ProductItems.ToList());
}
