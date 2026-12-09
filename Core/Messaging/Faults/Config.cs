namespace Core.Messaging.Faults;

public static class Config
{
    public const string Transport = "faulty-message-bus-transport";

    public static IServiceCollection AddMessageFaults(this IServiceCollection services, MessageFaults faults)
    {
        if (services.Any(service => service.ServiceType == typeof(FaultyMessageBus)))
            return services.Replace(ServiceDescriptor.Singleton(faults));

        var transport = services.Last(service => service.ServiceType == typeof(IMessageBus));

        services
            .AddSingleton(faults)
            .AddSingleton(sp => new FaultyMessageBus(
                sp.GetRequiredKeyedService<IMessageBus>(Transport),
                sp.GetRequiredService<MessageFaults>()))
            .RemoveAll<IMessageBus>()
            .RemoveAll<IEventBus>()
            .RemoveAll<ICommandBus>()
            .AddKeyedSingleton<IMessageBus>(Transport, (sp, _) => (IMessageBus)Resolve(sp, transport))
            .AddSingleton<IMessageBus>(sp => sp.GetRequiredService<FaultyMessageBus>())
            .AddSingleton<IEventBus>(sp => sp.GetRequiredService<FaultyMessageBus>())
            .AddSingleton<ICommandBus>(sp => sp.GetRequiredService<FaultyMessageBus>());

        var handlers = services.Where(service => service.ServiceType == typeof(MessageHandler)).ToList();
        foreach (var descriptor in handlers)
        {
            var handler = (MessageHandler)descriptor.ImplementationInstance!;
            services.Remove(descriptor);
            services.AddSingleton(handler with
            {
                Handle = async (sp, envelope, ct) =>
                {
                    await sp.GetRequiredService<FaultyMessageBus>().HoldWhenSlow(envelope, ct).ConfigureAwait(false);
                    await handler.Handle(sp, envelope, ct).ConfigureAwait(false);
                }
            });
        }

        return services;
    }

    private static object Resolve(IServiceProvider sp, ServiceDescriptor descriptor) =>
        descriptor.ImplementationInstance
        ?? descriptor.ImplementationFactory?.Invoke(sp)
        ?? ActivatorUtilities.GetServiceOrCreateInstance(sp, descriptor.ImplementationType!);
}
