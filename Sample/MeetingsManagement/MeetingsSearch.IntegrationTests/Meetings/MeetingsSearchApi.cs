using Core.Testing;
using Core.Testing.Messaging;
using Ogooreck.API;

namespace MeetingsSearch.IntegrationTests.Meetings;

public sealed class MeetingsSearchApi(): ApiSpecification<Program>(
    _ => new TestWebApplicationFactory<Program>(),
    spec => spec.Use(InMemoryBusPlugin.PublishingTo(MeetingsSearch.Meetings.Config.MeetingsQueue)))
{
    public const string MeetingsUrl = "/api/Meetings";
}
