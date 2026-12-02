using Xunit;
using static System.Net.HttpStatusCode;
using static MeetingsManagement.IntegrationTests.Meetings.MeetingRequests;
using static Ogooreck.API.ApiSpecification;

namespace MeetingsManagement.IntegrationTests.Meetings.CreatingMeeting;

public class CreateMeetingTests(MeetingsApi api): IClassFixture<MeetingsApi>
{
    private readonly Guid meetingId = Guid.CreateVersion7();
    private const string meetingName = "Event Sourcing Workshop";

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task CreatingAMeeting_ReturnsItsLocation() =>
        api.Given()
            .When(CreateMeeting(meetingId, meetingName))
            .Then([
                ExpectResponse(Created,
                    Location($"{MeetingsManagementApi.MeetingsUrl}/{meetingId}"),
                    ETag(WeakETag(1)))
            ], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingACreatedMeeting_ShowsItsName() =>
        api.Given(CreateMeeting(meetingId, meetingName))
            .When(Eventually(GetMeeting(meetingId)))
            .Then([
                ExpectResponse(OK,
                    Body(new { Id = meetingId, Name = meetingName, Version = 1 }),
                    ETag(WeakETag(1)))
            ], TestContext.Current.CancellationToken);
}
