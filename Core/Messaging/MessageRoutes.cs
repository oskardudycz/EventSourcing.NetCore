namespace Core.Messaging;

public class MessageRoutes
{
    private readonly List<Registration> registrations = [];

    internal IReadOnlyList<Registration> Registrations => registrations;

    public MessageRoutes Route<TMessage>(Func<TMessage, RoutingTarget?> route) =>
        Register<TMessage>(message => ToRoute(route(message)));

    public MessageRoutes Route(Func<object, bool> selector, Func<object, RoutingTarget?> route)
    {
        registrations.Add(new Registration(selector, message => ToRoute(route(message))));
        return this;
    }

    public MessageRoutes RouteTarget<TMessage>(Func<TMessage, string?> target) =>
        Register<TMessage>(message => new Resolved(target(message), null));

    public MessageRoutes RouteTarget(Func<object, bool> selector, string target)
    {
        registrations.Add(new Registration(selector, _ => new Resolved(target, null)));
        return this;
    }

    public MessageRoutes RouteKey<TMessage>(Func<TMessage, object?> key) =>
        Register<TMessage>(message => new Resolved(null, key(message)?.ToString()));

    public static Func<object, bool> InNamespace(string @namespace) =>
        message =>
        {
            var messageNamespace = message.GetType().Namespace ?? "";
            return messageNamespace == @namespace || messageNamespace.StartsWith(@namespace + ".");
        };

    private MessageRoutes Register<TMessage>(Func<TMessage, Resolved> route)
    {
        registrations.Add(new Registration(message => message is TMessage, message => route((TMessage)message)));
        return this;
    }

    private static Resolved ToRoute(RoutingTarget? routed) =>
        routed != null ? new Resolved(routed.Target, routed.Key) : Resolved.None;

    internal record Registration(Func<object, bool> Matches, Func<object, Resolved> Route);

    internal record Resolved(string? Target, string? Key)
    {
        public static readonly Resolved None = new(null, null);
    }
}
