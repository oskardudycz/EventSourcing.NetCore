using Core.Testing;
using Ogooreck.API;
using Ogooreck.Marten;

namespace MeetingsManagement.IntegrationTests.Meetings;

public static class EventStore
{
    public static readonly MartenPlugin Marten = new();
}

public sealed class MeetingsApi(): ApiSpecification<Program>(
    _ => new TestWebApplicationFactory<Program>(), spec => spec.Use(EventStore.Marten));
