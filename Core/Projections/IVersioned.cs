namespace Core.Projections;

public interface IVersioned
{
    long Version { get; }
}
