using Core.Testing;
using Ogooreck.API;

namespace MeetingsManagement.IntegrationTests.Meetings;

public sealed class MeetingsApi(): ApiSpecification<Program>(
    _ => new TestWebApplicationFactory<Program>(), spec => spec);
