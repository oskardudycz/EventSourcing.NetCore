namespace Core.Commands;

public interface IAsyncCommandBus
{
    public Task Schedule<TCommand>(TCommand command, CancellationToken ct = default) where TCommand : notnull;
}

