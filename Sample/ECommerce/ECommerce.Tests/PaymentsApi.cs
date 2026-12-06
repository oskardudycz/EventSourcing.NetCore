extern alias payments;
using Core.Testing;
using Ogooreck.API;

namespace ECommerce.Tests;

public sealed class PaymentsApi(): ApiSpecification<payments::Program>(
    _ => new TestWebApplicationFactory<payments::Program>(replacesKafka: false), spec => spec);
