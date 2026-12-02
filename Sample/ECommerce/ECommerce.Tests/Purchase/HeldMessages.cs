using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace ECommerce.Tests.Purchase;

public static class HeldMessages
{
    public static TestStep TheMessageIsDelayed(FaultyMessageBus faultyBus) =>
        Action(_ => throw new NotImplementedException());
}
