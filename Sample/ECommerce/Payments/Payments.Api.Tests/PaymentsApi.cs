using Core.Testing;
using Core.Testing.Messaging;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Ogooreck.API;
using Ogooreck.Marten;

namespace Payments.Api.Tests;

public sealed class PaymentsApi: ApiSpecification<Program>
{
    private readonly PaymentsApplicationFactory factory;
    private readonly AppServices appServices;

    public PaymentsApi() : this(new PaymentsApplicationFactory(), new AppServices())
    {
    }

    public static PaymentsApi WithScheduledWorkers() =>
        new(new PaymentsApplicationFactory(scheduledWorkers: true), new AppServices());

    private PaymentsApi(PaymentsApplicationFactory factory, AppServices appServices) : base(
        _ => factory,
        spec => spec.Use(new MartenPlugin()).Use(InMemoryBusPlugin.PublishingThroughTheBus()).Use(appServices))
    {
        this.factory = factory;
        this.appServices = appServices;
    }

    public FakeTimeProvider AppClock => factory.Clock;

    public IServiceProvider Services => appServices.Services;
}

public sealed class AppServices: ISpecificationPlugin
{
    private SpecificationPluginRegistration? registration;

    public IServiceProvider Services =>
        registration?.AppServices ?? throw new InvalidOperationException("The app has not started yet");

    public void Register(SpecificationPluginRegistration registration) => this.registration = registration;
}

public sealed class PaymentsApplicationFactory(bool scheduledWorkers = false, string? workersInterval = null)
    : TestWebApplicationFactory<Program>
{
    public FakeTimeProvider Clock { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Workers:Scheduled", scheduledWorkers.ToString());
        if (workersInterval != null)
            builder.UseSetting("Workers:Interval", workersInterval);
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Clock));
    }
}
