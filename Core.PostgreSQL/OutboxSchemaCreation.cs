using Microsoft.Extensions.Hosting;
using Npgsql;

namespace Core.PostgreSQL;

public class OutboxSchemaCreation(NpgsqlDataSource dataSource, OutboxTable table, bool withProcessors): IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) =>
        table.Create(dataSource, withProcessors, cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
