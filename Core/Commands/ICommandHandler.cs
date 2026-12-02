namespace Core.Commands;

public interface ICommandHandler<in TCommand>
{
    public Task Handle(TCommand command, CancellationToken ct);
}
