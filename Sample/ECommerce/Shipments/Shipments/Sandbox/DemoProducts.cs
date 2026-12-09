namespace Shipments.Sandbox;

public static class DemoProducts
{
    public record Product(Guid Id, string Name, string Description);

    private static readonly List<Product> Products =
    [
        new(Guid.Parse("6f1d3a52-0c5e-4b8a-9d61-1f3c2a7e9b01"), "Trail running shoes",
            "Light shoes with a grippy sole for wet trails."),
        new(Guid.Parse("6f1d3a52-0c5e-4b8a-9d61-1f3c2a7e9b02"), "Merino T-shirt",
            "Soft wool that stays fresh on long days."),
        new(Guid.Parse("6f1d3a52-0c5e-4b8a-9d61-1f3c2a7e9b03"), "Rain jacket",
            "Waterproof shell that packs into its own pocket."),
        new(Guid.Parse("6f1d3a52-0c5e-4b8a-9d61-1f3c2a7e9b04"), "Hiking socks",
            "Cushioned socks, two pairs."),
        new(Guid.Parse("6f1d3a52-0c5e-4b8a-9d61-1f3c2a7e9b05"), "Limited edition trail shoes",
            "Sold out at the warehouse: buy them to see an order canceled for lack of stock.")
    ];

    public static Product SoldOut() => Products[^1];

    public static IReadOnlyList<Product> All() => Products;

    public static IReadOnlyDictionary<Guid, string> Names() =>
        Products.ToDictionary(product => product.Id, product => product.Name);
}
