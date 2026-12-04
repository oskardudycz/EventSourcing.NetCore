using Carts.Messaging;
using Core.Testing.Fixtures;
using Marten;
using Marten.Events;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Carts.Api.Tests;

public class ShoppingCartsHost(KafkaContainerFixture kafka): IDisposable
{
    private readonly ShoppingCartsApplicationFactory factory = new(kafka.BootstrapServers);

    public IDocumentStore Store => Service<IDocumentStore>();

    public T Service<T>() where T : notnull => factory.Services.GetRequiredService<T>();

    public async Task Append(string shoppingCartId, ShoppingCartEvent @event, CancellationToken ct)
    {
        await using var session = Store.LightweightSession();

        session.Events.Append(ShoppingCartFacade.MapToStreamId(shoppingCartId), @event);
        await session.SaveChangesAsync(ct);

        await Store.WaitForNonStaleProjectionDataAsync(TimeSpan.FromSeconds(10));
    }

    public async Task<T?> Load<T>(string id, CancellationToken ct) where T : notnull
    {
        await using var session = Store.QuerySession();

        return await session.LoadAsync<T>(id, ct);
    }

    public void Dispose() => factory.Dispose();
}

[CollectionDefinition(Name)]
public class ShoppingCartsHostCollection: ICollectionFixture<ShoppingCartsHost>
{
    public const string Name = "ShoppingCartsHost";
}
