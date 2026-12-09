using Core.ElasticSearch.Repository;
using Core.Events;
using Core.Messaging;
using Core.Queries;
using MeetingsSearch.Meetings.CreatingMeeting;
using MeetingsSearch.Meetings.SearchingMeetings;
using Microsoft.Extensions.DependencyInjection;

namespace MeetingsSearch.Meetings;

public static class Config
{
    public const string MeetingCreatedTypeName = "meetings.meeting_created:v1";

    public static IServiceCollection AddMeeting(this IServiceCollection services) =>
        services
            .AddScoped<IElasticSearchRepository<Meeting>, ElasticSearchRepository<Meeting>>()
            .AddSingleton(new MessageMapping().Register<MeetingCreated>(MeetingCreatedTypeName))
            .AddEventHandler<MeetingCreated, HandleMeetingCreated>()
            .AddQueryHandler<SearchMeetings, IReadOnlyCollection<Meeting>, HandleSearchMeetings>();
}
