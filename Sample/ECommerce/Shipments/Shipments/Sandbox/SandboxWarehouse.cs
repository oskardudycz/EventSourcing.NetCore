using System.Collections.Concurrent;
using Core.Messaging;
using Shipments.Fulfillment;
using Shipments.Messaging;

namespace Shipments.Sandbox;

public class SandboxWarehouse(IMessageBus messageBus, TimeProvider timeProvider, IEnumerable<Guid> outOfStock)
    : IFulfillmentService
{
    public const string Carrier = "Sandbox Express";

    public enum Status
    {
        Waiting,
        Sent,
        Rejected,
        Delivered
    }

    public enum Fault
    {
        Unreachable,
        StockCheckFails,
        TooLongTrackingNumbers
    }

    public record Package(ShipmentId ShipmentId, ProductItem[] ProductItems, Status Status, DateTimeOffset RequestedAt);

    public record ShipmentCalls(ShipmentId ShipmentId, IReadOnlyList<string> Requests, IReadOnlySet<Fault> Faults);

    private readonly ConcurrentDictionary<Guid, bool> outOfStock = new(outOfStock.Select(id => KeyValuePair.Create(id, true)));
    private readonly ConcurrentDictionary<ShipmentId, Package> packages = new();
    private readonly List<(ShipmentId ShipmentId, List<string> Requests)> requests = [];
    private readonly ConcurrentDictionary<ShipmentId, HashSet<Fault>> faults = new();
    private readonly ConcurrentDictionary<ShipmentId, string> customers = new();
    private readonly ConcurrentDictionary<string, HashSet<Fault>> customerFaults = new();

    public bool IsInStock(ShipmentId shipmentId, ProductItem productItem)
    {
        Record(shipmentId, $"stock-check:{productItem.ProductId}");
        FailIf(shipmentId, Has(shipmentId, Fault.StockCheckFails));

        return IsInStock(productItem.ProductId);
    }

    public bool IsInStock(Guid productId) => !outOfStock.ContainsKey(productId);

    public void Stock(Guid productId, bool inStock)
    {
        if (inStock)
            outOfStock.TryRemove(productId, out _);
        else
            outOfStock[productId] = true;
    }

    public Task Request(ShipmentId shipmentId, ProductItem[] productItems, CancellationToken ct)
    {
        Record(shipmentId,
            "request:" + string.Join(",", productItems.Select(item => $"{item.Quantity}x{item.ProductId}")));
        FailIf(shipmentId, Has(shipmentId, Fault.Unreachable));

        if (MessageContext.Inherit().CustomerId is { } customerId)
            customers[shipmentId] = customerId;
        packages.TryAdd(shipmentId,
            new Package(shipmentId, productItems, Status.Waiting, timeProvider.GetUtcNow()));

        return Task.CompletedTask;
    }

    public void SwitchOn(ShipmentId shipmentId, Fault fault) => Add(FaultsFor(shipmentId), fault);

    public void SwitchOff(ShipmentId shipmentId, Fault fault) => Remove(FaultsFor(shipmentId), fault);

    public void SwitchOnForCustomer(string customerId, Fault fault) => Add(FaultsOfCustomer(customerId), fault);

    public void SwitchOffForCustomer(string customerId, Fault fault) => Remove(FaultsOfCustomer(customerId), fault);

    public bool IsOnForCustomer(string customerId, Fault fault) => Contains(FaultsOfCustomer(customerId), fault);

    public IReadOnlySet<Fault> FaultsOf(ShipmentId shipmentId)
    {
        var shipmentFaults = FaultsFor(shipmentId);
        lock (shipmentFaults)
            return shipmentFaults.ToHashSet();
    }

    public IReadOnlyList<string> RequestsFor(ShipmentId shipmentId)
    {
        lock (requests)
            return requests.Where(shipment => shipment.ShipmentId == shipmentId)
                .SelectMany(shipment => shipment.Requests)
                .ToList();
    }

    public IReadOnlyList<ShipmentCalls> Shipments()
    {
        lock (requests)
            return requests
                .Select(shipment =>
                    new ShipmentCalls(shipment.ShipmentId, shipment.Requests.ToList(), FaultsOf(shipment.ShipmentId)))
                .Reverse()
                .ToList();
    }

    public IReadOnlyList<Package> Packages() =>
        packages.Values.OrderByDescending(package => package.RequestedAt).ToList();

    public Package? Find(ShipmentId shipmentId) => packages.GetValueOrDefault(shipmentId);

    public Task Send(ShipmentId shipmentId, CancellationToken ct)
    {
        if (!Moved(shipmentId, Status.Waiting, Status.Sent))
            return Task.CompletedTask;

        var trackingNumber = $"SBX{Random.Shared.NextInt64(10_000_000_000L):D10}";
        if (HasForItsCustomer(shipmentId, Fault.TooLongTrackingNumbers))
            trackingNumber += string.Concat(Enumerable.Range(1, 50).Select(hub => $"/HUB{hub:D2}"));

        return PublishForItsCustomer(shipmentId, new ConfirmPackageSent(shipmentId.Value, Carrier, trackingNumber, null), ct);
    }

    public Task Reject(ShipmentId shipmentId, CancellationToken ct) =>
        Moved(shipmentId, Status.Waiting, Status.Rejected)
            ? PublishForItsCustomer(shipmentId, new RejectFulfillment(shipmentId.Value, null), ct)
            : Task.CompletedTask;

    public Task Deliver(ShipmentId shipmentId, CancellationToken ct) =>
        Moved(shipmentId, Status.Sent, Status.Delivered)
            ? PublishForItsCustomer(shipmentId, new DeliverPackage(shipmentId.Value, null), ct)
            : Task.CompletedTask;

    private async Task PublishForItsCustomer(ShipmentId shipmentId, object command, CancellationToken ct)
    {
        using var _ = customers.TryGetValue(shipmentId, out var customerId)
            ? MessageContext.ForCustomer(customerId)
            : null;

        await messageBus.Publish([command], ct);
    }

    private void Record(ShipmentId shipmentId, string request)
    {
        lock (requests)
        {
            var index = requests.FindIndex(shipment => shipment.ShipmentId == shipmentId);
            if (index < 0)
                requests.Add((shipmentId, [request]));
            else
                requests[index].Requests.Add(request);
        }
    }

    private HashSet<Fault> FaultsFor(ShipmentId shipmentId) => faults.GetOrAdd(shipmentId, _ => []);

    private HashSet<Fault> FaultsOfCustomer(string customerId) => customerFaults.GetOrAdd(customerId, _ => []);

    private bool HasForItsCustomer(ShipmentId shipmentId, Fault fault) =>
        Contains(FaultsFor(shipmentId), fault)
        || (customers.TryGetValue(shipmentId, out var customerId) && Contains(FaultsOfCustomer(customerId), fault));

    private bool Has(ShipmentId shipmentId, Fault fault) =>
        Contains(FaultsFor(shipmentId), fault)
        || (MessageContext.Inherit().CustomerId is { } customerId && Contains(FaultsOfCustomer(customerId), fault));

    private bool Moved(ShipmentId shipmentId, Status from, Status to) =>
        packages.TryGetValue(shipmentId, out var current)
        && current.Status == from
        && packages.TryUpdate(shipmentId, current with { Status = to }, current);

    private static void Add(HashSet<Fault> set, Fault fault)
    {
        lock (set)
            set.Add(fault);
    }

    private static void Remove(HashSet<Fault> set, Fault fault)
    {
        lock (set)
            set.Remove(fault);
    }

    private static bool Contains(HashSet<Fault> set, Fault fault)
    {
        lock (set)
            return set.Contains(fault);
    }

    private static void FailIf(ShipmentId shipmentId, bool failing)
    {
        if (failing)
            throw new InvalidOperationException(
                $"The sandbox warehouse refused the request for shipment {shipmentId}");
    }
}
