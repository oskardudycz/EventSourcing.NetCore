using Microsoft.AspNetCore.Mvc;
using Shipments.Messaging;
using DemoProducts = Shipments.Sandbox.DemoProducts;
using SandboxWarehouse = Shipments.Sandbox.SandboxWarehouse;

namespace Shipments.Api.Sandbox;

[ApiExplorerSettings(IgnoreApi = true)]
[Route("sandbox/warehouse")]
public class SandboxWarehousePage(SandboxWarehouse warehouse): Controller
{
    public record ProductStock(Guid ProductId, string Name, bool InStock);

    public record PackageRow(string ShipmentTail, string Order, string Products, SandboxWarehouse.Status Status);

    public record FaultSwitch(SandboxWarehouse.Fault Fault, bool On);

    public record ShipmentRow(string ShipmentTail, string Order, IReadOnlyList<string> Requests,
        IReadOnlyList<FaultSwitch> Faults);

    public record WarehouseModel(
        IReadOnlyList<ProductStock> Products,
        IReadOnlyList<PackageRow> Packages,
        IReadOnlyList<ShipmentRow> Shipments);

    [HttpGet]
    public IActionResult Show() =>
        View("~/Views/Sandbox/Warehouse.cshtml", new WarehouseModel(
            DemoProducts.All()
                .Select(product => new ProductStock(product.Id, product.Name, warehouse.IsInStock(product.Id)))
                .ToList(),
            warehouse.Packages().Select(RowOf).ToList(),
            warehouse.Shipments().Select(RowOf).ToList()));

    [HttpPost("shipments/{shipmentTail}/faults/{fault}")]
    public IActionResult SwitchFault(string shipmentTail, SandboxWarehouse.Fault fault, [FromForm] bool on)
    {
        var shipmentId = ShipmentIdOf(shipmentTail);

        if (on)
            warehouse.SwitchOn(shipmentId, fault);
        else
            warehouse.SwitchOff(shipmentId, fault);

        return BackToTheWarehouse();
    }

    [HttpPost("products/{productId:guid}/stock")]
    public IActionResult Stock(Guid productId, [FromForm] bool inStock)
    {
        warehouse.Stock(productId, inStock);
        return BackToTheWarehouse();
    }

    [HttpPost("shipments/{shipmentTail}/send")]
    public Task<IActionResult> Send(string shipmentTail, CancellationToken ct) =>
        Act(shipmentTail, warehouse.Send, ct);

    [HttpPost("shipments/{shipmentTail}/reject")]
    public Task<IActionResult> Reject(string shipmentTail, CancellationToken ct) =>
        Act(shipmentTail, warehouse.Reject, ct);

    [HttpPost("shipments/{shipmentTail}/deliver")]
    public Task<IActionResult> Deliver(string shipmentTail, CancellationToken ct) =>
        Act(shipmentTail, warehouse.Deliver, ct);

    private async Task<IActionResult> Act(
        string shipmentTail,
        Func<ShipmentId, CancellationToken, Task> action,
        CancellationToken ct
    )
    {
        var shipmentId = ShipmentIdOf(shipmentTail);
        if (warehouse.Find(shipmentId) == null)
            return Problem(statusCode: StatusCodes.Status404NotFound, detail: "The warehouse holds no such shipment");

        await action(shipmentId, ct);
        return BackToTheWarehouse();
    }

    private static ShipmentId ShipmentIdOf(string shipmentTail) => new($"urn:ecommerce:shipment:{shipmentTail}");

    private IActionResult BackToTheWarehouse()
    {
        Response.Headers.Location = "/sandbox/warehouse";
        return StatusCode(StatusCodes.Status303SeeOther);
    }

    private static PackageRow RowOf(SandboxWarehouse.Package package)
    {
        var tail = package.ShipmentId.Tail;
        var names = DemoProducts.Names();
        var products = string.Join(", ", package.ProductItems.Select(item =>
            $"{item.Quantity} × {names.GetValueOrDefault(item.ProductId, $"Product {item.ProductId}")}"));

        return new PackageRow(tail, OrderOf(tail), products, package.Status);
    }

    private static ShipmentRow RowOf(SandboxWarehouse.ShipmentCalls shipment)
    {
        var tail = shipment.ShipmentId.Tail;

        return new ShipmentRow(
            tail,
            OrderOf(tail),
            shipment.Requests,
            Enum.GetValues<SandboxWarehouse.Fault>()
                .Select(fault => new FaultSwitch(fault, shipment.Faults.Contains(fault)))
                .ToList());
    }

    private static string OrderOf(string shipmentTail) =>
        $"Order #{shipmentTail[(shipmentTail.LastIndexOf('-') + 1)..]} of customer {shipmentTail[..8]}";
}
