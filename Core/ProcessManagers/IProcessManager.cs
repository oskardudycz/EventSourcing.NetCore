namespace Core.ProcessManagers;

public interface IProcessManager: IProcessManager<Guid>;

public interface IProcessManager<out T>: IProjection
{
    public T Id { get; }
    public int Version { get; }

    public EventOrCommand[] DequeuePendingMessages();
}
