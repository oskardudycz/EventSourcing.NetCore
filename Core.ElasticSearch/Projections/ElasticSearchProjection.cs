using Core.ElasticSearch.Indices;
using Core.Events;
using Core.Messaging;
using Core.Projections;
using Elastic.Clients.Elasticsearch;
using Microsoft.Extensions.DependencyInjection;

namespace Core.ElasticSearch.Projections;

public class ElasticSearchProjection<TView>(
    ElasticsearchClient elasticClient,
    ElasticSearchProjectionIds<TView> ids
): IMessageProcessor
    where TView : class, IProjection
{
    public string Kind => "projection";

    public string Name => MessageProcessor.NameOf(GetType());

    public bool CanHandle(Type messageType) => ids.Handles(messageType);

    public async Task Handle(IMessageEnvelope[] messages, CancellationToken ct)
    {
        var indexName = IndexNameMapper.ToIndexName<TView>();

        foreach (var envelope in messages)
        {
            using var applying = MessageContext.Applying(Kind, Name, envelope);

            var id = ids.Of(envelope.Message);

            var entity = (await elasticClient.GetAsync<TView>(id, i => i.Index(indexName), ct).ConfigureAwait(false))?.Source ??
                         (TView)Activator.CreateInstance(typeof(TView), true)!;

            entity.Apply(envelope);

            await elasticClient.IndexAsync(
                entity,
                i => i.Index(indexName).Id(id).VersionType(VersionType.External).Version((long)envelope.Metadata.Stream().StreamPosition),
                ct
            ).ConfigureAwait(false);
        }
    }
}

public class ElasticSearchProjectionIds<TView>
{
    private readonly Dictionary<Type, Func<object, string>> ids = new();

    public void Add<TEvent>(Func<TEvent, string> getId) where TEvent : notnull =>
        ids.Add(typeof(TEvent), @event => getId((TEvent)@event));

    public bool Handles(Type messageType) => ids.ContainsKey(messageType);

    public string Of(object message) => ids[message.GetType()](message);
}

public static class ElasticSearchProjectionConfig
{
    public static IServiceCollection Project<TEvent, TView>(this IServiceCollection services,
        Func<TEvent, string> getId)
        where TView : class, IProjection
        where TEvent : notnull
    {
        var ids = services
            .Select(service => service.ImplementationInstance)
            .OfType<ElasticSearchProjectionIds<TView>>()
            .SingleOrDefault();

        if (ids == null)
        {
            ids = new ElasticSearchProjectionIds<TView>();
            services
                .AddSingleton(ids)
                .AddScoped<IMessageProcessor, ElasticSearchProjection<TView>>();
        }

        ids.Add(getId);

        return services;
    }
}
