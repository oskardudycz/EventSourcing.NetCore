using Core.Messaging;
using ECommerce.Workshop;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace ECommerce.Tests.Workshop;

public static class WorkshopRequests
{
    public const string DeveloperTools = "/developer-tools";

    public static TestStep DeveloperToolsPage(Guid? customerId = null) =>
        Get(DeveloperTools, AsCustomer(customerId));

    public static TestStep SwitchFault(string id, bool on) =>
        Post($"{DeveloperTools}/faults/{id}", OnForm(on));

    public static TestStep SwitchTwoConsumersPerQueue(bool on) =>
        Post($"{DeveloperTools}/two-consumers-per-queue", OnForm(on));

    public static TestStep SwitchTheSlowView(bool on, Guid? customerId = null) =>
        Post($"{DeveloperTools}/slow-view", OnForm(on), AsCustomer(customerId));

    public static TestStep LogInAsNamedCustomer(string name) =>
        Post("/shop/named-customers/login", new FormUrlEncodedContent([new("name", name)]));

    public static TestStep PublishMessage(string type, object payload, params (string Name, string Value)[] ids) =>
        Post("/messages", new { type, payload }, new RequestOptions { Headers = [.. ids] });

    public static TestStep TheWorkshopRuns(ShopApps shop, string? scenario) =>
        Action(_ =>
        {
            foreach (var services in new[]
                     {
                         shop.Carts.Services, shop.Orders.Services, shop.Payments.Services, shop.Shipments.Services
                     })
                services.GetRequiredService<WorkshopScenario>().Runs(scenario == null
                    ? null
                    : Scenarios.Named(scenario, services.GetRequiredService<FaultTimings>()));
            return Task.CompletedTask;
        });

    public static (string, string) CorrelationId(string value) => (MessageContext.CorrelationId, value);

    public static (string, string) CausationId(string value) => (MessageContext.CausationId, value);

    public static (string, string) CustomerId(string value) => (MessageContext.CustomerId, value);

    private static FormUrlEncodedContent OnForm(bool on) =>
        new([new("on", on.ToString().ToLowerInvariant())]);

    private static RequestOptions AsCustomer(Guid? customerId) =>
        new() { Headers = customerId is { } id ? [("Cookie", $"customer={id}:Ida")] : [] };
}
