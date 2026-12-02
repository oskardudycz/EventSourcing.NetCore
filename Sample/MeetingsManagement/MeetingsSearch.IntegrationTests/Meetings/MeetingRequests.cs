using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace MeetingsSearch.IntegrationTests.Meetings;

public static class MeetingRequests
{
    public static TestStep FindMeetings(string name) =>
        Request((client, ctx) => client.GetAsync(
            $"{MeetingsSearchApi.MeetingsUrl}?filter={Uri.EscapeDataString(name)}", ctx.CancellationToken));
}
