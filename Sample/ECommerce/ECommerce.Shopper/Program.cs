using ECommerce.Shopper;
using ECommerce.Workshop;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);
var shopUrl = builder.Configuration.GetValue("Shop:Url", new Uri("http://localhost:8080"))!;
var scenarioName = builder.Configuration["Workshop:Scenario"];
var scenario = string.IsNullOrWhiteSpace(scenarioName) ? null : Scenarios.Named(scenarioName.Trim());
using var host = builder.Build();

var logger = host.Services.GetRequiredService<ILogger<Shopper>>();
var ct = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
var polling = TimeSpan.FromMilliseconds(50);
var patienceWithTheShop = TimeSpan.FromMinutes(1);
using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
{
    BaseAddress = shopUrl,
    Timeout = TimeSpan.FromSeconds(15)
};
var shop = new ShopClient(http, TimeProvider.System);
var shopper = new Shopper(shop, scenario, () => DateTimeOffset.UtcNow, logger);

logger.LogInformation("The shopper waits for the shop at {ShopUrl}", shopUrl);
while (!await shopper.ShopAnswers(ct))
    await Task.Delay(polling, ct);

logger.LogInformation("The shopper starts shopping{Scenario}",
    scenario == null ? "" : $" with the customers of scenario {scenario.Name}");
while (!ct.IsCancellationRequested && shop.AnsweredSince(DateTimeOffset.UtcNow - patienceWithTheShop))
{
    await shopper.RunDue(ct);
    await Task.Delay(polling, ct);
}

logger.LogInformation("The shop stopped answering, so the shopper stops");
