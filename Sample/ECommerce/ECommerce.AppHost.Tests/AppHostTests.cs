using System.Net;
using System.Text.Json.Nodes;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace ECommerce.Tests.AppHost;

public abstract class AppHostTests(ECommerceAppHost appHost)
{
    private static readonly TimeSpan HealthyTimeout = TimeSpan.FromMinutes(5);

    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private IEnumerable<IResource> Resources =>
        appHost.App.Services.GetRequiredService<DistributedApplicationModel>().Resources
            .Where(resource => resource is IComputeResource and not IResourceWithParent
                               && !resource.Name.StartsWith("__", StringComparison.Ordinal));

    [Fact]
    public async Task StartingTheAppHostBringsEveryResourceToHealthy()
    {
        var notHealthy = await Task.WhenAll(Resources.Select(WhyNotHealthy));

        notHealthy.OfType<string>().ShouldBeEmpty();
    }

    [Fact]
    public async Task EveryLinkOfTheDashboardOpensItsPage()
    {
        await Task.WhenAll(Resources.Select(WhyNotHealthy));
        var links = Resources
            .SelectMany(resource => resource.Annotations.OfType<ResourceUrlAnnotation>())
            .Where(url => url.DisplayLocation == UrlDisplayLocation.SummaryAndDetails)
            .Select(url => new Uri(url.Url))
            .Where(url => url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps)
            .ToList();
        using var browser = new HttpClient();

        var notOpening = new List<string>();
        foreach (var link in links)
        {
            using var response = await browser.GetAsync(link, ct);
            if (response.StatusCode != HttpStatusCode.OK)
                notOpening.Add($"{link} answered {(int)response.StatusCode}");
        }

        links.ShouldNotBeEmpty();
        notOpening.ShouldBeEmpty();
    }

    [Fact]
    public async Task PgwebLoadsEverySavedQuery()
    {
        await appHost.App.ResourceNotifications.WaitForResourceHealthyAsync("pgweb", ct)
            .WaitAsync(HealthyTimeout, ct);
        using var browser = new HttpClient { BaseAddress = appHost.App.GetEndpoint("pgweb", "http") };

        var savedQueries = JsonNode.Parse(await browser.GetStringAsync("/api/local_queries", ct))!.AsArray()
            .Select(query => query!["id"]!.GetValue<string>())
            .ToList();

        savedQueries.ShouldBe(
            ["correlation-events", "order-views", "purchase-events", "stream-events", "subscription-checkpoints"],
            ignoreOrder: true);
    }

    private async Task<string?> WhyNotHealthy(IResource resource)
    {
        try
        {
            await appHost.App.ResourceNotifications.WaitForResourceHealthyAsync(resource.Name, ct)
                .WaitAsync(HealthyTimeout, ct);
            return null;
        }
        catch (Exception exception) when (exception is TimeoutException or DistributedApplicationException)
        {
            appHost.App.ResourceNotifications.TryGetCurrentState(resource.Name, out var current);
            return $"{resource.Name}: {current?.Snapshot.State?.Text}, exit code {current?.Snapshot.ExitCode}";
        }
    }
}

[Collection(AppHostOnKafkaCollection.Name)]
public class AppHostOnKafkaTests(AppHostOnKafka appHost): AppHostTests(appHost);

[Collection(AppHostOnRabbitMQCollection.Name)]
public class AppHostOnRabbitMQTests(AppHostOnRabbitMQ appHost): AppHostTests(appHost);
