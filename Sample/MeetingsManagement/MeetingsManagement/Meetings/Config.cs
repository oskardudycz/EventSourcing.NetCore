using Core.Messaging;
using Core.Events;
using Core.Commands;
using Core.Marten.Repository;
using Core.Queries;
using JasperFx.Events;
using JasperFx.Events.Projections;
using Marten;
using MeetingsManagement.Meetings.CreatingMeeting;
using MeetingsManagement.Meetings.GettingMeeting;
using MeetingsManagement.Meetings.SchedulingMeeting;
using Microsoft.Extensions.DependencyInjection;

namespace MeetingsManagement.Meetings;

public static class Config
{
    public const string External = "meetings-external";
    public const string MeetingCreatedTypeName = "meetings.meeting_created:v1";

    public static IServiceCollection AddMeeting(this IServiceCollection services) =>
        services
            .AddMartenRepository<Meeting>()
            .AddCommandHandler<CreateMeeting, HandleCreateMeeting>()
            .AddCommandHandler<ScheduleMeeting, HandleScheduleMeeting>()
            .AddQueryHandler<GetMeeting, MeetingView?, HandleGetMeeting>()
            .AddSingleton(new MessageMapping().Register<MeetingCreated>(MeetingCreatedTypeName))
            .AddSingleton(new MessageChannel(External))
            .AddSingleton(new MessageRoutes()
                .RouteTarget<MeetingCreated>(_ => External)
                .RouteKey<MeetingCreated>(meeting => meeting.MeetingId))
            .AddEventHandler<MeetingCreated>((sp, meeting, ct) =>
                sp.GetRequiredService<IMessageBus>().Publish([meeting], ct));

    public static void ConfigureMarten(StoreOptions options)
    {
        options.Projections.Snapshot<Meeting>(SnapshotLifecycle.Inline);
        options.Projections.Add(new MeetingViewProjection(), ProjectionLifecycle.Inline);
        options.Events.StreamIdentity = StreamIdentity.AsGuid;
    }
}
