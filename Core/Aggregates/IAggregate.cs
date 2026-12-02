namespace Core.Aggregates;

public interface IAggregate: IProjection
{
    public int Version { get; }

    public object[] DequeueUncommittedEvents();
}

public interface IAggregate<in TEvent>: IAggregate, IProjection<TEvent> where TEvent : class;
