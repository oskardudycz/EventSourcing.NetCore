using MeetingsManagement.Meetings.CreatingMeeting;
using MeetingsManagement.Meetings.ValueObjects;
using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace MeetingsManagement.IntegrationTests.Meetings;

public static class MeetingRequests
{
    public static TestStep CreateMeeting(Guid meetingId, string name) =>
        Post(MeetingsManagementApi.MeetingsUrl, new CreateMeeting(meetingId, name));

    public static TestStep ScheduleMeeting(Guid meetingId, DateTime start, DateTime end, int version) =>
        Post($"{MeetingsManagementApi.MeetingsUrl}/{meetingId}/schedule",
            DateRange.Create(start, end), new() { Headers = [("If-Match", WeakETag(version))] });

    public static TestStep GetMeeting(Guid meetingId) =>
        Get($"{MeetingsManagementApi.MeetingsUrl}/{meetingId}");
}
