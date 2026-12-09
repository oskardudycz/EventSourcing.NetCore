using Core.Messaging;

namespace Core.Events;

public static class Config
{
    public static IServiceCollection AddEventHandler<TEvent, TEventHandler>(
        this IServiceCollection services
    )
        where TEvent : notnull
        where TEventHandler : class, IEventHandler<TEvent> =>
        services.AddMessageHandler<TEvent, TEventHandler>();

    public static IServiceCollection AddEventHandler<TEvent>(
        this IServiceCollection services,
        Func<IServiceProvider, TEvent, CancellationToken, Task> handler
    ) where TEvent : notnull =>
        services.AddMessageHandler(handler);

    public static IServiceCollection AddEventHandler<TEvent>(
        this IServiceCollection services,
        Func<TEvent, CancellationToken, Task> handler
    ) where TEvent : notnull =>
        services.AddMessageHandler(handler);
}
