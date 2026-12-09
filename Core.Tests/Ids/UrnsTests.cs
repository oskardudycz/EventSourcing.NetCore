using Core.Ids;
using Shouldly;
using Xunit;

namespace Core.Tests.Ids;

public class UrnsTests
{
    private static readonly Guid Tail = Guid.Parse("9f2a3b7c-1d4e-4f60-8a91-2b3c4d5e6f70");

    private readonly string cart = Urns.Of("ecommerce", "cart", Tail);

    [Fact]
    public void OfBuildsTheUrnFromAUuidTail() =>
        cart.ShouldBe("urn:ecommerce:cart:9f2a3b7c-1d4e-4f60-8a91-2b3c4d5e6f70");

    [Fact]
    public void RoutingKeyDropsThePrefixAndJoinsTheSegmentsWithDots() =>
        Urns.RoutingKeyOf("urn:ecommerce:order:9f2a3b7c-1").ShouldBe("ecommerce.order.9f2a3b7c-1");

    [Fact]
    public void OfBuildsTheUrnFromAStringTail() =>
        Urns.Of("ecommerce", "cart", "the-tail").ShouldBe("urn:ecommerce:cart:the-tail");

    [Fact]
    public void DeriveSwapsTheTypeAndKeepsTheNamespaceAndTail()
    {
        var order = Urns.Derive(cart, "order");

        order.ShouldBe("urn:ecommerce:order:9f2a3b7c-1d4e-4f60-8a91-2b3c4d5e6f70");
        Urns.NamespaceOf(order).ShouldBe(Urns.NamespaceOf(cart));
        Urns.TailOf(order).ShouldBe(Urns.TailOf(cart));
    }

    [Fact]
    public void DeriveFromTheSameSourceTwiceGivesTheSameUrn() =>
        Urns.Derive(cart, "payment").ShouldBe(Urns.Derive(cart, "payment"));

    [Fact]
    public void DeriveToTheSameTypeReturnsAnEqualUrn() =>
        Urns.Derive(cart, "cart").ShouldBe(cart);

    [Fact]
    public void DeriveChainedThroughTheProcessKeepsTheSameTail() =>
        Urns.Derive(Urns.Derive(cart, "order"), "payment")
            .ShouldBe("urn:ecommerce:payment:9f2a3b7c-1d4e-4f60-8a91-2b3c4d5e6f70");

    [Fact]
    public void AccessorsReturnTheMatchingSegments()
    {
        Urns.NamespaceOf(cart).ShouldBe("ecommerce");
        Urns.TypeOf(cart).ShouldBe("cart");
        Urns.TailOf(cart).ShouldBe(Tail.ToString());
    }

    [Fact]
    public void ATailContainingColonsRoundTrips()
    {
        var urn = Urns.Of("ecommerce", "cart", $"shard:7:{Tail}");

        urn.ShouldBe($"urn:ecommerce:cart:shard:7:{Tail}");
        Urns.TailOf(urn).ShouldBe($"shard:7:{Tail}");
        Urns.TypeOf(urn).ShouldBe("cart");
    }

    [Fact]
    public void NullUrnIsRejected() =>
        Should.Throw<ArgumentException>(() => Urns.TailOf(null));

    [Fact]
    public void BlankUrnIsRejected() =>
        Should.Throw<ArgumentException>(() => Urns.TailOf("  ")).Message.ShouldContain("  ");

    [Fact]
    public void AStringThatIsNotAUrnIsRejected() =>
        Should.Throw<ArgumentException>(() => Urns.TypeOf("not-a-urn")).Message.ShouldContain("not-a-urn");

    [Fact]
    public void AUrnWithFewerThanFourSegmentsIsRejected() =>
        Should.Throw<ArgumentException>(() => Urns.NamespaceOf("urn:ecommerce")).Message.ShouldContain("urn:ecommerce");

    [Fact]
    public void ABlankTypePassedToDeriveIsRejected() =>
        Should.Throw<ArgumentException>(() => Urns.Derive(cart, " "));

    [Fact]
    public void ABlankNamespacePassedToOfIsRejected() =>
        Should.Throw<ArgumentException>(() => Urns.Of(" ", "cart", Tail));

    [Fact]
    public void ABlankTailPassedToOfIsRejected() =>
        Should.Throw<ArgumentException>(() => Urns.Of("ecommerce", "cart", ""));
}
