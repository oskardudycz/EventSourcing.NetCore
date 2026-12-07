using System.Diagnostics;
using System.Text;
using Confluent.Kafka;
using Core.Events;
using Core.Events.External;
using Core.Kafka.Events;
using Core.OpenTelemetry;
using Core.OpenTelemetry.Serialization;
using Core.Serialization.SystemTextJson;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using static Core.Extensions.DictionaryExtensions;

namespace Core.Kafka.Producers;

public class KafkaProducer: IExternalEventProducer
{
    public const string TypeId = "__TypeId__";

    private readonly KafkaProducerConfig config;
    private readonly IActivityScope activityScope1;
    private readonly ILogger<KafkaProducer> logger1;
    private readonly IProducer<string, string> producer;
    private bool declared;

    public KafkaProducer(
        IConfiguration configuration,
        IActivityScope activityScope,
        ILogger<KafkaProducer> logger,
        IProducer<string, string>? producer = null
    )
    {
        activityScope1 = activityScope;
        logger1 = logger;
        config = configuration.GetKafkaProducerConfig();
        this.producer = producer ?? new ProducerBuilder<string, string>(config.ProducerConfig).Build();
    }

    // get configuration from appsettings.json

    public Task Publish(IMessageEnvelope @event, CancellationToken token) =>
        Publish(@event, config.Topic, null, token);

    public async Task Publish(IMessageEnvelope @event, string topic, string? key, CancellationToken token)
    {
        var messageType = @event.Message.GetType();

        if (topic != config.Topic)
            throw new InvalidOperationException(
                $"Topic '{topic}' of message type {messageType.FullName} is not declared");

        if (!declared)
        {
            await KafkaTopics.Declare(producer.Handle, [config.Topic]).ConfigureAwait(false);
            declared = true;
        }

        try
        {
            await activityScope1.Run($"{nameof(KafkaProducer)}/{nameof(Publish)}",
                async (_, ct) =>
                {
                    using var cts =
                        new CancellationTokenSource(TimeSpan.FromMilliseconds(config.ProducerTimeoutInMs ?? 10000));

                    await producer.ProduceAsync(topic,
                        new Message<string, string>
                        {
                            Key = key!,
                            // serialize event to message Value
                            Value = @event.ToJson(new PropagationContextJsonConverter(), new NoMessageSourceJsonConverter()),
                            Headers = new Headers { { TypeId, Encoding.UTF8.GetBytes(messageType.Name) } }
                        }, cts.Token).ConfigureAwait(false);
                },
                new StartActivityOptions
                {
                    Tags = Merge(
                        TelemetryTags.Messaging.Kafka.ProducerTags(
                            topic,
                            topic,
                            key
                        ),
                        new Dictionary<string, object?>
                        {
                            { TelemetryTags.EventHandling.Event, messageType }
                        }),
                    Kind = ActivityKind.Producer
                },
                token
            ).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            logger1.LogError("Error producing Kafka message: {Message} {StackTrace}", e.Message, e.StackTrace);
            throw;
        }
    }
}
