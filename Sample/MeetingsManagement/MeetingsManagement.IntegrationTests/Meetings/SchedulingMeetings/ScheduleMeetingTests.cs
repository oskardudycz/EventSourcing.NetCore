using Xunit;
using static System.Net.HttpStatusCode;
using static MeetingsManagement.IntegrationTests.Meetings.MeetingRequests;
using static Ogooreck.API.ApiSpecification;

namespace MeetingsManagement.IntegrationTests.Meetings.SchedulingMeetings;

public class ScheduleMeetingTests(MeetingsApi api): IClassFixture<MeetingsApi>
{
    private readonly Guid meetingId = Guid.CreateVersion7();
    private const string meetingName = "Event Sourcing Workshop";
    private static readonly DateTime start = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime end = start.AddHours(1);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task SchedulingAMeeting_Succeeds() =>
        api.Given(CreateMeeting(meetingId, meetingName))
            .When(ScheduleMeeting(meetingId, start, end, 1))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingAScheduledMeeting_ShowsItsTimeRange() =>
        api.Given(CreateMeeting(meetingId, meetingName), ScheduleMeeting(meetingId, start, end, 1))
            .When(Eventually(GetMeeting(meetingId)))
            .Then([
                ExpectResponse(OK,
                    Body(new { Id = meetingId, Name = meetingName, Start = start, End = end, Version = 2 }),
                    ETag(WeakETag(2)))
            ], TestContext.Current.CancellationToken);
}
