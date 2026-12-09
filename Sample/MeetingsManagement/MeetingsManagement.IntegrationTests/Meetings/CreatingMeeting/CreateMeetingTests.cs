using Xunit;
using static System.Net.HttpStatusCode;
using static MeetingsManagement.IntegrationTests.Meetings.MeetingRequests;
using static Ogooreck.API.ApiSpecification;

namespace MeetingsManagement.IntegrationTests.Meetings.CreatingMeeting;

public class CreateMeetingTests(MeetingsApi api)
{
    private readonly Guid meetingId = Guid.CreateVersion7();
    private const string MeetingName = "Event Sourcing Workshop";

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task CreatingAMeeting_ReturnsItsLocation() =>
        api.Given()
            .When(CreateMeeting(meetingId, MeetingName))
            .Then([
                ExpectResponse(Created,
                    Location($"{MeetingsManagementApi.MeetingsUrl}/{meetingId}"),
                    ETag(WeakETag(1)))
            ], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task CreatingAMeeting_PublishesThatTheMeetingWasCreated() =>
        api.Given()
            .When(CreateMeeting(meetingId, MeetingName))
            .Then([
                ExpectPublished(new MeetingsManagement.Meetings.Messaging.MeetingCreated(
                    meetingId, MeetingName, api.Now.UtcDateTime))
            ], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingACreatedMeeting_ShowsItsName() =>
        api.Given(CreateMeeting(meetingId, MeetingName))
            .When(GetMeeting(meetingId))
            .Then([
                ExpectResponse(OK,
                    Body(new { Id = meetingId, Name = MeetingName, Version = 1 }),
                    ETag(WeakETag(1)))
            ], TestContext.Current.CancellationToken);
}
