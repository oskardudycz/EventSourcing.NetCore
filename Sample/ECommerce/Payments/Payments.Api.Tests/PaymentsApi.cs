using Core.Testing;
using Ogooreck.API;

namespace Payments.Api.Tests;

public sealed class PaymentsApi(): ApiSpecification<Program>(
    _ => new TestWebApplicationFactory<Program>(), spec => spec.Use(EventStore.Marten));
