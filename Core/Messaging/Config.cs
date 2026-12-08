namespace Core.Messaging;

public static class Config
{
    private const string BusSetting = "Messaging:Bus";
    private static readonly string[] AllowedBuses = ["in-memory", "kafka", "rabbitmq"];

    public static IServiceCollection AddMessageTransport<TBus>(
        this IServiceCollection services,
        string name,
        Action<IServiceCollection>? register = null
    ) where TBus : class, IMessageBus, IEventBus, ICommandBus =>
        services.AddSingleton(new MessageTransport(name, typeof(TBus), register));

    public static IServiceCollection AddMessageBus(this IServiceCollection services, IConfiguration configuration)
    {
        var name = configuration[BusSetting] ?? "kafka";

        if (!AllowedBuses.Contains(name))
            throw new InvalidOperationException(
                $"{BusSetting} '{name}' is not one of the allowed values: {string.Join(", ", AllowedBuses)}");

        var transport = name == "in-memory"
            ? new MessageTransport(name, typeof(InMemoryMessageBus))
            : services
                  .Select(service => service.ImplementationInstance)
                  .OfType<MessageTransport>()
                  .FirstOrDefault(registered => registered.Name == name)
              ?? throw new InvalidOperationException(
                  $"{BusSetting} '{name}' needs its transport, which the app did not register");

        transport.Register?.Invoke(services);
        if (name == "in-memory")
            services.TryAddSingleton(InMemoryMessageBusOptions.From(configuration));

        return services
            .AddSingleton(transport.BusType)
            .AddSingleton(sp => (IMessageBus)sp.GetRequiredService(transport.BusType))
            .AddSingleton(sp => (IEventBus)sp.GetRequiredService(transport.BusType))
            .AddSingleton(sp => (ICommandBus)sp.GetRequiredService(transport.BusType));
    }

    public static IServiceCollection Subscribe<TMessage, THandler>(this IServiceCollection services)
        where TMessage : notnull
        where THandler : class =>
        services.Subscribe<TMessage, THandler>(null);

    public static IServiceCollection Subscribe<TMessage>(
        this IServiceCollection services,
        Func<TMessage, CancellationToken, Task> handle
    ) where TMessage : notnull =>
        services.Subscribe(null, handle);

    public static IServiceCollection Subscribe<TMessage, THandler>(this IServiceCollection services, string? queue)
        where TMessage : notnull
        where THandler : class
    {
        services.TryAddTransient<THandler>();

        return services.AddSingleton(
            new MessageSubscription(queue, typeof(TMessage), MessageProcessor.NameOf(typeof(THandler)),
                HandlerOf<TMessage, THandler>())
        );
    }

    public static IServiceCollection Subscribe<TMessage>(
        this IServiceCollection services,
        string? queue,
        Func<TMessage, CancellationToken, Task> handle
    ) where TMessage : notnull =>
        services.AddSingleton(
            MessageSubscription.Of<TMessage>(queue, MessageProcessor.NameOf(typeof(Core.Events.EventHandler<TMessage>)),
                (_, message, ct) => handle(message, ct))
        );

    private static Func<IServiceProvider, IMessageEnvelope, CancellationToken, Task> HandlerOf<TMessage, THandler>()
        where TMessage : notnull
        where THandler : class =>
        typeof(THandler) switch
        {
            var type when typeof(IEventHandler<MessageEnvelope<TMessage>>).IsAssignableFrom(type) =>
                (provider, envelope, ct) =>
                    ((IEventHandler<MessageEnvelope<TMessage>>)provider.GetRequiredService<THandler>())
                    .Handle((MessageEnvelope<TMessage>)envelope, ct),
            var type when typeof(IEventHandler<TMessage>).IsAssignableFrom(type) =>
                (provider, envelope, ct) =>
                    ((IEventHandler<TMessage>)provider.GetRequiredService<THandler>())
                    .Handle((TMessage)envelope.Message, ct),
            var type when typeof(ICommandHandler<TMessage>).IsAssignableFrom(type) =>
                (provider, envelope, ct) =>
                    ((ICommandHandler<TMessage>)provider.GetRequiredService<THandler>())
                    .Handle((TMessage)envelope.Message, ct),
            _ => throw new ArgumentException(
                $"{typeof(THandler).FullName} handles neither {typeof(TMessage).FullName} nor its envelope")
        };
}
