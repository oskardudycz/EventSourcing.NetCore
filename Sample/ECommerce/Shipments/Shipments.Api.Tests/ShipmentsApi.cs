using Core.Testing;
using Ogooreck.API;

namespace Shipments.Api.Tests;

public sealed class ShipmentsApi: ApiSpecification<Program>
{
    public ShipmentsApi() : this(new TestWebApplicationFactory<Program>()) { }

    private ShipmentsApi(TestWebApplicationFactory<Program> app) : base(_ => app, spec => spec) =>
        App = app;

    public TestWebApplicationFactory<Program> App { get; }
}
