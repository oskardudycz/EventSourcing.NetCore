using Core.Marten.Subscriptions.Faults;
using Core.Messaging;
using Core.Messaging.Faults;
using Marten;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Orders.OrderStatuses;
using Payments.Sandbox;
using Shipments.Sandbox;

namespace ECommerce.Workshop;

public static class Config
{
    public static IServiceCollection AddWorkshop(this IServiceCollection services, IConfiguration configuration)
    {
        var timings = new FaultTimings(
            configuration.GetValue("Workshop:StockReservedDelay", TimeSpan.FromSeconds(20)),
            configuration.GetValue("Workshop:SlowSend", TimeSpan.FromSeconds(30)),
            configuration.GetValue("Workshop:SlowWrite", TimeSpan.FromSeconds(10))
        );
        var name = configuration["Workshop:Scenario"];
        var scenario = string.IsNullOrWhiteSpace(name) ? null : Scenarios.Named(name.Trim(), timings);

        services
            .AddSingleton(timings)
            .AddMessageFaults(new MessageFaults(TimeProvider.System))
            .AddSubscriptionFaults(new SubscriptionFaults(TimeProvider.System))
            .AddSingleton<SequenceGaps>()
            .AddSingleton(sp =>
            {
                if (scenario != null)
                    sp.GetRequiredService<ILogger<WorkshopScenario>>()
                        .LogInformation("Workshop scenario '{Scenario}' runs", scenario.Name);

                return new WorkshopScenario(
                    scenario,
                    sp.GetRequiredService<MessageFaults>(),
                    sp.GetRequiredService<SubscriptionFaults>(),
                    sp.GetService<SandboxPaymentGateway>(),
                    sp.GetService<SandboxWarehouse>(),
                    sp.GetService<DatabaseFaults>()
                );
            });

        if (configuration.GetValue("Workers:Scheduled", true))
            services.AddHostedService(sp => sp.GetRequiredService<SequenceGaps>());

        return services;
    }

    public static IServiceCollection AddOrderStatusDatabaseFaults(this IServiceCollection services) =>
        services.AddSingleton(sp =>
        {
            var store = sp.GetRequiredService<IDocumentStore>();
            store.Storage.Database.EnsureStorageExistsAsync(typeof(OrderStatusDocument)).AsTask().GetAwaiter().GetResult();

            return new DatabaseFaults(
                sp.GetRequiredService<NpgsqlDataSource>(),
                store.Options.Schema.For<OrderStatusDocument>()
            );
        });

    public static IEndpointRouteBuilder MapWorkshop(this IEndpointRouteBuilder endpoints)
    {
        endpoints.ServiceProvider.GetRequiredService<WorkshopScenario>();

        var workshop = endpoints.MapGroup("/workshop").ExcludeFromDescription();

        workshop.MapGet("/state", (WorkshopScenario running, FaultTimings timings, SubscriptionFaults faults,
                IServiceProvider services, Guid? customerId) =>
            WorkshopState.Of(running, services.GetService<IConsumersPerQueue>(),
                customerId is { } customer && faults.IsOn(Scenarios.SlowOrderStatuses(customer.ToString(),
                    timings.SlowWrite))));

        workshop.MapPost("/faults/{id}", (WorkshopScenario running, string id, bool on) =>
        {
            try
            {
                if (on)
                    running.SwitchOn(id);
                else
                    running.SwitchOff(id);
                return Results.NoContent();
            }
            catch (KeyNotFoundException unknown)
            {
                return Results.NotFound(unknown.Message);
            }
        });

        workshop.MapPost("/slow-view/{customerId:guid}", (WorkshopScenario running, FaultTimings timings,
            SubscriptionFaults faults, Guid customerId, bool on) =>
        {
            if (!running.OffersTheSlowView)
                return Results.NotFound("The running scenario offers no slow view");

            var slowView = Scenarios.SlowOrderStatuses(customerId.ToString(), timings.SlowWrite);
            if (on)
                faults.SwitchOn(slowView);
            else
                faults.SwitchOff(slowView);
            return Results.NoContent();
        });

        workshop.MapPost("/two-consumers-per-queue", async (WorkshopScenario running, IServiceProvider services,
            bool on, CancellationToken ct) =>
        {
            if (TwoConsumersPerQueue(running, services.GetService<IConsumersPerQueue>()) is not { } consumers)
                return Results.NotFound("The running scenario and bus offer no second consumer per queue");

            await consumers.SwitchConsumersPerQueue(on ? 2 : 1, ct);
            return Results.NoContent();
        });

        return endpoints;
    }

    internal static IConsumersPerQueue? TwoConsumersPerQueue(WorkshopScenario running, IConsumersPerQueue? bus) =>
        running.OffersTwoConsumersPerQueue && bus is { SupportsMoreThanOne: true } ? bus : null;
}

public record WorkshopState(
    string? Scenario,
    IReadOnlyList<WorkshopScenario.LiveSwitch> Switches,
    bool OffersTheSlowView,
    bool OffersTwoConsumersPerQueue,
    bool TwoConsumersPerQueueOn,
    bool SlowViewOn
)
{
    public static WorkshopState Of(WorkshopScenario running, IConsumersPerQueue? bus, bool slowViewOn)
    {
        var consumers = Config.TwoConsumersPerQueue(running, bus);

        return new WorkshopState(
            running.Scenario?.Name,
            running.Switches(),
            running.OffersTheSlowView,
            consumers != null,
            consumers?.ConsumersPerQueue == 2,
            slowViewOn
        );
    }
}
