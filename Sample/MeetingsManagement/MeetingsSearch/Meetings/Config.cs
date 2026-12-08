using Core.Messaging;
using Core.ElasticSearch.Repository;
using Core.Queries;
using MeetingsSearch.Meetings.CreatingMeeting;
using MeetingsSearch.Meetings.SearchingMeetings;
using Microsoft.Extensions.DependencyInjection;

namespace MeetingsSearch.Meetings;

public static class Config
{
    public const string MeetingsQueue = "meetings_search-meetings-external";
    public const string MeetingCreatedTypeName = "meetings.meeting_created:v1";

    public static IServiceCollection AddMeeting(this IServiceCollection services) =>
        services
            .AddScoped<IElasticSearchRepository<Meeting>, ElasticSearchRepository<Meeting>>()
            .AddSingleton(new MessageMapping().Register<MeetingCreated>(MeetingCreatedTypeName))
            .AddSingleton(new MessageQueue(MeetingsQueue, "meetings-external", "#"))
            .Subscribe<MeetingCreated, HandleMeetingCreated>(MeetingsQueue)
            .AddQueryHandler<SearchMeetings, IReadOnlyCollection<Meeting>, HandleSearchMeetings>();
}
