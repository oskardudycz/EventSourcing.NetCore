namespace Core.Messaging;

public class MessageRouter(IEnumerable<MessageRoutes> messageRoutes)
{
    private readonly IReadOnlyList<MessageRoutes.Registration> registrations =
        messageRoutes.SelectMany(routes => routes.Registrations).ToList();

    public RoutingTarget RouteFor(object message)
    {
        string? target = null;
        string? key = null;

        foreach (var registration in registrations)
        {
            if (target != null && key != null)
                break;

            if (!registration.Matches(message))
                continue;

            var route = RouteOf(registration, message);
            target ??= route.Target;
            key ??= route.Key;
        }

        return new RoutingTarget(target, key);
    }

    public RoutingTarget DeclaredRouteFor(object message, IReadOnlySet<string> declaredChannels)
    {
        var route = RouteFor(message);

        if (route.Target == null)
            throw new InvalidOperationException($"No route for message type {message.GetType().FullName}");

        if (!declaredChannels.Contains(route.Target))
            throw new InvalidOperationException(
                $"Channel '{route.Target}' of message type {message.GetType().FullName} is not declared");

        return route;
    }

    private static MessageRoutes.Resolved RouteOf(MessageRoutes.Registration registration, object message)
    {
        try
        {
            return registration.Route(message);
        }
        catch (Exception exception)
        {
            throw new ArgumentException(
                $"Message {message.GetType().Name} can't be routed: {exception.Message}", exception);
        }
    }
}
