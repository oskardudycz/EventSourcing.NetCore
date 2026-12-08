using Core.Messaging;

namespace Core.Events;

public static class Config
{
    public static IServiceCollection AddEventHandler<TEvent, TEventHandler>(
        this IServiceCollection services
    )
        where TEvent : notnull
        where TEventHandler : class, IEventHandler<TEvent>
    {
        services.TryAddTransient<TEventHandler>();

        return services.AddSingleton(MessageSubscription.Of<TEvent>(
            null,
            MessageProcessor.NameOf(typeof(TEventHandler)),
            (sp, @event, ct) => sp.GetRequiredService<TEventHandler>().Handle(@event, ct)
        ));
    }

    public static IServiceCollection AddEventHandler<TEvent>(
        this IServiceCollection services,
        Func<IServiceProvider, TEvent, CancellationToken, Task> handler
    ) where TEvent : notnull =>
        services.AddSingleton(
            MessageSubscription.Of(null, MessageProcessor.NameOf(typeof(EventHandler<TEvent>)), handler)
        );

    public static IServiceCollection AddEventHandler<TEvent>(
        this IServiceCollection services,
        Func<TEvent, CancellationToken, Task> handler
    ) where TEvent : notnull =>
        services.Subscribe(handler);
}
