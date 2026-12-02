using System.Net.Http.Headers;
using System.Net.Http.Json;
using MeetingsManagement.Meetings.CreatingMeeting;
using MeetingsManagement.Meetings.ValueObjects;
using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace MeetingsManagement.IntegrationTests.Meetings;

public static class MeetingRequests
{
    public static TestStep CreateMeeting(Guid meetingId, string name) =>
        Request((client, ctx) => client.PostAsJsonAsync(MeetingsManagementApi.MeetingsUrl,
            new CreateMeeting(meetingId, name), ctx.CancellationToken));

    public static TestStep ScheduleMeeting(Guid meetingId, DateTime start, DateTime end, int version) =>
        Request((client, ctx) =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post,
                $"{MeetingsManagementApi.MeetingsUrl}/{meetingId}/schedule")
            {
                Content = JsonContent.Create(DateRange.Create(start, end))
            };
            request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(WeakETag(version)));
            return client.SendAsync(request, ctx.CancellationToken);
        });

    public static TestStep GetMeeting(Guid meetingId) =>
        Request((client, ctx) => client.GetAsync(
            $"{MeetingsManagementApi.MeetingsUrl}/{meetingId}", ctx.CancellationToken));
}
