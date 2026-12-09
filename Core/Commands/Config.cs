using Core.Messaging;

namespace Core.Commands;

public static class Config
{
    public static IServiceCollection AddCommandHandler<TCommand, TCommandHandler>(
        this IServiceCollection services
    )
        where TCommand : notnull
        where TCommandHandler : class, ICommandHandler<TCommand>
    {
        services.TryAddTransient<ICommandHandler<TCommand>>(sp => sp.GetRequiredService<TCommandHandler>());

        return services.AddMessageHandler<TCommand, TCommandHandler>();
    }
}
