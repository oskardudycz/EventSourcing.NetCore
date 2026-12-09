namespace Core.Messaging;

public interface IConsumersPerQueue
{
    int ConsumersPerQueue { get; }

    bool SupportsMoreThanOne => true;

    Task SwitchConsumersPerQueue(int count, CancellationToken ct);
}
