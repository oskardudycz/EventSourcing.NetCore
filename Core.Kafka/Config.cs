using Confluent.Kafka;
using Core.Kafka.Messaging;
using Core.Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Core.Kafka;

public static class Config
{
    public static IServiceCollection AddKafkaMessageBus(this IServiceCollection services, IConfiguration configuration) =>
        services.AddMessageTransport<KafkaMessageBus>("kafka", transport =>
        {
            var options = KafkaMessageBusOptions.From(configuration);
            var subscribed = transport.Select(service => service.ImplementationInstance)
                .OfType<MessageSubscription>()
                .Select(subscription => subscription.Queue)
                .ToHashSet();
            var groups = transport.Select(service => service.ImplementationInstance)
                .OfType<MessageQueue>()
                .Where(queue => subscribed.Contains(queue.Name))
                .ToList();

            transport.TryAddSingleton(sp => new MessageTypeMapper(sp.GetServices<MessageMapping>()));
            transport.TryAddSingleton(sp => new MessageSerializer(sp.GetRequiredService<MessageTypeMapper>()));
            transport
                .AddSingleton(options)
                .AddSingleton(new KafkaConsumerGroups(groups))
                .AddSingleton<IProducer<string, byte[]>>(_ =>
                    new ProducerBuilder<string, byte[]>(options.ProducerConfig()).Build());
            foreach (var group in groups)
                transport.AddSingleton<IConsumer<string, byte[]>>(_ =>
                    new ConsumerBuilder<string, byte[]>(options.ConsumerConfig(group.Name)).Build());
            transport.AddHostedService(sp => sp.GetRequiredService<KafkaMessageBus>());
        });
}
