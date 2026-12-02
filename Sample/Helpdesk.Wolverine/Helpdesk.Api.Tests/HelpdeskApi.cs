using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;
using Ogooreck.API;
using Ogooreck.Marten;
using Ogooreck.Wolverine;
using Wolverine;

namespace Helpdesk.Api.Tests;

public static class Plugins
{
    public static readonly WolverinePlugin Wolverine = new();
    public static readonly MartenPlugin Marten = new();
}

public sealed class HelpdeskApi(): ApiSpecification<Program>(
    factory => factory.WithWebHostBuilder(builder => builder
        .UseEnvironment(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? DefaultEnvironment)
        .ConfigureServices(services => services.DisableAllExternalWolverineTransports())),
    spec => spec.Use(Plugins.Wolverine).Use(Plugins.Marten))
{
#if DEBUG
    private static readonly string DefaultEnvironment = Environments.Development;
#else
    private static readonly string DefaultEnvironment = Environments.Production;
#endif
}
