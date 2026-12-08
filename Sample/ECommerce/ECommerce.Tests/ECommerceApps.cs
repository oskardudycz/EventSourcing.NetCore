using Ogooreck.API;
using Xunit;
using static Ogooreck.API.ApiSpecification;

namespace ECommerce.Tests;

public sealed class ECommerceApps: IAsyncLifetime
{
    private readonly TestPostgres postgres = new();
    private readonly TestKafka kafka = new();

    public CartsApi Carts { get; } = new();
    public PaymentsApi Payments { get; } = new();
    public ShipmentsApi Shipments { get; } = new();
    public OrdersApi Orders { get; } = new();

    public async ValueTask InitializeAsync()
    {
        await postgres.InitializeAsync();
        await kafka.InitializeAsync();
        await Start(Carts);
        await Start(Payments);
        await Start(Shipments);
        await Start(Orders);
    }

    public async ValueTask DisposeAsync()
    {
        await Orders.DisposeAsync();
        await Shipments.DisposeAsync();
        await Payments.DisposeAsync();
        await Carts.DisposeAsync();
        await kafka.DisposeAsync();
        await postgres.DisposeAsync();
    }

    private static Task Start<TProgram>(ApiSpecification<TProgram> app) where TProgram : class =>
        app.Given().When(Action(_ => Task.CompletedTask)).Then([], TestContext.Current.CancellationToken);
}
