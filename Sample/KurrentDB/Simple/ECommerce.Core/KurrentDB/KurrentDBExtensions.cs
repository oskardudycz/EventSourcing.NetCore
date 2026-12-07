using Core.Exceptions;
using Core.KurrentDB.Serialization;
using KurrentDB.Client;

namespace ECommerce.Core.KurrentDB;

public static class KurrentDBExtensions
{
    public static async Task<TEntity> Find<TEntity>(
        this KurrentDBClient eventStore,
        KurrentDBSerializer serializer,
        Func<TEntity> getDefault,
        Func<TEntity, object, TEntity> when,
        string id,
        CancellationToken cancellationToken)
    {
        var readResult = eventStore.ReadStreamAsync(
            Direction.Forwards,
            id,
            StreamPosition.Start,
            cancellationToken: cancellationToken
        );

        if (await readResult.ReadState == ReadState.StreamNotFound)
            throw AggregateNotFoundException.For<TEntity>(id);

        var result = getDefault();
        await foreach (var @event in readResult)
            result = when(result, serializer.Deserialize(@event)!);

        return result;
    }

    public static async Task<List<object>> ReadStream(
        this KurrentDBClient eventStore,
        KurrentDBSerializer serializer,
        string id,
        CancellationToken cancellationToken)
    {
        var readResult = eventStore.ReadStreamAsync(
            Direction.Forwards,
            id,
            StreamPosition.Start,
            cancellationToken: cancellationToken
        );

        if (await readResult.ReadState == ReadState.StreamNotFound)
            return [];

        var result = new List<object>();
        await foreach (var @event in readResult)
            result.Add(serializer.Deserialize(@event)!);

        return result;
    }

    public static async Task<ulong> Append(
        this KurrentDBClient eventStore,
        KurrentDBSerializer serializer,
        string id,
        object @event,
        CancellationToken cancellationToken
    )

    {
        var result = await eventStore.AppendToStreamAsync(
            id,
            StreamState.NoStream,
            [serializer.ToEventData(@event)],
            cancellationToken: cancellationToken
        );
        return (ulong)result.NextExpectedStreamState.ToInt64();
    }


    public static async Task<ulong> Append(
        this KurrentDBClient eventStore,
        KurrentDBSerializer serializer,
        string id,
        object @event,
        ulong expectedRevision,
        CancellationToken cancellationToken
    )
    {
        var result = await eventStore.AppendToStreamAsync(
            id,
            expectedRevision,
            [serializer.ToEventData(@event)],
            cancellationToken: cancellationToken
        );

        return (ulong)result.NextExpectedStreamState.ToInt64();
    }
}
