extern alias carts;
using Core.Testing;
using Ogooreck.API;

namespace ECommerce.Tests;

public sealed class CartsApi(): ApiSpecification<carts::Program>(
    _ => new TestWebApplicationFactory<carts::Program>(replacesKafka: false), spec => spec);
