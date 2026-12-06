extern alias shipments;
using Core.Testing;
using Ogooreck.API;

namespace ECommerce.Tests;

public sealed class ShipmentsApi(): ApiSpecification<shipments::Program>(
    _ => new TestWebApplicationFactory<shipments::Program>(replacesKafka: false), spec => spec);
