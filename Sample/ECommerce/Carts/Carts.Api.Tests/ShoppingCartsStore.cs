using Carts.CurrentCart;
using JasperFx.Events;
using Marten;

namespace Carts.Api.Tests;

public sealed class ShoppingCartsStore(TestPostgres postgres): IDisposable
{
    public IDocumentStore Store { get; } = DocumentStore.For(options =>
    {
        options.Connection(postgres.ConnectionString);
        options.DatabaseSchemaName = "carts_components";
        options.Events.StreamIdentity = StreamIdentity.AsString;
        options.Schema.For<CustomerShoppingCart>().Identity(cart => cart.ShoppingCartId);
    });

    public void Dispose() => Store.Dispose();
}
