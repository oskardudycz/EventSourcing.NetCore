using Carts.Messaging;
using Shouldly;
using Xunit;

namespace Carts.Tests.Products;

public class ProductItemTests
{
    [Fact]
    public void AProductItemNeedsAProduct() =>
        Should.Throw<ArgumentException>(() => new ProductItem(Guid.Empty, 1))
            .Message.ShouldBe("Product id is required");

    [Fact]
    public void AProductItemNeedsAPositiveQuantity() =>
        Should.Throw<ArgumentException>(() => new ProductItem(Guid.NewGuid(), 0))
            .Message.ShouldBe("Quantity has to be a positive number");
}
