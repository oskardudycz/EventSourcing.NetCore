using System.Diagnostics;
using Core.Events;
using Core.Testing.Fixtures;
using Shouldly;
using Xunit;

namespace Marten.Integration.Tests.Subscriptions;

public class MessageProcessorTests(PostgresContainerFixture postgres): StoreSubscriptionTest(postgres)
{
    private const string Type = "eventdriven.processor.type";
    private const string Name = "eventdriven.processor.name";

    public record ItemAdded(string CartId);

    public record CartClosed(string CartId);

    public class CartForwarder: IEventHandler<ItemAdded>, IEventHandler<CartClosed>
    {
        public Task Handle(ItemAdded @event, CancellationToken ct) => Task.CompletedTask;

        public Task Handle(CartClosed @event, CancellationToken ct) => Task.CompletedTask;
    }

    public class CartClosedEmail: IEventHandler<CartClosed>
    {
        public Task Handle(CartClosed @event, CancellationToken ct) => Task.CompletedTask;
    }

    public class FailingReactor: IEventHandler<ItemAdded>
    {
        public Task Handle(ItemAdded @event, CancellationToken ct) =>
            throw new InvalidOperationException("The outside service is unreachable");
    }

    [Fact]
    public async Task EachHandlerThatHandlesAnEventGetsItsOwnSpanBelowTheHandlingSpanInOrder()
    {
        await StartApp(services => services
            .AddEventHandler<ItemAdded, CartForwarder>()
            .AddEventHandler<CartClosed, CartForwarder>()
            .AddEventHandler<CartClosed, CartClosedEmail>());

        await Append(new CartClosed("1"));
        await CaughtUp();

        (await ChildrenOf("handle CartClosed"))
            .Select(span => (span.DisplayName, span.GetTagItem(Type), span.GetTagItem(Name)))
            .ShouldBe([
                ("process CartForwarder", "processor", "CartForwarder"),
                ("process CartClosedEmail", "processor", "CartClosedEmail")
            ]);
        Measurements.Of("eventdriven.processor.handle")
            .Count(measurement =>
                Equals(measurement.Tags.GetValueOrDefault(Type), "processor")
                && Equals(measurement.Tags.GetValueOrDefault(Name), "CartClosedEmail"))
            .ShouldBe(1);
    }

    [Fact]
    public async Task AHandlerGivenAsAFunctionGetsASpanNamedAfterTheEventItHandles()
    {
        await StartApp(services => services.AddEventHandler<CartClosed>((_, _) => Task.CompletedTask));

        await Append(new CartClosed("1"));
        await CaughtUp();

        (await ChildrenOf("handle CartClosed"))
            .Select(span => span.DisplayName)
            .ShouldBe(["process EventHandler<CartClosed>"]);
    }

    [Fact]
    public async Task AHandlerGetsNoSpanForAnEventItDoesNotHandle()
    {
        await StartApp(services => services
            .AddEventHandler<ItemAdded, CartForwarder>()
            .AddEventHandler<CartClosed, CartForwarder>()
            .AddEventHandler<CartClosed, CartClosedEmail>());

        await Append(new ItemAdded("1"));
        await CaughtUp();

        (await ChildrenOf("handle ItemAdded"))
            .Select(span => span.DisplayName)
            .ShouldBe(["process CartForwarder"]);
    }

    [Fact]
    public async Task AFailingHandlerMarksItsOwnSpanAsAnError()
    {
        await StartApp(services => services.AddEventHandler<ItemAdded, FailingReactor>());

        await Append(new ItemAdded("1"));

        var span = (await ChildrenOf("handle ItemAdded")).ShouldHaveSingleItem();
        span.DisplayName.ShouldBe("process FailingReactor");
        span.Status.ShouldBe(ActivityStatusCode.Error);
    }
}
