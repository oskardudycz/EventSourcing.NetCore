extern alias orders;
using Core.Testing;
using Ogooreck.API;

namespace ECommerce.Tests;

public sealed class OrdersApi(): ApiSpecification<orders::Program>(
    _ => new TestWebApplicationFactory<orders::Program>(bus: "kafka"), spec => spec);
