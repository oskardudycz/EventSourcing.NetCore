using Core.Messaging;
using Shouldly;
using Xunit;

namespace Core.Tests.Messaging;

public class MessageRouterTests
{
    public record RoomInspected(Guid RoomId, string Notes);

    public interface IGuestEvent
    {
        string GuestId { get; }
    }

    public record GuestMoved(string HotelId, string GuestId): IGuestEvent;

    [Fact]
    public void MessageWithoutRegisteredRouteHasNoTargetAndNoKey()
    {
        var router = new MessageRouter([]);

        router.RouteFor(new GuestMoved("hotel-1", "guest-1")).ShouldBe(new RoutingTarget(null, null));
    }

    [Fact]
    public void RegisteredKeyLeavesTheTargetEmpty()
    {
        var router = new MessageRouter([new MessageRoutes().RouteKey<GuestMoved>(message => message.GuestId)]);

        router.RouteFor(new GuestMoved("hotel-1", "guest-1")).ShouldBe(new RoutingTarget(null, "guest-1"));
    }

    [Fact]
    public void RegisteredRouteGivesTargetAndKey()
    {
        var router = new MessageRouter([
            new MessageRoutes().Route<RoomInspected>(message => new RoutingTarget("rooms", message.RoomId.ToString()))
        ]);
        var roomId = Guid.CreateVersion7();

        router.RouteFor(new RoomInspected(roomId, "clean")).ShouldBe(new RoutingTarget("rooms", roomId.ToString()));
    }

    [Fact]
    public void RouteRegisteredForAnInterfaceAppliesToItsImplementations()
    {
        var router = new MessageRouter([new MessageRoutes().RouteKey<IGuestEvent>(message => message.GuestId)]);

        router.RouteFor(new GuestMoved("hotel-1", "guest-1")).ShouldBe(new RoutingTarget(null, "guest-1"));
    }

    [Fact]
    public void RoutesFromSeveralRegistrationsAreAllUsed()
    {
        var router = new MessageRouter([
            new MessageRoutes().RouteKey<GuestMoved>(message => message.GuestId),
            new MessageRoutes().Route<RoomInspected>(message => new RoutingTarget("rooms", message.Notes))
        ]);

        router.RouteFor(new GuestMoved("hotel-1", "guest-1")).ShouldBe(new RoutingTarget(null, "guest-1"));
        router.RouteFor(new RoomInspected(Guid.CreateVersion7(), "clean")).ShouldBe(new RoutingTarget("rooms", "clean"));
    }

    [Fact]
    public void RegisteredTargetLeavesTheKeyEmpty()
    {
        var router = new MessageRouter([new MessageRoutes().RouteTarget<GuestMoved>(_ => "guests")]);

        router.RouteFor(new GuestMoved("hotel-1", "guest-1")).ShouldBe(new RoutingTarget("guests", null));
    }

    [Fact]
    public void TargetRegisteredForANamespaceAppliesToMessagesFromItAndItsSubnamespaces()
    {
        var router = new MessageRouter([
            new MessageRoutes().RouteTarget(MessageRoutes.InNamespace("Core.Tests"), "hotel-messages")
        ]);

        router.RouteFor(new GuestMoved("hotel-1", "guest-1")).ShouldBe(new RoutingTarget("hotel-messages", null));
    }

    [Fact]
    public void TargetRegisteredForANamespaceDoesNotApplyToOtherNamespaces()
    {
        var router = new MessageRouter([
            new MessageRoutes().RouteTarget(MessageRoutes.InNamespace("Core.Tests.Mess"), "hotel-messages")
        ]);

        router.RouteFor(new GuestMoved("hotel-1", "guest-1")).ShouldBe(new RoutingTarget(null, null));
    }

    [Fact]
    public void RouteRegisteredForANamespaceAppliesToMessagesFromIt()
    {
        var router = new MessageRouter([
            new MessageRoutes().Route(
                MessageRoutes.InNamespace(typeof(MessageRouterTests).Namespace!),
                _ => new RoutingTarget("hotel-messages", "any-key")
            )
        ]);

        router.RouteFor(new GuestMoved("hotel-1", "guest-1")).ShouldBe(new RoutingTarget("hotel-messages", "any-key"));
    }

    [Fact]
    public void TargetAndKeyFromDifferentRegistrationsAreCombined()
    {
        var router = new MessageRouter([
            new MessageRoutes()
                .RouteTarget(MessageRoutes.InNamespace(typeof(MessageRouterTests).Namespace!), "hotel-messages")
                .RouteKey<GuestMoved>(message => message.GuestId)
        ]);

        router.RouteFor(new GuestMoved("hotel-1", "guest-1")).ShouldBe(new RoutingTarget("hotel-messages", "guest-1"));
    }

    [Fact]
    public void EarlierRegistrationWins()
    {
        var router = new MessageRouter([
            new MessageRoutes()
                .RouteKey<GuestMoved>(message => message.GuestId)
                .RouteKey<IGuestEvent>(_ => "any-guest")
        ]);

        router.RouteFor(new GuestMoved("hotel-1", "guest-1")).ShouldBe(new RoutingTarget(null, "guest-1"));
    }

    [Fact]
    public void RegisteredKeyResolvedToNullLeavesTheKeyEmpty()
    {
        var router = new MessageRouter([new MessageRoutes().RouteKey<GuestMoved>(_ => null)]);

        router.RouteFor(new GuestMoved("hotel-1", "guest-1")).ShouldBe(new RoutingTarget(null, null));
    }

    [Fact]
    public void RegisteredRouteWithNullKeyLeavesTheKeyEmpty()
    {
        var router = new MessageRouter([new MessageRoutes().Route<GuestMoved>(_ => new RoutingTarget("guests", null))]);

        router.RouteFor(new GuestMoved("hotel-1", "guest-1")).ShouldBe(new RoutingTarget("guests", null));
    }

    [Fact]
    public void RegisteredRouteResolvedToNullHasNoTargetAndNoKey()
    {
        var router = new MessageRouter([new MessageRoutes().Route<GuestMoved>(_ => null)]);

        router.RouteFor(new GuestMoved("hotel-1", "guest-1")).ShouldBe(new RoutingTarget(null, null));
    }
}
