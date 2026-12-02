using Ogooreck.API;

namespace Warehouse.Api.Tests;

public sealed class WarehouseApi(): ApiSpecification<Program>(
    _ => new WarehouseTestWebApplicationFactory(), spec => spec);
