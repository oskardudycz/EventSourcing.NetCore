using Core.Testing;
using Core.Testing.Messaging;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Ogooreck.Marten;
using Orders.Api.Payments;

namespace Orders.Api.Tests;

public sealed class OrdersApi: ApiSpecification<Program>
{
    private readonly AppServices appServices;

    public OrdersApi() : this(new OrdersApplicationFactory(), new AppServices())
    {
    }

    public static OrdersApi WithScheduledWorkers(TimeProvider clock) =>
        new(new OrdersApplicationFactory(clock, scheduledWorkers: true), new AppServices());

    public static OrdersApi WithPayments(HttpMessageHandler payments) =>
        new(new OrdersApplicationFactory(TimeProvider.System, payments: payments), new AppServices());

    public static OrdersApi NotWaitingFor(string subscription) =>
        new(new OrdersApplicationFactory(), new AppServices(), new MartenPlugin().NotWaitingFor(subscription));

    private OrdersApi(OrdersApplicationFactory factory, AppServices appServices, MartenPlugin? marten = null) : base(
        _ => factory,
        spec => spec.Use(marten ?? new MartenPlugin())
            .Use(InMemoryBusPlugin.ReceivingFromOtherModules())
            .Use(appServices)) =>
        this.appServices = appServices;

    public IServiceProvider Services => appServices.Services;
}

public sealed class AppServices: ISpecificationPlugin
{
    private SpecificationPluginRegistration? registration;

    public IServiceProvider Services =>
        registration?.AppServices ?? throw new InvalidOperationException("The app has not started yet");

    public void Register(SpecificationPluginRegistration registration) => this.registration = registration;
}

public sealed class OrdersApplicationFactory(
    TimeProvider clock,
    bool scheduledWorkers = false,
    string? workersInterval = null,
    HttpMessageHandler? payments = null
): TestWebApplicationFactory<Program>
{
    public OrdersApplicationFactory() : this(Time.Clock)
    {
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Workers:Scheduled", scheduledWorkers.ToString());
        if (workersInterval != null)
            builder.UseSetting("Workers:Interval", workersInterval);
        builder.ConfigureTestServices(services => services.AddSingleton(clock));
        if (payments == null)
            return;
        builder.UseSetting("Payments:Retry:InitialInterval", "00:00:00.010");
        builder.ConfigureTestServices(services =>
            services.AddHttpClient<PaymentsClient>().ConfigurePrimaryHttpMessageHandler(() => payments));
    }
}
