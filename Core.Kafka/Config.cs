using Confluent.Kafka;
using Core.Kafka.Messaging;
using Core.Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Core.Kafka;

public static class Config
{
    public static IServiceCollection AddKafkaMessageBus(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<KafkaConsumerGroups>? listen = null
    ) =>
        services.AddMessageTransport<KafkaMessageBus>("kafka", transport =>
        {
            var options = KafkaMessageBusOptions.From(configuration);
            var groups = new KafkaConsumerGroups();
            listen?.Invoke(groups);

            transport.TryAddSingleton(sp => new MessageTypeMapper(sp.GetServices<MessageMapping>()));
            transport.TryAddSingleton(sp => new MessageSerializer(sp.GetRequiredService<MessageTypeMapper>()));
            transport
                .AddSingleton(options)
                .AddSingleton(groups)
                .AddSingleton<IProducer<string, byte[]>>(_ =>
                    new ProducerBuilder<string, byte[]>(options.ProducerConfig()).Build());
            foreach (var group in groups.All)
                transport.AddSingleton<IConsumer<string, byte[]>>(_ =>
                    new ConsumerBuilder<string, byte[]>(options.ConsumerConfig(group.Name)).Build());
            transport.AddHostedService(sp => sp.GetRequiredService<KafkaMessageBus>());
        });
}
