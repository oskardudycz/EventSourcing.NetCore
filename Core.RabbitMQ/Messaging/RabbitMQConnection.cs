using RabbitMQ.Client;

namespace Core.RabbitMQ.Messaging;

public sealed class RabbitMQConnection(RabbitMQMessageBusOptions options)
{
    private IConnection? connection;

    public IConnection Connection =>
        connection ?? throw new InvalidOperationException("The RabbitMQ connection opens when the message bus starts");

    public async Task Open(CancellationToken ct) =>
        connection ??= await new ConnectionFactory
        {
            Uri = options.ConnectionString,
            TracingOptions = new ConnectionTracingOptions { Propagator = new TraceContextRemoval() }
        }
            .CreateConnectionAsync(ct).ConfigureAwait(false);
}
