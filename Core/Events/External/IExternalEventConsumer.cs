namespace Core.Events.External;

public interface IExternalEventConsumer
{
    public Task StartAsync(CancellationToken cancellationToken);
}
