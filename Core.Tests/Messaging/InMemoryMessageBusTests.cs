using Core.Commands;
using Core.Messaging;
using Core.Testing.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Core.Tests.Messaging;

public class InMemoryMessageBusTests: MessageBusTests
{
    protected override void AddBus(IServiceCollection services) =>
        services.AddSingleton<IMessageBus, InMemoryMessageBus>();

    [Fact]
    public async Task SendingACommandWithoutARouteFailsNamingItsType()
    {
        var commandBus = (ICommandBus)await NewBus([], [new MessageChannel(Orders)], [OrdersQueue()], _ => { });

        var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
            commandBus.Send(new ConfirmOrder("order-1"), CancellationToken.None));

        exception.Message.ShouldContain(typeof(ConfirmOrder).FullName!);
    }

    [Fact]
    public async Task AFailingHandlerFailsThePublishWithoutARetry()
    {
        var calls = 0;
        var bus = await OrdersBus(services => services
            .Subscribe<OrderPlaced>(Orders, (_, _) =>
            {
                calls++;
                throw new InvalidOperationException("Handler failed");
            }));

        var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
            bus.Publish([new OrderPlaced("order-1")], CancellationToken.None));

        exception.Message.ShouldBe("Handler failed");
        calls.ShouldBe(1);
    }

    [Fact]
    public async Task DeliversMessagesInTheOrderTheyWereGiven()
    {
        var bus = await OrdersBus(services => services
            .Subscribe<OrderPlaced>(Orders, Messages.Catch)
            .Subscribe<ConfirmOrder>(Orders, Messages.Catch));

        await bus.Publish([new ConfirmOrder("order-1"), new OrderPlaced("order-1")], CancellationToken.None);

        Messages.ShouldReceiveMessages(new ConfirmOrder("order-1"), new OrderPlaced("order-1"));
    }

    [Fact]
    public async Task DeliversDepthFirstSoNestedPublishCompletesBeforeSubscriberReturns()
    {
        IMessageBus? bus = null;
        bus = await OrdersBus(services => services
            .Subscribe<OrderPlaced>(Orders, async (message, ct) =>
            {
                await Messages.Catch(new Handled("placed:start", message), ct);
                await bus!.Publish([new ConfirmOrder(message.Id)], ct);
                await Messages.Catch(new Handled("placed:end", message), ct);
            })
            .Subscribe<ConfirmOrder>(Orders, (command, ct) => Messages.Catch(new Handled("confirm", command), ct))
            .Subscribe<OrderCanceled>(Orders, (message, ct) => Messages.Catch(new Handled("canceled", message), ct)));

        await bus.Publish([new OrderPlaced("order-1"), new OrderCanceled("order-1")], CancellationToken.None);

        Messages.ShouldReceiveMessages(
            new Handled("placed:start", new OrderPlaced("order-1")),
            new Handled("confirm", new ConfirmOrder("order-1")),
            new Handled("placed:end", new OrderPlaced("order-1")),
            new Handled("canceled", new OrderCanceled("order-1"))
        );
    }
}
