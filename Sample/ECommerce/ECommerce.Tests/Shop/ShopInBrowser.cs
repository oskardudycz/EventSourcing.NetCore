using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Shouldly;
using static Microsoft.Playwright.Assertions;

namespace ECommerce.Tests.Shop;

public sealed class ShopInBrowser(ECommerceApps apps, Chromium chromium): IAsyncDisposable
{
    private const string StayedOnPage = "window.stayedOnPage";

    private static readonly string Screenshots =
        Environment.GetEnvironmentVariable("SCREENSHOTS_DIR") ?? Path.Combine(AppContext.BaseDirectory, "screenshots");

    private readonly GatewayApplicationFactory gateway = new(apps);
    private readonly List<string> browserErrors = [];
    private readonly List<string> failedResponses = [];
    private Uri baseAddress = null!;

    public IPage Page { get; private set; } = null!;

    public async Task Open()
    {
        gateway.UseKestrel(0);
        gateway.StartServer();
        baseAddress = new Uri(gateway.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.First());

        var context = await chromium.Browser.NewContextAsync(
            new BrowserNewContextOptions { ViewportSize = new ViewportSize { Width = 1280, Height = 900 } });
        Page = await context.NewPageAsync();
        Page.Console += (_, message) =>
        {
            if (message.Type == "error")
                browserErrors.Add(message.Text);
        };
        Page.PageError += (_, error) => browserErrors.Add(error);
        Page.Response += (_, response) =>
        {
            if (response.Status >= 400 && response.Url.StartsWith(baseAddress.ToString(), StringComparison.Ordinal))
                failedResponses.Add($"{response.Status} {response.Url}");
        };
    }

    public string Url(string path) => new Uri(baseAddress, path).ToString();

    public async Task InAnotherTab(Func<IPage, Task> action)
    {
        var tab = await Page.Context.NewPageAsync();
        try
        {
            await action(tab);
        }
        finally
        {
            await tab.CloseAsync();
        }
    }

    public static string ScreenshotPath(string name) => Path.Combine(Screenshots, name + ".png");

    public static Task ScreenshotOf(IPage tab, string name, bool fullPage = true) =>
        tab.ScreenshotAsync(new PageScreenshotOptions { Path = ScreenshotPath(name), FullPage = fullPage });

    public Task Screenshot(string name, bool fullPage = true) => ScreenshotOf(Page, name, fullPage);

    public Task MarkThePage() =>
        Page.EvaluateAsync(StayedOnPage + " = true");

    public async Task ExpectUpdatedInPlace() =>
        (await Page.EvaluateAsync<bool>(StayedOnPage + " === true")).ShouldBeTrue("The page was not reloaded");

    public Task UntilThePageShows(string text) =>
        Expect(Page.GetByText(text).First).ToBeVisibleAsync();

    public async Task ExpectPageShowing(params string[] texts)
    {
        foreach (var text in texts)
            await Expect(Page.GetByText(text).First).ToBeVisibleAsync();
    }

    public async Task ExpectPageNotShowing(params string[] texts)
    {
        foreach (var text in texts)
            await Expect(Page.GetByText(text)).ToHaveCountAsync(0);
    }

    public void ExpectNoFailedResponses() =>
        failedResponses.ShouldBeEmpty("Responses of the application with an error status");

    public async ValueTask DisposeAsync()
    {
        if (Page != null!)
            await Page.Context.CloseAsync();
        await gateway.DisposeAsync();
        browserErrors.ShouldBeEmpty("Errors the browser reported");
    }
}
