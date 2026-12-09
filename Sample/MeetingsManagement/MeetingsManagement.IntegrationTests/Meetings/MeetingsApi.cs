using Core.Testing;
using Core.Testing.Messaging;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Ogooreck.API;
using Ogooreck.Marten;

namespace MeetingsManagement.IntegrationTests.Meetings;

public static class EventStore
{
    public static readonly MartenPlugin Marten = new();
}

public sealed class MeetingsApi: ApiSpecification<Program>
{
    private readonly MeetingsApplicationFactory factory;

    public MeetingsApi() : this(new MeetingsApplicationFactory())
    {
    }

    private MeetingsApi(MeetingsApplicationFactory factory) : base(
        _ => factory, spec => spec.Use(EventStore.Marten).Use(InMemoryBusPlugin.PublishingThroughTheBus())) =>
        this.factory = factory;

    public DateTimeOffset Now => factory.Clock.GetUtcNow();
}

public sealed class MeetingsApplicationFactory: TestWebApplicationFactory<Program>
{
    public FakeTimeProvider Clock { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Clock));
    }
}
