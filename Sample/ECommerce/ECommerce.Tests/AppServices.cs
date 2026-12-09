using System.Diagnostics;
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
        new TraceContextHandler(((TestServer)Services.GetRequiredService<IServer>()).CreateHandler());

    public void Register(SpecificationPluginRegistration registration) => this.registration = registration;
}

public sealed class TraceContextHandler(HttpMessageHandler inner): DelegatingHandler(inner)
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (!request.Headers.Contains("traceparent"))
            DistributedContextPropagator.Current.Inject(Activity.Current, request,
                (carrier, name, value) => ((HttpRequestMessage)carrier!).Headers.TryAddWithoutValidation(name, value));

        return base.SendAsync(request, ct);
    }
}
