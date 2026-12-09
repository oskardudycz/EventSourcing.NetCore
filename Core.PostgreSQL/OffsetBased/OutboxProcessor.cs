using Core.Events;
using Core.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.PostgreSQL.OffsetBased;

public enum ProcessorStart
{
    Beginning,
    End
}

public record ProcessorMessage(
    IMessageEnvelope Envelope,
    NpgsqlConnection Connection,
    NpgsqlTransaction Transaction,
    IServiceProvider Services
);

public record OutboxProcessor(
    string Name,
    IReadOnlyList<Type> MessageTypes,
    Func<ProcessorMessage, CancellationToken, Task> Handle,
    ProcessorStart Start = ProcessorStart.Beginning
)
{
    public static OutboxProcessor Forwarder(string name, params Type[] messageTypes) =>
        new(name, messageTypes, (message, ct) =>
            message.Services.GetRequiredService<IMessageBus>().Publish([message.Envelope.Message], ct));

    public static OutboxProcessor MessageHandlers(string name, params Type[] messageTypes) =>
        new(name, messageTypes, (message, ct) =>
            MessageProcessor.Handle(message.Services, message.Envelope, ct));
}
