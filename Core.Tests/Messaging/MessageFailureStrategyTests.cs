using Core.Messaging;
using Shouldly;
using Xunit;
using static Core.Messaging.MessageFailureStrategy;

namespace Core.Tests.Messaging;

public class MessageFailureStrategyTests
{
    [Fact]
    public void UnreadableMessageIsDeadLetteredEvenWhenWrappedByTheBroker()
    {
        var unreadable = new UnreadableMessageException("UnknownMessage", new ArgumentException("no such type"));

        var decision = RetryUnlessUnreadable(
            "UnknownMessage", null, new InvalidOperationException("Listener failed", unreadable));

        decision.ShouldBe(Decision.DeadLetter);
    }

    [Fact]
    public void HandlerFailureIsRetried()
    {
        var decision = RetryUnlessUnreadable(
            "PaymentReceived", "payment", new InvalidOperationException("Payment gateway unavailable"));

        decision.ShouldBe(Decision.Retry);
    }
}
