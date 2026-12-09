using Core.Events;

namespace Core.KurrentDB;

public record KurrentDBStreams(string Prefix = "")
{
    public string IdOf<TStream>(Guid id) => Prefix + StreamNameMapper.ToStreamId<TStream>(id);
}
