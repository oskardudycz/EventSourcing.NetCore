using System.Collections.Concurrent;
using Core.Ids;
using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace Orders.Api.Tests;

public class OrderIds: IIdGenerator
{
    private static readonly ConcurrentQueue<Guid> NextIds = new();

    public TestStep NextIs(Guid orderId) =>
        Action(_ =>
        {
            NextIds.Enqueue(orderId);
            return Task.CompletedTask;
        });

    public Guid New() => NextIds.TryDequeue(out var orderId) ? orderId : Guid.CreateVersion7();
}
