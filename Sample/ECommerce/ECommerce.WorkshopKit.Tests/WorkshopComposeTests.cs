using System.Text.Json.Nodes;
using Shouldly;
using Xunit;

namespace ECommerce.WorkshopKit.Tests;

[CollectionDefinition(Name)]
public class WorkshopContainers
{
    public const string Name = "Workshop containers";
}

public abstract class WorkshopOnCompose(IReadOnlyDictionary<string, string> settings): IAsyncLifetime
{
    public WorkshopPorts Ports { get; } = WorkshopPorts.Free();

    public DockerCompose Compose { get; private set; } = null!;

    public RunningWorkshop Workshop => new(Ports);

    public async ValueTask InitializeAsync()
    {
        var environment = new Dictionary<string, string>(Ports.Environment())
        {
            ["ECOMMERCE_IMAGE_TAG"] = RunningWorkshop.LocalImageTag
        };
        foreach (var (name, value) in settings)
            environment[name] = value;

        Compose = new DockerCompose($"workshop-tests-{Guid.NewGuid():N}", environment);
        await Compose.Up(["--profile", "workshop"], "--build", "--pull", "never");
    }

    public async ValueTask DisposeAsync() =>
        await Compose.Down("--profile", "workshop");
}

public sealed class WorkshopOnKafka(): WorkshopOnCompose(
    new Dictionary<string, string> { ["WORKSHOP_SCENARIO"] = "delivery-guarantees" });

public sealed class WorkshopOnRabbitMQ(): WorkshopOnCompose(
    new Dictionary<string, string> { ["MESSAGING_BUS"] = "rabbitmq" });

[Trait("Category", "SkipCI")]
[Collection(WorkshopContainers.Name)]
public class WorkshopComposeOnKafkaTests(WorkshopOnKafka workshop): IClassFixture<WorkshopOnKafka>
{
    private readonly WorkshopPorts ports = workshop.Ports;

    [Fact]
    public async Task ScenarioSetWhenStarting_RunsWithItsFaultsOnAndTheShopperShopsInIt()
    {
        await RunningWorkshop.AwaitAnswering(new Uri(ports.ShopUrl, "/shop/login"));

        (await workshop.Workshop.DeveloperToolsPage())
            .ShouldSatisfyAllConditions(
                page => page.ShouldContain("delivery-guarantees"),
                page => page.ShouldContain("The warehouse&#x27;s stock check fails for Eva"),
                page => page.ShouldContain("Switch off"));
        await RunningWorkshop.Retrying(
            async () => (await workshop.Compose.Logs("shopper"))
                .ShouldContain("The shopper starts shopping with the customers of scenario delivery-guarantees"),
            TimeSpan.FromMinutes(2));
    }

    [Fact]
    public async Task ShopAndEveryBrowserTool_Answer()
    {
        await RunningWorkshop.AwaitAnswering(new Uri(ports.ShopUrl, "/shop/login"));
        await RunningWorkshop.AwaitAnswering(ports.GrafanaUrl);
        await RunningWorkshop.AwaitAnswering(ports.EventCatalogUrl);
        await RunningWorkshop.AwaitAnswering(new Uri(ports.EventCatalogUrl, "/architecture"));
        await RunningWorkshop.AwaitAnswering(ports.KafbatUIUrl);
        await RunningWorkshop.AwaitAnswering(ports.PgwebUrl);
    }

    [Fact]
    public async Task Purchase_GoesThroughKafka()
    {
        await RunningWorkshop.AwaitAnswering(new Uri(ports.ShopUrl, "/shop/login"));
        await RunningWorkshop.AwaitAnswering(ports.KafbatUIUrl);

        await workshop.Workshop.BuysShoesAndWaitsForTheOrder();

        await RunningWorkshop.Retrying(async () =>
        {
            var topics = await workshop.Workshop.KafkaTopics();
            topics.ShouldContain("payments-responses");
            topics.ShouldContain("shipments-requests");
        }, TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task PostgreSQLUISavedQueries_ShowAPurchaseAndCannotWrite()
    {
        await RunningWorkshop.AwaitAnswering(new Uri(ports.ShopUrl, "/shop/login"));
        await RunningWorkshop.AwaitAnswering(ports.PgwebUrl);
        await workshop.Workshop.BuysShoesAndWaitsForTheOrder();

        var savedQueries = await workshop.Workshop.SavedQueries();
        savedQueries.ShouldBe(
            ["correlation-events", "order-views", "purchase-events", "stream-events", "subscription-checkpoints"],
            ignoreOrder: true);
        foreach (var query in savedQueries)
            (await workshop.Workshop.RunSavedQuery(query))["rows"]!.AsArray().Count
                .ShouldBePositive($"rows of the saved query {query}");
        (await workshop.Workshop.RunQuery("create table attendee_notes(note text)"))["error"]!.GetValue<string>()
            .ShouldContain("not allowed in read-only mode");
    }
}

[Trait("Category", "SkipCI")]
[Collection(WorkshopContainers.Name)]
public class WorkshopComposeOnRabbitMQTests(WorkshopOnRabbitMQ workshop): IClassFixture<WorkshopOnRabbitMQ>
{
    private readonly WorkshopPorts ports = workshop.Ports;

    [Fact]
    public async Task Purchase_GoesThroughRabbitMQAndItsManagementUIShowsTheQueues()
    {
        await RunningWorkshop.AwaitAnswering(new Uri(ports.ShopUrl, "/shop/login"));
        await RunningWorkshop.AwaitAnswering(ports.RabbitMQManagementUrl);

        await workshop.Workshop.BuysShoesAndWaitsForTheOrder();

        (await workshop.Workshop.RabbitMQQueues()).ShouldContain("orders-payments-responses");
        (await workshop.Workshop.RabbitMQQueues()).ShouldContain("shipments-requests");
    }

    [Fact]
    public async Task ShopAndEveryBrowserTool_AnswerWithBothBrokerUIs()
    {
        await RunningWorkshop.AwaitAnswering(new Uri(ports.ShopUrl, "/shop/login"));
        await RunningWorkshop.AwaitAnswering(ports.GrafanaUrl);
        await RunningWorkshop.AwaitAnswering(ports.EventCatalogUrl);
        await RunningWorkshop.AwaitAnswering(ports.KafbatUIUrl);
        await RunningWorkshop.AwaitAnswering(ports.RabbitMQManagementUrl);
        await RunningWorkshop.AwaitAnswering(ports.PgwebUrl);
    }
}

public class WorkshopComposeConfigTests
{
    private static readonly string[] Apps = ["carts", "orders", "payments", "shipments"];

    [Fact]
    public async Task TagSetInTheEnvFile_IsTheImageTheWorkshopPulls()
    {
        var ct = TestContext.Current.CancellationToken;
        var envFile = Path.Combine(Path.GetTempPath(), $"workshop-{Guid.NewGuid():N}.env");
        await File.WriteAllTextAsync(envFile,
            (await File.ReadAllTextAsync(KitFolder.PathOf("docker", ".env"), ct))
            .Replace("ECOMMERCE_IMAGE_TAG=latest", "ECOMMERCE_IMAGE_TAG=0123abc"), ct);

        try
        {
            var services = (await DockerCompose.Config(new Dictionary<string, string>(),
                "--env-file", envFile, "--profile", "workshop"))["services"]!;

            foreach (var image in RunningWorkshop.Images)
                services[image]!["image"]!.GetValue<string>().ShouldBe($"{RunningWorkshop.ImagePrefix}{image}:0123abc");
        }
        finally
        {
            File.Delete(envFile);
        }
    }

    [Fact]
    public async Task ScenarioSetWhenStarting_ReachesEveryApp()
    {
        var services = (await DockerCompose.Config(
            new Dictionary<string, string> { ["WORKSHOP_SCENARIO"] = "tools" }, "--profile", "workshop"))["services"]!;

        foreach (var app in Apps)
            EnvironmentOf(services, app)["Workshop__Scenario"]!.GetValue<string>().ShouldBe("tools", app);
    }

    [Fact]
    public async Task Carts_KnowsTheAddressOfEveryAppForDeveloperTools()
    {
        var services = (await DockerCompose.Config(new Dictionary<string, string>(), "--profile", "workshop"))["services"]!;

        var environment = EnvironmentOf(services, "carts");
        foreach (var app in Apps)
            environment[$"Workshop__Apps__{app}"]!.GetValue<string>().ShouldBe($"http://{app}:8080", app);
    }

    [Fact]
    public async Task ScenarioSetWhenStarting_ReachesTheShopper()
    {
        var services = (await DockerCompose.Config(
            new Dictionary<string, string> { ["WORKSHOP_SCENARIO"] = "tools" }, "--profile", "workshop"))["services"]!;

        var environment = EnvironmentOf(services, "shopper");
        environment["Workshop__Scenario"]!.GetValue<string>().ShouldBe("tools");
        environment["Shop__Url"]!.GetValue<string>().ShouldBe("http://gateway:8080");
    }

    [Fact]
    public async Task WithoutAScenario_TheAppsGetAnEmptyScenarioSetting()
    {
        var services = (await DockerCompose.Config(new Dictionary<string, string>(), "--profile", "workshop"))["services"]!;

        foreach (var app in Apps)
            EnvironmentOf(services, app)["Workshop__Scenario"]!.GetValue<string>().ShouldBeEmpty(app);
    }

    [Fact]
    public async Task BothWorkshopProfiles_StartTheMcpServersForAgents()
    {
        foreach (var profile in (string[])["workshop", "workshop-services"])
        {
            var services = (await DockerCompose.Config(new Dictionary<string, string>(), "--profile", profile))["services"]!.AsObject();

            foreach (var mcp in (string[])["grafana-mcp", "postgres-agent-role", "postgres-mcp", "postgres-mcp-bridge", "kafbat-mcp-bridge", "rabbitmq-mcp"])
                services.ContainsKey(mcp).ShouldBeTrue($"{mcp} in the profile {profile}");
            EnvironmentOf(services, "kafbat-ui")["MCP_ENABLED"]!.GetValue<string>().ShouldBe("true");
        }
    }

    [Fact]
    public async Task RabbitMQMcpServer_RunsInAPublishedImageWithThePackagesReleasedByAFixedDate()
    {
        var rabbitMQMcp = (await DockerCompose.Config(new Dictionary<string, string>(), "--profile", "workshop"))["services"]!["rabbitmq-mcp"]!.AsObject();

        rabbitMQMcp.ContainsKey("build").ShouldBeFalse();
        rabbitMQMcp["image"]!.GetValue<string>().ShouldBe("supercorp/supergateway:4.2.4-uvx");
        rabbitMQMcp["command"]![1]!.GetValue<string>().ShouldBe("uvx --exclude-newer 2026-11-28 amq-mcp-server-rabbitmq==4.0.0");
    }

    [Fact]
    public async Task WithoutAFixedTag_TheWorkshopPullsTheLatestImages()
    {
        var services = (await DockerCompose.Config(new Dictionary<string, string>(), "--profile", "workshop"))["services"]!;

        foreach (var image in RunningWorkshop.Images)
            services[image]!["image"]!.GetValue<string>().ShouldBe($"{RunningWorkshop.ImagePrefix}{image}:latest");
    }

    private static JsonNode EnvironmentOf(JsonNode services, string service) =>
        services[service]!["environment"]!;
}
