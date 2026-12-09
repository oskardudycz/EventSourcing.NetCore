using Shipments.External;
using Shipments.Messaging;
using Shouldly;
using Xunit;
using static Shipments.Messaging.ShipmentEvent;

namespace Shipments.Api.Tests.External;

public class ShipmentSummariesTests(TestPostgres postgres): IAsyncDisposable
{
    private readonly ShipmentsStore store = new(postgres);
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly string referenceId = $"urn:ecommerce:order:{Guid.NewGuid()}";
    private ShipmentId ShipmentId => ShipmentId.DerivedFrom(referenceId);
    private readonly ProductItem[] productItems = [new(Guid.NewGuid(), 2)];
    private readonly DateTimeOffset now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());

    private ShipmentSummaries Summaries => new(store.Store);

    [Fact]
    public async Task ReservedStock_IsSummarizedWithTheRequester()
    {
        await store.Append(ShipmentId.Value,
            new ShipmentEvent.StockReserved(ShipmentId.Value, referenceId, productItems, now));

        var summary = await Summaries.Get(ShipmentId, ct);

        summary.ShouldNotBeNull().ReferenceId.ShouldBe(referenceId);
    }

    [Fact]
    public async Task ProductsOutOfStock_AreSummarizedWithTheRequester()
    {
        await store.Append(ShipmentId.Value,
            new ProductWasOutOfStock(ShipmentId.Value, referenceId, productItems, now));

        (await Summaries.Get(ShipmentId, ct)).ShouldNotBeNull().ReferenceId.ShouldBe(referenceId);
    }

    [Fact]
    public async Task OnlyTheEventsThatRecordTheRequest_AreSummarized()
    {
        await store.Append(ShipmentId.Value,
            new ShipmentEvent.StockReserved(ShipmentId.Value, referenceId, productItems, now));

        await store.Append(ShipmentId.Value,
            new FulfillmentRequested(ShipmentId.Value, productItems, now),
            new ShipmentEvent.PackageWasSent(ShipmentId.Value, "DHL", "TRACK-1", now),
            new PackageWasDelivered(ShipmentId.Value, now));

        (await Summaries.Get(ShipmentId, ct)).ShouldBe(new ShipmentSummary(ShipmentId.Value, referenceId));
    }

    [Fact]
    public async Task SummaryOfAShipmentThatWasNeverRequested_IsNotThere() =>
        (await Summaries.Get(ShipmentId, ct)).ShouldBeNull();

    public ValueTask DisposeAsync() => store.DisposeAsync();
}
