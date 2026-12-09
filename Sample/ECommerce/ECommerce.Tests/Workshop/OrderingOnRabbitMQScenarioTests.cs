using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static Ogooreck.API.ApiSpecification;
using SandboxWarehouse = Shipments.Sandbox.SandboxWarehouse;

namespace ECommerce.Tests.Workshop;

public class OrderingOnRabbitMQScenarioTests(ECommerceApps apps): ScenarioSpecification(apps)
{
    private static readonly ECommerce.Workshop.Scenario.NamedCustomer Igor = Customer("ordering", "Igor");

    protected override ShopApps Shop => Apps.OnRabbitMQ;

    private TestStep WorkshopRuns => TheWorkshopRuns("ordering");

    [Fact]
    public async Task TwoConsumersPerQueue_StillCompleteAPurchase()
    {
        var purchase = AnotherCustomersPurchase();

        await Shipments.Given([WorkshopRuns, SwitchTwoConsumersPerQueue(true), .. Completed(purchase)])
            .When(DeliverPackage(purchase))
            .Then([], Ct);

        TypesOf(await StreamOf(purchase.ShipmentStream)).ShouldContain("PackageWasSent");
        TypesOf(await StreamOf(purchase.OrderStream)).ShouldContain("OrderConfirmed");
    }

    [Fact]
    public async Task IgorsDelivery_IsHandledAfterTheSlowSendAndBeforeTheMessagesBehindItWithOneConsumer()
    {
        var igorsPurchase = await PurchaseOf(Igor);
        var anotherPurchase = AnotherCustomersPurchase();

        await Shipments.Given([
                WorkshopRuns, .. Paid(igorsPurchase), .. Paid(anotherPurchase), SendPackage(igorsPurchase),
                DeliverPackage(igorsPurchase), SendPackage(anotherPurchase), TheHandlerIsHeld()
            ])
            .When(Time.Passes(Timings.SlowSend))
            .Then([], Ct);

        TypesOf(await StreamOf(igorsPurchase.ShipmentStream)).TakeLast(2)
            .ShouldBe(["PackageWasSent", "PackageWasDelivered"]);
        TypesOf(await StreamOf(anotherPurchase.ShipmentStream)).ShouldContain("PackageWasSent");
    }

    [Fact]
    public async Task IgorsDelivery_IsLostWithTwoConsumers()
    {
        var igorsPurchase = await PurchaseOf(Igor);

        await Shipments.Given([
                WorkshopRuns, SwitchTwoConsumersPerQueue(true), .. Paid(igorsPurchase), SendPackage(igorsPurchase),
                DeliverPackage(igorsPurchase), TheHandlerIsHeld()
            ])
            .When(Time.Passes(Timings.SlowSend))
            .Then([
                ExpectMetric("messaging.dead_lettered", new Dictionary<string, string>(), 0)
            ], Ct);

        var shipment = TypesOf(await StreamOf(igorsPurchase.ShipmentStream));
        shipment[^1].ShouldBe("PackageWasSent");
        shipment.ShouldNotContain("PackageWasDelivered");
        Shipments.Services.GetRequiredService<SandboxWarehouse>().Find(igorsPurchase.ShipmentId)!.Status
            .ShouldBe(SandboxWarehouse.Status.Delivered);
        SpanNamed(igorsPurchase, "handle DeliverPackage").StartTimeUtc
            .Add(SpanNamed(igorsPurchase, "handle DeliverPackage").Duration)
            .ShouldBeLessThan(SpanNamed(igorsPurchase, "handle ConfirmPackageSent").StartTimeUtc
                .Add(SpanNamed(igorsPurchase, "handle ConfirmPackageSent").Duration));
        CommandsHandled(igorsPurchase.ShipmentStream, "DeliverPackage")
            .ShouldAllBe(versions => versions.Before == versions.After);
    }

    private TestStep TheHandlerIsHeld() =>
        Action(context => FaultyBusOf(Shipments.Services).WhenHeldHandlers(1, context.CancellationToken));
}
