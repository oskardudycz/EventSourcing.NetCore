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
        if (transport.BusType.IsAssignableTo(typeof(IConsumersPerQueue)))
            services.AddSingleton(sp => (IConsumersPerQueue)sp.GetRequiredService(transport.BusType));

        return services
            .AddSingleton(transport.BusType)
            .AddSingleton(sp => (IMessageBus)sp.GetRequiredService(transport.BusType))
            .AddSingleton(sp => (IEventBus)sp.GetRequiredService(transport.BusType))
            .AddSingleton(sp => (ICommandBus)sp.GetRequiredService(transport.BusType));
    }

    public static IServiceCollection AddMessageHandler<TMessage, THandler>(this IServiceCollection services)
        where TMessage : notnull
        where THandler : class
    {
        services.TryAddTransient<THandler>();

        return services.AddSingleton(
            MessageHandler.Of(MessageProcessor.NameOf(typeof(THandler)), HandlerOf<TMessage, THandler>())
        );
    }

    public static IServiceCollection AddMessageHandler<TMessage>(
        this IServiceCollection services,
        Func<IServiceProvider, TMessage, CancellationToken, Task> handle
    ) where TMessage : notnull =>
        services.AddSingleton(
            MessageHandler.Of(MessageProcessor.NameOf(typeof(Core.Events.EventHandler<TMessage>)), handle)
        );

    public static IServiceCollection AddMessageHandler<TMessage>(
        this IServiceCollection services,
        Func<TMessage, CancellationToken, Task> handle
    ) where TMessage : notnull =>
        services.AddMessageHandler<TMessage>((_, message, ct) => handle(message, ct));

    private static Func<IServiceProvider, TMessage, CancellationToken, Task> HandlerOf<TMessage, THandler>()
        where TMessage : notnull
        where THandler : class =>
        typeof(THandler) switch
        {
            var type when typeof(IEventHandler<TMessage>).IsAssignableFrom(type) =>
                (provider, message, ct) =>
                    ((IEventHandler<TMessage>)provider.GetRequiredService<THandler>()).Handle(message, ct),
            var type when typeof(ICommandHandler<TMessage>).IsAssignableFrom(type) =>
                (provider, message, ct) =>
                    ((ICommandHandler<TMessage>)provider.GetRequiredService<THandler>()).Handle(message, ct),
            _ => throw new ArgumentException(
                $"{typeof(THandler).FullName} does not handle {typeof(TMessage).FullName}")
        };
}
