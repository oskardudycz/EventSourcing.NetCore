using System.Text.Json.Nodes;
using Confluent.Kafka;
using Core.Events;
using Core.Kafka.Events;
using Core.Kafka.Producers;
using Core.OpenTelemetry;
using Core.Testing.Fixtures;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace Core.Kafka.Tests;

public record TestEvent(string SomeValue, int AndAnother);

public class KafkaProducerTests(KafkaContainerFixture kafka)
{
    private readonly string id = Guid.CreateVersion7().ToString("N");

    private readonly IConfiguration kafkaConfig = new ConfigurationBuilder()
        .AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                { "KafkaProducer:ProducerConfig:BootstrapServers", kafka.BootstrapServers },
                { "KafkaProducer:Topic", "MeetingsManagement" },
            }
        )
        .Build();

    private readonly IMessageEnvelope eventEnvelope = MessageEnvelope.From(new TestEvent("test", 123));

    [Fact]
    [Trait("Category", "SkipCI")]
    public async Task TaskShouldProduceMessage()
    {
        var kafkaProducer = new KafkaProducer(kafkaConfig, new ActivityScope(), new Logger<KafkaProducer>(LoggerFactory.Create(_ => { })));

        var exception = await Record.ExceptionAsync(async () =>
            await kafkaProducer.Publish(eventEnvelope, CancellationToken.None)
        );
        exception.ShouldBeNull();
    }

    [Fact]
    public async Task BrokerDoesNotCreateATopicThatAProducerSendsToWithoutDeclaringIt()
    {
        var undeclared = $"undeclared-{id}";
        using var producer = new ProducerBuilder<string, string>(
            new ProducerConfig { BootstrapServers = kafka.BootstrapServers, MessageTimeoutMs = 3000 }
        ).Build();

        await Should.ThrowAsync<ProduceException<string, string>>(() =>
            producer.ProduceAsync(undeclared, new Message<string, string> { Key = "key", Value = "" })
        );

        TopicsNamed(undeclared).ShouldBeEmpty();
    }

    [Fact]
    public async Task PublishToAnUndeclaredChannelFailsAndCreatesNoTopic()
    {
        var undeclared = $"undeclared-{id}";
        var producer = ProducerTo($"declared-{id}");

        var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
            producer.Publish(eventEnvelope, undeclared, null, CancellationToken.None)
        );

        exception.Message.ShouldContain(undeclared);
        TopicsNamed(undeclared).ShouldBeEmpty();
    }

    [Fact]
    public async Task PublishedMessageIsKeyedByTheEntityIdAndCarriesItsTypeInAHeader()
    {
        var topic = $"orders-{id}";
        var producer = ProducerTo(topic);

        await producer.Publish(eventEnvelope, topic, "ecommerce.order.1", CancellationToken.None);

        var record = SingleRecordOf(topic);
        record.Message.Key.ShouldBe("ecommerce.order.1");
        record.TypeName().ShouldBe(nameof(TestEvent));
    }

    [Fact]
    public async Task PublishedMessageCarriesNoSourceInItsValue()
    {
        var topic = $"orders-{id}";
        var producer = ProducerTo(topic);

        await producer.Publish(eventEnvelope, topic, "ecommerce.order.1", CancellationToken.None);

        var value = JsonNode.Parse(SingleRecordOf(topic).Message.Value).ShouldNotBeNull();
        value["Metadata"].ShouldNotBeNull()["MessageId"]!.GetValue<string>().ShouldBe(eventEnvelope.Metadata.MessageId);
        value["Metadata"]!["Source"].ShouldBeNull();
    }

    private KafkaProducer ProducerTo(string topic) =>
        new(
            new ConfigurationBuilder()
                .AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        { "KafkaProducer:ProducerConfig:BootstrapServers", kafka.BootstrapServers },
                        { "KafkaProducer:Topic", topic },
                    }
                )
                .Build(),
            new ActivityScope(),
            new Logger<KafkaProducer>(LoggerFactory.Create(_ => { }))
        );

    private string[] TopicsNamed(string name)
    {
        using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = kafka.BootstrapServers })
            .Build();

        return admin.GetMetadata(TimeSpan.FromSeconds(10)).Topics
            .Select(topic => topic.Topic)
            .Where(topic => topic == name)
            .ToArray();
    }

    private ConsumeResult<string, string> SingleRecordOf(string topic)
    {
        using var consumer = new ConsumerBuilder<string, string>(
            new ConsumerConfig
            {
                BootstrapServers = kafka.BootstrapServers,
                GroupId = $"reader-{id}",
                AutoOffsetReset = AutoOffsetReset.Earliest
            }
        ).Build();
        consumer.Subscribe(topic);

        var record = consumer.Consume(TimeSpan.FromSeconds(30));
        consumer.Close();

        record.ShouldNotBeNull($"A record on {topic}");
        return record;
    }
}
