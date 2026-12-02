using System.Globalization;

namespace Warehouse.Api.Tests.Products;

public static class Skus
{
    public static string UniqueNumber() =>
        Random.Shared.NextInt64(100_000_000_000, 1_000_000_000_000).ToString(CultureInfo.InvariantCulture);

    public static string Unique(string letters) => $"{letters}{UniqueNumber()}";
}
