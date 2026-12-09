using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;

namespace ECommerce.Tests;

public sealed class AppServices: ISpecificationPlugin
{
    private SpecificationPluginRegistration? registration;

    public IServiceProvider Services =>
        registration?.AppServices ?? throw new InvalidOperationException("The app has not started yet");

    public HttpMessageHandler Handler() =>
        ((TestServer)Services.GetRequiredService<IServer>()).CreateHandler();

    public void Register(SpecificationPluginRegistration registration) => this.registration = registration;
}
