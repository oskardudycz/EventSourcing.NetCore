namespace IntroductionToEventSourcing.BusinessLogic.Slimmed.Mixed;

public interface IAggregate
{
    public Guid Id { get; }

    public void Evolve(object @event) { }
}
