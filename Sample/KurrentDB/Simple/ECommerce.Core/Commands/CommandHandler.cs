using Core.KurrentDB.Serialization;
using Core.OptimisticConcurrency;
using ECommerce.Core.KurrentDB;
using KurrentDB.Client;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Core.Commands;

public static class CommandHandlerExtensions
{
    public static Task<ulong> HandleCreateCommand<TCommand>(KurrentDBClient eventStore,
        KurrentDBSerializer serializer,
        Func<TCommand, object> handle,
        Func<TCommand, string> getId,
        TCommand command,
        CancellationToken ct)
    {
        var entityId = getId(command);
        var @event = handle(command);

        return eventStore.Append(serializer, entityId, @event, ct);
    }

    public static async Task<ulong> HandleUpdateCommand<TCommand, TEntity>(
        KurrentDBClient eventStore,
        KurrentDBSerializer serializer,
        Func<TEntity> getDefault,
        Func<TEntity, object, TEntity> when,
        Func<TCommand, TEntity, object> handle,
        Func<TCommand, string> getId,
        TCommand command,
        ulong expectedVersion,
        CancellationToken ct) where TEntity : notnull
    {
        var id = getId(command);
        var entity = await eventStore.Find(serializer, getDefault, when, id, ct);

        var @event = handle(command, entity);

        return await eventStore.Append(serializer, id, @event, expectedVersion, ct);
    }

    public static IServiceCollection AddCreateCommandHandler<TCommand>(
        this IServiceCollection services,
        Func<TCommand, object> handle,
        Func<TCommand, string> getId,
        Action<ulong>? setNextExpectedVersion = null
    ) =>
        services.AddCreateCommandHandler(_ => handle, getId, setNextExpectedVersion);

    public static IServiceCollection AddCreateCommandHandler<TCommand>(
        this IServiceCollection services,
        Func<IServiceProvider, Func<TCommand, object>> handle,
        Func<TCommand, string> getId
    ) =>
        services
            .AddScoped<Func<TCommand, CancellationToken, ValueTask>>(sp =>
            {
                var eventStore = sp.GetRequiredService<KurrentDBClient>();
                var serializer = sp.GetRequiredService<KurrentDBSerializer>();
                var nextStreamRevisionProvider =
                    sp.GetRequiredService<INextResourceVersionProvider>();

                return async (command, ct) =>
                {
                    var nextRevision = await HandleCreateCommand(eventStore, serializer, handle(sp), getId, command, ct);
                    nextStreamRevisionProvider.TrySet(nextRevision.ToString());
                };
            });

    public static IServiceCollection AddUpdateCommandHandler<TCommand, TEntity>(
        this IServiceCollection services,
        Func<TEntity> getDefault,
        Func<TEntity, object, TEntity> when,
        Func<TCommand, TEntity, object> handle,
        Func<TCommand, string> getId
    ) where TEntity : notnull =>
        services.AddUpdateCommandHandler(getDefault, when, _ => handle, getId);

    public static IServiceCollection AddUpdateCommandHandler<TCommand, TEntity>(
        this IServiceCollection services,
        Func<TEntity> getDefault,
        Func<TEntity, object, TEntity> when,
        Func<IServiceProvider, Func<TCommand, TEntity, object>> handle,
        Func<TCommand, string> getId
    ) where TEntity : notnull =>
        services
            .AddScoped<Func<TCommand, CancellationToken, ValueTask>>(sp =>
            {
                var kurrentDBClient = sp.GetRequiredService<KurrentDBClient>();
                var serializer = sp.GetRequiredService<KurrentDBSerializer>();

                var expectedStreamRevisionProvider =
                    sp.GetRequiredService<IExpectedResourceVersionProvider>();
                var nextStreamRevisionProvider =
                    sp.GetRequiredService<INextResourceVersionProvider>();

                ulong GetExpectedVersion()
                {
                    var value = expectedStreamRevisionProvider.Value;

                    if (string.IsNullOrWhiteSpace(value) || !ulong.TryParse(value, out var expectedRevision))
                        throw new ArgumentNullException("ETag", "Expected version not set");

                    return expectedRevision;
                }

                return async (command, ct) =>
                {
                    var nextRevision = await HandleUpdateCommand(
                        kurrentDBClient,
                        serializer,
                        getDefault,
                        when,
                        handle(sp),
                        getId,
                        command,
                        GetExpectedVersion(),
                        ct
                    );
                    nextStreamRevisionProvider.TrySet(nextRevision.ToString());
                };
            });

    public static IServiceCollection For<TEntity>(
        this IServiceCollection services,
        Func<TEntity> getDefault,
        Func<TEntity, object, TEntity> when,
        Action<CommandHandlersBuilder<TEntity>> setup
    )
        where TEntity : class
    {
        setup(new CommandHandlersBuilder<TEntity>(services, getDefault, when));
        return services;
    }

    public class CommandHandlersBuilder<TEntity>(
        IServiceCollection services,
        Func<TEntity> getDefault,
        Func<TEntity, object, TEntity> when)
        where TEntity : class
    {
        public readonly IServiceCollection services = services;

        public CommandHandlersBuilder<TEntity> AddOn<TCommand>(
            Func<TCommand, object> handle,
            Func<TCommand, string> getId
        )
        {
            services.AddCreateCommandHandler(_ => handle, getId);
            return this;
        }

        public CommandHandlersBuilder<TEntity> AddOn<TCommand>(
            Func<IServiceProvider, Func<TCommand, object>> handle,
            Func<TCommand, string> getId
        )
        {
            services.AddCreateCommandHandler(_ => handle, getId);
            return this;
        }

        public CommandHandlersBuilder<TEntity> UpdateOn<TCommand>(
            Func<TCommand, TEntity, object> handle,
            Func<TCommand, string> getId
        )
        {
            services.AddUpdateCommandHandler(getDefault, when, _ => handle, getId);
            return this;
        }

        public CommandHandlersBuilder<TEntity> UpdateOn<TCommand>(
            Func<IServiceProvider, Func<TCommand, TEntity, object>> handle,
            Func<TCommand, string> getId
        )
        {
            services.AddUpdateCommandHandler(getDefault, when, handle, getId);
            return this;
        }
    }
}
