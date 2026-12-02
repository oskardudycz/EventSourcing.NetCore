using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace MeetingsSearch.IntegrationTests.Meetings;

public static class MeetingRequests
{
    public static TestStep FindMeetings(string name) =>
        Get(MeetingsSearchApi.MeetingsUrl, new() { Query = new { filter = name } });
}
