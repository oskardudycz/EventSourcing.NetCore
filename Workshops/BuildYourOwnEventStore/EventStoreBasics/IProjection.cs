namespace EventStoreBasics;

public interface IProjection
{
    public Type[] Handles { get; }
    public void Handle(object @event);
}

public abstract class Projection: IProjection
{
    private readonly Dictionary<Type, Action<object>> handlers = new();

    public Type[] Handles => handlers.Keys.ToArray();

    protected void Projects<TEvent>(Action<TEvent> action) =>
        handlers.Add(typeof(TEvent), @event => action((TEvent)@event));

    public void Handle(object @event) =>
        handlers[@event.GetType()](@event);
}
