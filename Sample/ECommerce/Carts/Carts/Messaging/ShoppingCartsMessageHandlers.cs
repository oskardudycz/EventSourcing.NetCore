using Bielu.AspNetCore.AsyncApi.Attributes;

namespace Carts.Messaging;

[AsyncApi("shopping_carts")]
public class ShoppingCartsMessageHandlers
{
    [Channel("shopping_carts-external")]
    [SendOperation(typeof(ShoppingCartCheckedOut), OperationId = "shopping_carts-external_send_onCheckedOut",
        Description = "Tells other modules that the customer checked out a shopping cart.")]
    [Message(typeof(ShoppingCartCheckedOut), Title = nameof(ShoppingCartCheckedOut),
        Description =
            "The customer checked out the shopping cart. It carries the customer, the products, their prices and the total.")]
    public void OnCheckedOut(ShoppingCartCheckedOut @event) => throw new NotImplementedException();
}
