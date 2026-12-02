using Ogooreck.Marten;

namespace PointOfSales.Api.Tests;

public static class EventStore
{
    public static readonly MartenPlugin Marten = new();
}

public sealed class PointOfSalesApi(): ApiSpecification<Program>(spec => spec.Use(EventStore.Marten));
