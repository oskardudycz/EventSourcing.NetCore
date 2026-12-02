namespace ECommerce.Tests.Purchase;

public class MessageFaults
{
    public record MessageMatch(Type MessageType, string Containing)
    {
        public static MessageMatch Of(Type messageType, string containing) => new(messageType, containing);
    }

    public record Delay(MessageMatch Match, TimeSpan By);

    public void SwitchOn(Delay delay) => throw new NotImplementedException();
}

public class FaultyMessageBus;
