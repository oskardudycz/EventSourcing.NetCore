using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Ogooreck.API;

namespace Core.Testing.Messaging;

public sealed class BusTestApp<TEntryPoint>(IServiceCollection services): WebApplicationFactory<TEntryPoint>
    where TEntryPoint : class
{
    public static ApiSpecification<TEntryPoint> Specification(IServiceCollection services) =>
        ApiSpecification.For<TEntryPoint>(_ => new BusTestApp<TEntryPoint>(services));

    protected override IHostBuilder CreateHostBuilder() =>
        new HostBuilder()
            .ConfigureWebHost(web => web.UseTestServer().Configure(_ => { }))
            .ConfigureServices(app =>
            {
                foreach (var service in services)
                    app.Add(service);
            });
}

public sealed class AppServices: ISpecificationPlugin
{
    private SpecificationPluginRegistration? registration;

    public IServiceProvider Services =>
        registration?.AppServices ?? throw new InvalidOperationException("The specification has not used this plugin");

    public void Register(SpecificationPluginRegistration registration) =>
        this.registration = registration;
}
