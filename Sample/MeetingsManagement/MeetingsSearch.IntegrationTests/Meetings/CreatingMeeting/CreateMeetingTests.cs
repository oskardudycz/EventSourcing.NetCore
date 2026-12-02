using MeetingsSearch.Meetings.CreatingMeeting;
using Xunit;
using static System.Net.HttpStatusCode;
using static MeetingsSearch.IntegrationTests.Meetings.MeetingRequests;
using static Ogooreck.API.ApiSpecification;

namespace MeetingsSearch.IntegrationTests.Meetings.CreatingMeeting;

public class CreateMeetingTests(MeetingsSearchApi api)
{
    private readonly Guid meetingId = Guid.CreateVersion7();
    private readonly string meetingName = $"Event Sourcing Workshop {Guid.CreateVersion7():N}";

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task FindingACreatedMeeting_ReturnsItsName() =>
        api.Given(Publish(new MeetingCreated(meetingId, meetingName)))
            .When(Eventually(FindMeetings($"\"{meetingName}\"")))
            .Then([
                ExpectResponse(OK, Body(new[] { new { Id = meetingId, Name = meetingName } }))
            ], TestContext.Current.CancellationToken);
}
