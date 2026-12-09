using System.Collections.Concurrent;
using Core.Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shipments.Messaging;
using Shouldly;
using static Shipments.Sandbox.SandboxWarehouse.Fault;
using SandboxWarehouse = Shipments.Sandbox.SandboxWarehouse;

namespace Shipments.Tests.Sandbox;

public class SandboxWarehouseTests: IAsyncDisposable
{
    private readonly ConcurrentQueue<(object Command, string? CustomerId)> published = new();
    private readonly ServiceProvider messaging;
    private readonly SandboxWarehouse warehouse;
    private readonly string customer = Guid.NewGuid().ToString();
    private readonly string otherCustomer = Guid.NewGuid().ToString();
    private readonly ShipmentId shipmentId = Shipment();
    private readonly ShipmentId otherShipmentId = Shipment();
    private readonly ProductItem shoes = new(Guid.NewGuid(), 2);
    private readonly ProductItem shirt = new(Guid.NewGuid(), 1);
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    public SandboxWarehouseTests()
    {
        messaging = new ServiceCollection()
            .AddShipmentsMessaging()
            .AddMessageHandler<ConfirmPackageSent>(Catch)
            .AddMessageHandler<RejectFulfillment>(Catch)
            .AddMessageHandler<DeliverPackage>(Catch)
            .AddMessageBus(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Messaging:Bus"] = "in-memory" })
                .Build())
            .BuildServiceProvider();
        warehouse = new SandboxWarehouse(messaging.GetRequiredService<IMessageBus>(), TimeProvider.System, []);
    }

    [Fact]
    public async Task AnUnreachableShipment_FailsItsRequests()
    {
        warehouse.SwitchOn(shipmentId, Unreachable);

        await Should.ThrowAsync<InvalidOperationException>(() => warehouse.Request(shipmentId, [shoes], ct));
        await warehouse.Request(otherShipmentId, [shoes], ct);

        warehouse.Find(shipmentId).ShouldBeNull();
        warehouse.Find(otherShipmentId).ShouldNotBeNull();
    }

    [Fact]
    public void AFailingStockCheck_FailsThatShipmentsReservation()
    {
        warehouse.SwitchOn(shipmentId, StockCheckFails);

        Should.Throw<InvalidOperationException>(() => warehouse.IsInStock(shipmentId, shoes));
        warehouse.IsInStock(otherShipmentId, shoes).ShouldBeTrue();
    }

    [Fact]
    public void AFailingStockCheckForACustomer_FailsOnlyTheReservationsMadeForThatCustomer()
    {
        warehouse.SwitchOnForCustomer(customer, StockCheckFails);

        using (MessageContext.ForCustomer(customer))
            Should.Throw<InvalidOperationException>(() => warehouse.IsInStock(shipmentId, shoes));
        using (MessageContext.ForCustomer(otherCustomer))
            warehouse.IsInStock(otherShipmentId, shoes).ShouldBeTrue();
        warehouse.IsInStock(otherShipmentId, shoes).ShouldBeTrue();
    }

    [Fact]
    public void SwitchingACustomersFaultOff_RestoresTheNormalAnswer()
    {
        warehouse.SwitchOnForCustomer(customer, StockCheckFails);
        warehouse.SwitchOffForCustomer(customer, StockCheckFails);

        using (MessageContext.ForCustomer(customer))
            warehouse.IsInStock(shipmentId, shoes).ShouldBeTrue();
        warehouse.IsOnForCustomer(customer, StockCheckFails).ShouldBeFalse();
    }

    [Fact]
    public void AProductOutOfStock_AnswersOutOfStock()
    {
        warehouse.Stock(shoes.ProductId, false);

        warehouse.IsInStock(shipmentId, shoes).ShouldBeFalse();
        warehouse.IsInStock(shipmentId, shirt).ShouldBeTrue();
    }

    [Fact]
    public async Task SwitchingAFaultOff_RestoresTheNormalAnswer()
    {
        warehouse.SwitchOn(shipmentId, StockCheckFails);
        warehouse.SwitchOn(shipmentId, Unreachable);
        warehouse.SwitchOff(shipmentId, StockCheckFails);
        warehouse.SwitchOff(shipmentId, Unreachable);

        warehouse.IsInStock(shipmentId, shoes).ShouldBeTrue();
        await warehouse.Request(shipmentId, [shoes], ct);
        warehouse.Find(shipmentId).ShouldNotBeNull();
    }

    [Fact]
    public async Task TheWarehouse_RecordsEachRequestOfAShipment()
    {
        warehouse.IsInStock(shipmentId, shoes);
        await warehouse.Request(shipmentId, [shoes, shirt], ct);
        warehouse.IsInStock(otherShipmentId, shirt);

        warehouse.RequestsFor(shipmentId).ShouldBe([
            $"stock-check:{shoes.ProductId}",
            $"request:2x{shoes.ProductId},1x{shirt.ProductId}"
        ]);
        warehouse.RequestsFor(otherShipmentId).ShouldBe([$"stock-check:{shirt.ProductId}"]);
    }

    [Fact]
    public async Task TheCommandsOfAPackage_AreSentForTheCustomerWhoseRequestAskedForIt()
    {
        using (MessageContext.ForCustomer(customer))
            await warehouse.Request(shipmentId, [shoes], ct);
        using (MessageContext.ForCustomer(otherCustomer))
            await warehouse.Request(otherShipmentId, [shirt], ct);
        await warehouse.Send(shipmentId, ct);
        await warehouse.Deliver(shipmentId, ct);
        await warehouse.Reject(otherShipmentId, ct);

        published.Select(command => command.CustomerId).ShouldBe([customer, customer, otherCustomer]);
    }

    [Fact]
    public async Task AWarehouseThatSendsTooLongTrackingNumbersForACustomer_DoesItOnlyForThatCustomersPackages()
    {
        warehouse.SwitchOnForCustomer(customer, TooLongTrackingNumbers);

        using (MessageContext.ForCustomer(customer))
            await warehouse.Request(shipmentId, [shoes], ct);
        using (MessageContext.ForCustomer(otherCustomer))
            await warehouse.Request(otherShipmentId, [shirt], ct);
        await warehouse.Send(shipmentId, ct);
        await warehouse.Send(otherShipmentId, ct);

        published.Select(command => command.Command).OfType<ConfirmPackageSent>()
            .Select(confirmed => (confirmed.ShipmentId, confirmed.TrackingNumber.Length > 255))
            .ShouldBe([(shipmentId.Value, true), (otherShipmentId.Value, false)]);
    }

    public ValueTask DisposeAsync() => messaging.DisposeAsync();

    private Task Catch(object command, CancellationToken _)
    {
        published.Enqueue((command, MessageContext.Inherit().CustomerId));
        return Task.CompletedTask;
    }

    private static ShipmentId Shipment() => new($"urn:ecommerce:shipment:{Guid.NewGuid()}");
}
