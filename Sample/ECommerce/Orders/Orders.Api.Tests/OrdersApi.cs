using Core.Testing;
using Ogooreck.API;

namespace Orders.Api.Tests;

public sealed class OrdersApi(): ApiSpecification<Program>(
    _ => new TestWebApplicationFactory<Program>(), spec => spec.Use(EventStore.Marten));
