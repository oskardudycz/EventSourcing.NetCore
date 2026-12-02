namespace Core.Projections;

public interface IProjection
{
    public void Apply(object @event);
}

public interface IProjection<in TEvent>: IProjection where TEvent : class
{
    public void Apply(TEvent @event);

    void IProjection.Apply(object @event)
    {
        if (@event is TEvent typedEvent)
            Apply(typedEvent);
    }
}

public interface ITrackLastProcessedPosition
{
    public ulong LastProcessedPosition { get; set; }
}

public interface IVersionedProjection: IProjection, ITrackLastProcessedPosition;
