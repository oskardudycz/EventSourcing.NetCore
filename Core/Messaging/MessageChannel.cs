namespace Core.Messaging;

public record MessageChannel(string Name, bool OwnedByAnotherModule = false)
{
    public static MessageChannel OfAnotherModule(string name) => new(name, true);
}
