using Core.Events;
using Core.Messaging;
using Core.Projections;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Core.Marten.ExternalProjections;

public class MartenExternalProjection<TView>(
    IDocumentSession session,
    MartenExternalProjectionIds<TView> ids,
    ILogger<MartenExternalProjection<TView>> logger
): IMessageProcessor
    where TView : class, IVersionedProjection
{
    public string Kind => "projection";

    public string Name => MessageProcessor.NameOf(GetType());

    public bool CanHandle(Type messageType) => ids.Handles(messageType);

    public async Task Handle(IMessageEnvelope[] messages, CancellationToken ct)
    {
        var views = new Dictionary<Guid, TView>();

        foreach (var envelope in messages)
        {
            using var applying = MessageContext.Applying(Kind, Name, envelope);

            var id = ids.Of(envelope.Message);

            if (!views.TryGetValue(id, out var view))
            {
                view = await session.LoadAsync<TView>(id, ct).ConfigureAwait(false) ??
                       (TView)Activator.CreateInstance(typeof(TView), true)!;
                views.Add(id, view);
            }

            var eventLogPosition = envelope.Metadata.Stream().LogPosition;

            if (view.LastProcessedPosition >= eventLogPosition)
                continue;

            view.Apply(envelope.Message);

            view.LastProcessedPosition = eventLogPosition;

            session.Store(view);
        }

        try
        {
            await session.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (Exception martenException)
            when (martenException.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            logger.LogWarning(martenException, "{ViewType} already exists. Ignoring", typeof(TView).Name);
        }
    }
}

public class MartenExternalProjectionIds<TView>
{
    private readonly Dictionary<Type, Func<object, Guid>> ids = new();

    public void Add<TEvent>(Func<TEvent, Guid> getId) where TEvent : notnull =>
        ids.Add(typeof(TEvent), @event => getId((TEvent)@event));

    public bool Handles(Type messageType) => ids.ContainsKey(messageType);

    public Guid Of(object message) => ids[message.GetType()](message);
}

public class MartenCheckpoint
{
    public string Id { get; set; } = null!;

    public ulong? Position { get; set; }

    public DateTime CheckpointedAt { get; set; } = default!;
}

public static class MartenExternalProjectionConfig
{
    public static IServiceCollection Project<TEvent, TView>(this IServiceCollection services,
        Func<TEvent, Guid> getId)
        where TView : class, IVersionedProjection
        where TEvent : notnull
    {
        var ids = services
            .Select(service => service.ImplementationInstance)
            .OfType<MartenExternalProjectionIds<TView>>()
            .SingleOrDefault();

        if (ids == null)
        {
            ids = new MartenExternalProjectionIds<TView>();
            services
                .AddSingleton(ids)
                .AddScoped<IMessageProcessor, MartenExternalProjection<TView>>();
        }

        ids.Add(getId);

        return services;
    }
}
