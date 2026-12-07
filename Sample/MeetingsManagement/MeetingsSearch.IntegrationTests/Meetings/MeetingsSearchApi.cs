using Core.Events;
using Core.Messaging;
using Core.Testing;
using Ogooreck.API;

namespace MeetingsSearch.IntegrationTests.Meetings;

public sealed class MeetingsSearchApi(): ApiSpecification<Program>(
    _ => new TestWebApplicationFactory<Program>(),
    spec => spec.PublishingWith<IEventBus>(async (bus, request, ct) =>
    {
        foreach (var message in request.Messages)
        {
            await bus.Publish(MessageEnvelope.From(message,
                MessageMetadata.Of(MessageContext.Inherit(), new MessageSource.Unrouted())), ct);
        }
    }))
{
    public const string MeetingsUrl = "/api/Meetings";
}
