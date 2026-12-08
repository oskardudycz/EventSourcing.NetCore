using Core.Ids;
using Core.Testing;
using Core.Testing.Messaging;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;

namespace Orders.Api.Tests;

public sealed class OrdersApi(): ApiSpecification<Program>(
    _ => new TestWebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        builder.ConfigureTestServices(services =>
            services.AddSingleton<IIdGenerator, OrderIds>().AddSingleton(Time.Clock))),
    spec => spec.Use(EventStore.Marten).Use(InMemoryBusPlugin.PublishingTo(OrdersMessaging.ShoppingCartsExternal)));
