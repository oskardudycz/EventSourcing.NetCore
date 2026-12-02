using Core.Testing;
using Ogooreck.API;

namespace Tickets.Api.Tests;

public sealed class TicketsApi(): ApiSpecification<Program>(
    _ => new TestWebApplicationFactory<Program>(), spec => spec.Use(EventStore.Marten));
