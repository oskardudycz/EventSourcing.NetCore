using Ogooreck.API;
using Ogooreck.Marten;

namespace Helpdesk.Api.Tests;

public static class EventStore
{
    public static readonly MartenPlugin Marten = new();
}

public sealed class HelpdeskApi(): ApiSpecification<Program>(spec => spec.Use(EventStore.Marten));
