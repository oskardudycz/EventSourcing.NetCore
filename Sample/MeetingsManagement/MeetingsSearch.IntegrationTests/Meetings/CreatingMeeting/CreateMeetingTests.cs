using Core.Events;
using Core.OpenTelemetry;
using Core.Testing;
using MeetingsSearch.Meetings.CreatingMeeting;
using Ogooreck.API;
using Xunit;
using static System.Net.HttpStatusCode;
using static MeetingsSearch.IntegrationTests.Meetings.MeetingRequests;
using static Ogooreck.API.ApiSpecification;

namespace MeetingsSearch.IntegrationTests.Meetings.CreatingMeeting;

public class CreateMeetingTests(TestWebApplicationFactory<Program> fixture):
    IClassFixture<TestWebApplicationFactory<Program>>, IDisposable
{
    private readonly Guid meetingId = Guid.CreateVersion7();
    private readonly string meetingName = $"Event Sourcing Workshop {Guid.CreateVersion7():N}";
    private readonly ApiSpecification<Program> api = For<Program>(_ => fixture)
        .PublishingWith<IEventBus>(async (bus, request, ct) =>
        {
            foreach (var message in request.Messages)
            {
                await bus.Publish(EventEnvelope.From(message,
                    new EventMetadata(Guid.CreateVersion7().ToString(), 1, 2,
                        TelemetryPropagator.GetPropagationContext())), ct);
            }
        });

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task FindingACreatedMeeting_ReturnsItsName() =>
        api.Given(Publish(new MeetingCreated(meetingId, meetingName)))
            .When(Eventually(FindMeetings($"\"{meetingName}\"")))
            .Then([
                ExpectResponse(OK, Body(new[] { new { Id = meetingId, Name = meetingName } }))
            ], TestContext.Current.CancellationToken);

    public void Dispose() => api.Dispose();
}
